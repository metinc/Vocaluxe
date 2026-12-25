#if LINUX
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using FFmpeg.AutoGen.Abstractions;
using NUnit.Framework;
using Vocaluxe.Base;
using Vocaluxe.Lib.Sound.Playback.Decoder;
using Vocaluxe.Lib.Video.FFmpeg;

[NonParallelizable]
public sealed class LinuxSmoke
{
    [Test]
    public void AbsoluteSongPathsPreserveSpacesAndHyphens()
    {
        const string songFolder = "/tmp/song folder-with spaces";
        var oldFolders = CConfig.SongFolders.ToArray();
        try
        {
            CConfig.LoadCommandLineParams(new[] { "--songfolder", songFolder });
            CConfig.UseCommandLineParamsAfter();
            Assert.That(CConfig.SongFolders, Is.EqualTo(new[] { songFolder }));
        }
        finally
        {
            CConfig.LoadCommandLineParams(Array.Empty<string>());
            CConfig.SongFolders.Clear();
            CConfig.SongFolders.AddRange(oldFolders);
        }
    }

    [TestCase("wav", "pcm_s16le")]
    [TestCase("ogg", "libvorbis")]
    [TestCase("mp3", "libmp3lame")]
    [TestCase("mp4", "aac")]
    public void DecodeAndSeek(string extension, string codec)
    {
        var avformat = $"libavformat.so.{ffmpeg.LIBAVFORMAT_VERSION_MAJOR}";
        if (!NativeLibrary.TryLoad(avformat, out var library))
        {
            Assert.Ignore($"{avformat} is required for the Linux decoder smoke tests.");
        }
        NativeLibrary.Free(library);

        var directory = Directory.CreateTempSubdirectory("vocaluxe-decoder-");
        try
        {
            var path = Path.Combine(directory.FullName, "tone." + extension);
            var options = new ProcessStartInfo("ffmpeg") { UseShellExecute = false };
            foreach (var argument in new[] { "-v", "error", "-f", "lavfi", "-i", "sine=frequency=440:duration=2:sample_rate=44100" })
                options.ArgumentList.Add(argument);
            if (extension == "mp4")
            {
                foreach (var argument in new[] { "-f", "lavfi", "-i", "testsrc2=size=160x90:rate=25:duration=2", "-c:v", "mpeg4", "-shortest" })
                    options.ArgumentList.Add(argument);
            }
            foreach (var argument in new[] { "-ac", "2", "-c:a", codec, path })
                options.ArgumentList.Add(argument);
            try
            {
                using var process = Process.Start(options);
                process.WaitForExit();
                Assert.That(process.ExitCode, Is.Zero, "FFmpeg fixture generation failed");
            }
            catch (Win32Exception error) when (error.NativeErrorCode == 2)
            {
                Assert.Ignore("The ffmpeg command is required to generate media fixtures.");
            }

            var decoder = new CAudioDecoderFFmpeg();
            Assert.That(decoder.Open(path), Is.True);
            try
            {
                var format = decoder.GetFormatInfo();
                Assert.That(format.BitDepth, Is.EqualTo(16));
                Assert.That(format.ChannelCount, Is.EqualTo(2));
                Assert.That(format.SamplesPerSecond, Is.EqualTo(44100));
                Assert.That(decoder.GetLength(), Is.EqualTo(2).Within(.2));
                var bytes = 0;
                decoder.Decode(out var buffer, out _);
                while (buffer != null)
                {
                    bytes += buffer.Length;
                    decoder.Decode(out buffer, out _);
                }
                // Compressed streams can contain encoder padding.
                Assert.That(bytes, Is.EqualTo(352800).Within(extension == "wav" ? 0 : 4608));
                decoder.SetPosition(.5f);
                decoder.Decode(out buffer, out _);
                Assert.That(buffer, Is.Not.Null.And.Not.Empty);
            }
            finally
            {
                decoder.Close();
            }

            if (extension == "mp4")
            {
                // Exercise both the swscale conversion and the planar YUV path used by the renderer.
                foreach (var yuv in new[] { false, true })
                {
                    using var video = new CFFmpegDecoder(EFFmpegStreamType.Video) { OutputYuv = yuv };
                    Assert.That(video.Open(path), Is.True);
                    Assert.That(video.Width, Is.EqualTo(160));
                    Assert.That(video.Height, Is.EqualTo(90));
                    Assert.That(video.GetFrame(), Is.True);
                    Assert.That(video.BufferSize, Is.EqualTo(yuv ? 160 * 90 * 3 / 2 : 160 * 90 * 4));
                    Assert.That(video.SeekToFrame(1000), Is.True);
                    Assert.That(video.Timecode, Is.EqualTo(1).Within(.04));
                }
            }
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
#endif
