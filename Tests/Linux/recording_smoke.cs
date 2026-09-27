#if LINUX
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Vocaluxe.Lib.Sound.Record;
using Vocaluxe.Lib.Sound.Record.PortAudio;

public sealed class RecordingSmoke
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    [Test]
    public void PrefersSupportedDeviceSampleRate()
    {
        Check(CPortAudioRecord.SelectSampleRate(48000, r => r == 48000) == 48000, "48 kHz microphone rejected");
        Check(CPortAudioRecord.SelectSampleRate(44100, r => r == 32000) == 32000, "Fallback rate not selected");
        Check(CPortAudioRecord.SelectSampleRate(0, r => r == 44100) == 44100, "Missing device default not handled");
        var probed = new HashSet<int>();
        Check(CPortAudioRecord.SelectSampleRate(48000, r => { Check(probed.Add(r), "Duplicate rate probe"); return false; }) == 0,
            "Unsupported format was accepted");

    }

    [TestCase(16000)]
    [TestCase(32000)]
    [TestCase(44100)]
    [TestCase(48000)]
    [TestCase(96000)]
    public void ResamplingPreservesChannelPitchAndLevel(int rate)
    {
        var input = new byte[rate * 4];
        for (var i = 0; i < rate; i++)
        {
            for (var channel = 0; channel < 2; channel++)
            {
                var sample = (short)(12000 * Math.Sin(2 * Math.PI * (channel == 0 ? 440 : 220) * i / rate));
                var offset = i * 4 + channel * 2;
                input[offset] = (byte)sample;
                input[offset + 1] = (byte)(sample >> 8);
            }
        }

        var whole = new CRecordingResampler(rate, 2).Convert(input);
        Check(Math.Abs(whole.Length / 4 - 44100) <= 3, "Recording duration changed at " + rate);
        if (rate == 44100) Check(whole.SequenceEqual(input), "44.1 kHz must be unchanged");
        var resampler = new CRecordingResampler(rate, 2);
        using var chunks = new MemoryStream();
        var recorder = new TestRecorder();
        Check(recorder.Init(), "Pitch buffers failed to initialize");
        try
        {
            var position = 0;
            var chunk = 0;
            var sizes = new[] { 1, 7, 511, 960, 3, 1001 };
            while (position < input.Length)
            {
                var count = Math.Min(sizes[chunk++ % sizes.Length] * 4, input.Length - position);
                var block = new byte[count];
                Array.Copy(input, position, block, 0, count);
                var converted = resampler.Convert(block);
                chunks.Write(converted, 0, converted.Length);
                if (converted.Length > 0) recorder.Feed(converted);
                position += count;
            }
            Check(chunks.ToArray().SequenceEqual(whole), "Callback boundaries changed samples at " + rate);
            Check(recorder.ToneValid(0) && recorder.GetToneAbs(0) == 33, "440 Hz pitch incorrect at " + rate);
            Check(recorder.ToneValid(1) && recorder.GetToneAbs(1) == 21, "220 Hz pitch or channel mapping incorrect at " + rate);
            Check(recorder.GetMaxVolume(0) > .1f && recorder.GetMaxVolume(1) > .1f, "Volume lost at " + rate);
        }
        finally
        {
            recorder.Close();
        }
    }

    sealed class TestRecorder : CRecordBase
    {
        private readonly CRecordDevice _Device = new CRecordDevice(0, "Test", "Test", 2)
        {
            PlayerChannel = new[] { 1, 2 }
        };
        public void Feed(byte[] data)
        {
            _HandleData(_Device, data);
            AnalyzeBuffer(0);
            AnalyzeBuffer(1);
        }
    }
}
#endif
