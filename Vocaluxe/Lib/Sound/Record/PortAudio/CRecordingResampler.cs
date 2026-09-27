using System;

namespace Vocaluxe.Lib.Sound.Record.PortAudio
{
    /// <summary>
    /// Streaming linear interpolation for interleaved signed 16-bit microphone
    /// audio. Keeps channel alignment and fractional timing across callbacks;
    /// the pitch detectors consume a fixed 44.1 kHz sample stream.
    /// </summary>
    sealed class CRecordingResampler
    {
        public const int OutputRate = 44100;
        private readonly int _InputRate;
        private readonly int _Channels;
        private readonly short[] _Previous;
        private long _InputFrames;
        private long _NextOutputNumerator;

        public CRecordingResampler(int inputRate, int channels)
        {
            if (inputRate <= 0) throw new ArgumentOutOfRangeException("inputRate");
            if (channels <= 0) throw new ArgumentOutOfRangeException("channels");
            _InputRate = inputRate;
            _Channels = channels;
            _Previous = new short[channels];
        }

        public byte[] Convert(byte[] input)
        {
            var frameBytes = _Channels * 2;
            if (input.Length % frameBytes != 0) throw new ArgumentException("Incomplete PCM frame", "input");
            if (_InputRate == OutputRate || input.Length == 0) return input;

            var frames = input.Length / frameBytes;
            var capacity = checked((int)Math.Ceiling((frames + 1.0) * OutputRate / _InputRate) + 1);
            var output = new byte[checked(capacity * frameBytes)];
            var written = 0;
            for (var frame = 0; frame < frames; frame++, _InputFrames++)
            {
                var currentTime = _InputFrames * OutputRate;
                while (_NextOutputNumerator <= currentTime)
                {
                    var fraction = 1.0 - (currentTime - _NextOutputNumerator) / (double)OutputRate;
                    for (var channel = 0; channel < _Channels; channel++)
                    {
                        var offset = frame * frameBytes + channel * 2;
                        var current = (short)(input[offset] | input[offset + 1] << 8);
                        var sample = (short)Math.Round(_Previous[channel] + (current - _Previous[channel]) * fraction);
                        output[written++] = (byte)sample;
                        output[written++] = (byte)(sample >> 8);
                    }
                    // Integer phase prevents rounding drift during long songs.
                    _NextOutputNumerator += _InputRate;
                }

                for (var channel = 0; channel < _Channels; channel++)
                {
                    var offset = frame * frameBytes + channel * 2;
                    _Previous[channel] = (short)(input[offset] | input[offset + 1] << 8);
                }
            }
            Array.Resize(ref output, written);
            return output;
        }
    }
}
