using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using Vocaluxe.Base;
using Vocaluxe.Lib.Video.FFmpeg;
using VocaluxeLib.Log;

namespace Vocaluxe.Lib.Sound.Playback
{
    static class CSongLoudness
    {
        private const double _TargetLufs = -18;
        private const double _PreviewTargetLufs = -23;
        private const double _SilenceLufs = -70;
        private const double _PreviewSeconds = 12;
        private static readonly double _MaxPeak = _FromDecibels(-1);
        private static readonly double _MaxBoost = _FromDecibels(12);
        private static readonly object _CacheLock = new();
        private static readonly string _CachePath = Path.Combine(CSettings.DataFolder, "SongLoudness-v1.json");
        private static Dictionary<string, SCacheEntry> _Cache;

        private sealed record SCacheEntry(long Size, DateTime LastWriteUtc, STrackLoudness Loudness);

        public static float GetGain(string track, string vocals)
        {
            try
            {
                var backing = _GetLoudness(track);
                if (!backing.HasValue)
                {
                    return 1f;
                }

                if (vocals == null)
                {
                    return CalculateGain(backing.Value);
                }

                var vocalLoudness = _GetLoudness(vocals);
                return vocalLoudness.HasValue ? CalculateGain(backing.Value, vocalLoudness.Value.TruePeak) : 1f;
            }
            catch (Exception e)
            {
                CLog.Warning(e, "Could not measure the loudness of {Track}", CLog.Params(track));
                return 1f;
            }
        }

        public static float GetPreviewGain(string path, float start, CancellationToken cancellationToken)
        {
            try
            {
                var track = _GetLoudness(path, cancellationToken);
                if (!track.HasValue)
                {
                    return 1f;
                }

                cancellationToken.ThrowIfCancellationRequested();
                using var decoder = new CFFmpegDecoder(EFFmpegStreamType.Audio);
                var preview = decoder.Open(path) ? decoder.MeasureLoudness(start, _PreviewSeconds, cancellationToken) : null;
                return CalculatePreviewGain(track.Value, preview);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return 1f;
            }
            catch (Exception e)
            {
                CLog.Warning(e, "Could not measure the preview loudness of {Track}", CLog.Params(path));
                return 1f;
            }
        }

        internal static float CalculatePreviewGain(STrackLoudness track, STrackLoudness? preview)
        {
            if (preview is { Integrated: > _SilenceLufs } excerpt)
            {
                // The preview can continue past the measured excerpt or loop into the beginning of the track.
                track = new STrackLoudness(excerpt.Integrated, Math.Max(track.TruePeak, excerpt.TruePeak));
            }

            return _CalculateGain(track, _PreviewTargetLufs);
        }

        internal static float CalculateGain(STrackLoudness track, double vocalPeak = 0) => _CalculateGain(track, _TargetLufs, vocalPeak);

        private static float _CalculateGain(STrackLoudness track, double targetLufs, double vocalPeak = 0)
        {
            if (!double.IsFinite(track.Integrated) || track.Integrated <= _SilenceLufs ||
                !double.IsFinite(track.TruePeak) || track.TruePeak <= 0 ||
                !double.IsFinite(vocalPeak) || vocalPeak < 0)
            {
                return 1f;
            }

            var loudnessGain = _FromDecibels(targetLufs - track.Integrated);
            // Both stems get the same gain. Allow for the vocals slider being raised during play.
            var peakGain = _MaxPeak / (track.TruePeak + vocalPeak);
            return (float)Math.Min(_MaxBoost, Math.Min(loudnessGain, peakGain));
        }

        private static double _FromDecibels(double decibels) => Math.Pow(10, decibels / 20);

        private static STrackLoudness? _GetLoudness(string path, CancellationToken cancellationToken = default)
        {
            var file = new FileInfo(path);
            lock (_CacheLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!file.Exists)
                {
                    return null;
                }

                var size = file.Length;
                var lastWrite = file.LastWriteTimeUtc;
                _Cache ??= _ReadCache();
                if (_Cache.TryGetValue(file.FullName, out var cached) && cached != null &&
                    cached.Size == size && cached.LastWriteUtc == lastWrite)
                {
                    return cached.Loudness;
                }

                using var decoder = new CFFmpegDecoder(EFFmpegStreamType.Audio);
                var loudness = decoder.Open(file.FullName) ? decoder.MeasureLoudness(cancellationToken: cancellationToken) : null;
                file.Refresh();
                if (!loudness.HasValue || !file.Exists || file.Length != size || file.LastWriteTimeUtc != lastWrite)
                {
                    return null;
                }

                _Cache[file.FullName] = new SCacheEntry(size, lastWrite, loudness.Value);
                _SaveCache();
                return loudness;
            }
        }

        private static Dictionary<string, SCacheEntry> _ReadCache()
        {
            try
            {
                if (File.Exists(_CachePath))
                {
                    using var file = File.OpenRead(_CachePath);
                    return JsonSerializer.Deserialize<Dictionary<string, SCacheEntry>>(file) ?? new();
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                CLog.Warning(e, "Could not read the song loudness cache");
            }

            return new();
        }

        private static void _SaveCache()
        {
            var tempPath = _CachePath + ".tmp";
            try
            {
                using (var file = File.Create(tempPath))
                {
                    JsonSerializer.Serialize(file, _Cache);
                }

                File.Move(tempPath, _CachePath, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                CLog.Warning(e, "Could not save the song loudness cache");
            }
        }
    }
}
