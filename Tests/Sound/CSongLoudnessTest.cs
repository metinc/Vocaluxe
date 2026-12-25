using System;
using System.IO;
using System.Runtime.InteropServices;
using FFmpeg.AutoGen.Abstractions;
using NUnit.Framework;
using Vocaluxe.Lib.Sound.Playback;
using Vocaluxe.Lib.Video.FFmpeg;

namespace Tests.Sound
{
    [TestFixture]
    public class CSongLoudnessTest
    {
        [Test]
        public void GainLeavesSilenceAloneAndLimitsBoost()
        {
            Assert.That(CSongLoudness.CalculateGain(new STrackLoudness(-70, 0)), Is.EqualTo(1));
            Assert.That(CSongLoudness.CalculateGain(new STrackLoudness(-45, .01)), Is.EqualTo(Math.Pow(10, 12d / 20)).Within(.0001));
        }

        [Test]
        public void GainLeavesHeadroomForTheBackingAndVocalsTogether()
        {
            const double backingPeak = .8;
            const double vocalPeak = .4;
            var gain = CSongLoudness.CalculateGain(new STrackLoudness(-24, backingPeak), vocalPeak);
            Assert.That(gain * (backingPeak + vocalPeak), Is.EqualTo(Math.Pow(10, -1d / 20)).Within(.0001));
        }

        [Test]
        public void PreviewGainUsesTheExcerptAndAllowsForLaterPeaks()
        {
            var quietPreview = new STrackLoudness(-27, .06);
            Assert.That(CSongLoudness.CalculatePreviewGain(new STrackLoudness(-13, .2), quietPreview),
                Is.EqualTo(Math.Pow(10, 4d / 20)).Within(.0001));
            Assert.That(CSongLoudness.CalculatePreviewGain(new STrackLoudness(-13, .8), quietPreview) * .8,
                Is.EqualTo(Math.Pow(10, -1d / 20)).Within(.0001));
        }

        [Test]
        [Platform("Linux")]
        public void QuietAndLoudFilesMatchAfterApplyingGain()
        {
            _RequireFFmpeg();

            var temp = Directory.CreateTempSubdirectory("vocaluxe-loudness-");
            try
            {
                var quietPath = Path.Combine(temp.FullName, "quiet.wav");
                var loudPath = Path.Combine(temp.FullName, "loud.wav");
                _MakeTone(quietPath, .04, .04);
                _MakeTone(loudPath, .28, .28);
                var quiet = _Measure(quietPath);
                var loud = _Measure(loudPath);
                Assert.That(loud.Integrated - quiet.Integrated, Is.EqualTo(20 * Math.Log10(.28 / .04)).Within(.1));
                Assert.That(quiet.Integrated + 20 * Math.Log10(CSongLoudness.CalculateGain(quiet)), Is.EqualTo(-18).Within(.1));
                Assert.That(loud.Integrated + 20 * Math.Log10(CSongLoudness.CalculateGain(loud)), Is.EqualTo(-18).Within(.1));
            }
            finally
            {
                temp.Delete(true);
            }
        }

        [Test]
        [Platform("Linux")]
        public void PreviewMeasuresTheSelectedPartOfTheTrack()
        {
            _RequireFFmpeg();
            var temp = Directory.CreateTempSubdirectory("vocaluxe-preview-loudness-");
            try
            {
                var path = Path.Combine(temp.FullName, "preview.wav");
                _MakeTone(path, .24, .04);
                var track = _Measure(path);
                var preview = _Measure(path, 1.2, .5);

                Assert.That(preview.Integrated, Is.LessThan(track.Integrated - 10));
                Assert.That(preview.Integrated + 20 * Math.Log10(CSongLoudness.CalculatePreviewGain(track, preview)),
                    Is.EqualTo(-23).Within(.1));
            }
            finally
            {
                temp.Delete(true);
            }
        }

        private static void _RequireFFmpeg()
        {
            var avfilter = $"libavfilter.so.{ffmpeg.LIBAVFILTER_VERSION_MAJOR}";
            if (!NativeLibrary.TryLoad(avfilter, out var library))
            {
                Assert.Ignore($"The loudness integration test needs {avfilter}.");
            }

            NativeLibrary.Free(library);
        }

        private static void _MakeTone(string path, double firstAmplitude, double secondAmplitude)
        {
            const int sampleRate = 48000;
            const int frames = sampleRate * 2;
            const int bytesPerFrame = 2 * sizeof(short);
            using (var file = new BinaryWriter(File.Create(path)))
            {
                file.Write("RIFF"u8);
                file.Write(36 + frames * bytesPerFrame);
                file.Write("WAVEfmt "u8);
                file.Write(16);
                file.Write((short)1);
                file.Write((short)2);
                file.Write(sampleRate);
                file.Write(sampleRate * bytesPerFrame);
                file.Write((short)bytesPerFrame);
                file.Write((short)16);
                file.Write("data"u8);
                file.Write(frames * bytesPerFrame);
                for (var i = 0; i < frames; i++)
                {
                    var amplitude = i < frames / 2 ? firstAmplitude : secondAmplitude;
                    var sample = (short)(short.MaxValue * amplitude * Math.Sin(2 * Math.PI * 1000 * i / sampleRate));
                    file.Write(sample);
                    file.Write(sample);
                }
            }
        }

        private static STrackLoudness _Measure(string path, double start = 0, double duration = double.PositiveInfinity)
        {
            using var decoder = new CFFmpegDecoder(EFFmpegStreamType.Audio);
            Assert.That(decoder.Open(path), Is.True);
            var result = decoder.MeasureLoudness(start, duration);
            Assert.That(result.HasValue, Is.True);
            return result.Value;
        }
    }
}
