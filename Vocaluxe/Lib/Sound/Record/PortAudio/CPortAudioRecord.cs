#region license
// This file is part of Vocaluxe.
// 
// Vocaluxe is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
// 
// Vocaluxe is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
// 
// You should have received a copy of the GNU General Public License
// along with Vocaluxe. If not, see <http://www.gnu.org/licenses/>.
#endregion

using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using VocaluxeLib.Log;

namespace Vocaluxe.Lib.Sound.Record.PortAudio
{
    class CPortAudioRecord : CRecordBase, IRecord
    {
        private bool _Initialized;
        private CPortAudioHandle _PaHandle;
        private PortAudioSharp.PortAudio.PaStreamCallbackDelegate _MyRecProc;
        private IntPtr[] _RecHandle;
        private CRecordingResampler[] _Resamplers;

        internal static int SelectSampleRate(int defaultSampleRate, Func<int, bool> isSupported)
        {
            // Prefer the hardware default to avoid asking ALSA for unsupported
            // rates on devices such as USB microphones that only accept 48 kHz.
            foreach (var rate in new[] { defaultSampleRate, 44100, 48000, 32000, 16000, 96000 }.Distinct())
            {
                if (rate > 0 && isSupported(rate)) return rate;
            }
            return 0;
        }

        /// <summary>
        ///     Init PortAudio and list record devices
        /// </summary>
        /// <returns>true if success</returns>
        public override bool Init()
        {
            if (!base.Init())
            {
                return false;
            }

            try
            {
                _PaHandle = new CPortAudioHandle();

                var hostAPI = _PaHandle.GetHostApi();
                var numDevices = PortAudioSharp.PortAudio.Pa_GetDeviceCount();
                for (var i = 0; i < numDevices; i++)
                {
                    var info = PortAudioSharp.PortAudio.Pa_GetDeviceInfo(i);
                    if (info.hostApi == hostAPI && info.maxInputChannels > 0)
                    {
                        var dev = new CRecordDevice(i, info.name, info.name + i, info.maxInputChannels);

                        _Devices.Add(dev);
                    }
                }

                _RecHandle = new IntPtr[_Devices.Count];
                _Resamplers = new CRecordingResampler[_Devices.Count];
                _MyRecProc = _MyPaStreamCallback;
                _Initialized = true;
            }
            catch (Exception e)
            {
                _Initialized = false;
                CLog.Error("Error initializing PortAudio: " + e.Message);
                Close();
                return false;
            }

            return true;
        }

        /// <summary>
        ///      Voice Capturing
        /// </summary>
        /// <returns></returns>
        public bool Start()
        {
            if (!_Initialized)
            {
                return false;
            }

            Stop();

            if (_RecHandle != null && _PaHandle != null)
            {
                for (var i = 0; i < _RecHandle.Length; i++)
                {
                    var handle = _RecHandle[i];
                    if (handle == IntPtr.Zero)
                    {
                        continue;
                    }

                    var waitcount = 0;
                    while (waitcount < 5)
                    {
                        try
                        {
                            if (PortAudioSharp.PortAudio.Pa_IsStreamStopped(handle) !=
                                PortAudioSharp.PortAudio.PaError.paNoError)
                            {
                                break;
                            }
                        }
                        catch (Exception ex)
                        {
                            CLog.Error(ex, "Error while waiting for PortAudio stream to stop:");
                            break;
                        }

                        Thread.Sleep(1);
                        waitcount++;
                    }

                    try
                    {
                        _PaHandle.CloseStream(handle);
                    }
                    catch (Exception ex)
                    {
                        CLog.Error(ex, "Error closing old PortAudio record stream before restart:");
                    }
                    finally
                    {
                        _RecHandle[i] = IntPtr.Zero;
                    }
                }
            }

            foreach (var buffer in _Buffer)
            {
                buffer.Reset();
            }

            for (var dev = 0; dev < _Devices.Count; dev++)
            {
                var usingDevice = false;
                for (var ch = 0; ch < _Devices[dev].Channels; ++ch)
                {
                    if (_Devices[dev].PlayerChannel[ch] > 0)
                    {
                        usingDevice = true;
                    }
                }

                if (!usingDevice)
                {
                    continue;
                }

                var deviceInfo = PortAudioSharp.PortAudio.Pa_GetDeviceInfo(_Devices[dev].Id);
                PortAudioSharp.PortAudio.PaStreamParameters? inputParams =
                    new PortAudioSharp.PortAudio.PaStreamParameters
                    {
                        channelCount = _Devices[dev].Channels,
                        device = _Devices[dev].Id,
                        sampleFormat = PortAudioSharp.PortAudio.PaSampleFormat.paInt16,
                        suggestedLatency = deviceInfo.defaultLowInputLatency,
                        hostApiSpecificStreamInfo = IntPtr.Zero
                    };

                var sampleRate = SelectSampleRate((int)Math.Round(deviceInfo.defaultSampleRate),
                    rate => _PaHandle.IsInputFormatSupported(inputParams.Value, rate));
                if (sampleRate == 0)
                {
                    CLog.Error("No supported recording sample rate for " + deviceInfo.name);
                }
                else
                {
                    // Each device needs its own conversion state, recreated on
                    // every start. The pitch trackers require 44.1 kHz input.
                    _Resamplers[dev] = new CRecordingResampler(sampleRate, _Devices[dev].Channels);
                }

                if (sampleRate == 0 || !_PaHandle.OpenInputStream(
                        out _RecHandle[dev],
                        ref inputParams,
                        sampleRate,
                        (uint)Math.Max(1, sampleRate / 50),
                        PortAudioSharp.PortAudio.PaStreamFlags.paNoFlag,
                        _MyRecProc,
                        new IntPtr(dev)))
                {
                    for (var j = 0; j < _RecHandle.Length; j++)
                    {
                        if (_RecHandle[j] == IntPtr.Zero)
                        {
                            continue;
                        }

                        try
                        {
                            _PaHandle.CloseStream(_RecHandle[j]);
                        }
                        catch (Exception ex)
                        {
                            CLog.Error(ex, "Error rolling back PortAudio stream after open failure:");
                        }
                        finally
                        {
                            _RecHandle[j] = IntPtr.Zero;
                        }
                    }

                    return false;
                }

                if (_PaHandle.CheckError("Start Stream (rec)", PortAudioSharp.PortAudio.Pa_StartStream(_RecHandle[dev])))
                {
                    for (var j = 0; j < _RecHandle.Length; j++)
                    {
                        if (_RecHandle[j] == IntPtr.Zero)
                        {
                            continue;
                        }

                        try
                        {
                            _PaHandle.CloseStream(_RecHandle[j]);
                        }
                        catch (Exception ex)
                        {
                            CLog.Error(ex, "Error rolling back PortAudio stream after start failure:");
                        }
                        finally
                        {
                            _RecHandle[j] = IntPtr.Zero;
                        }
                    }

                    return false;
                }

                CLog.Information("Recording from " + deviceInfo.name + " at " + sampleRate + " Hz (" +
                    _Devices[dev].Channels + " channels); pitch analysis at 44100 Hz");
            }

            return true;
        }

        /// <summary>
        ///     Stop Voice Capturing
        /// </summary>
        /// <returns></returns>
        public bool Stop()
        {
            if (!_Initialized)
            {
                return false;
            }

            if (_RecHandle == null)
            {
                return true;
            }

            foreach (var handle in _RecHandle)
            {
                if (handle == IntPtr.Zero)
                {
                    continue;
                }

                try
                {
                    var isStoppedResult = PortAudioSharp.PortAudio.Pa_IsStreamStopped(handle);
                    // This status function returns 0 for running, not the
                    // negative paStreamIsNotStopped error code.
                    if (isStoppedResult == PortAudioSharp.PortAudio.PaError.paNoError)
                    {
                        var stopResult = PortAudioSharp.PortAudio.Pa_StopStream(handle);
                        if (stopResult != PortAudioSharp.PortAudio.PaError.paNoError &&
                            stopResult != PortAudioSharp.PortAudio.PaError.paStreamIsStopped)
                        {
                            CLog.Error("StopStream error: " + PortAudioSharp.PortAudio.Pa_GetErrorText(stopResult));
                        }
                    }
                }
                catch (Exception ex)
                {
                    CLog.Error(ex, "Error stopping PortAudio record stream:");
                }
            }

            return true;
        }

        /// <summary>
        ///     Stop all voice capturing streams and terminate PortAudio
        /// </summary>
        public override void Close()
        {
            if (_RecHandle != null && _RecHandle.Length > 0)
            {
                Stop();

                if (_PaHandle != null)
                {
                    for (var i = 0; i < _RecHandle.Length; i++)
                    {
                        var handle = _RecHandle[i];
                        if (handle == IntPtr.Zero)
                        {
                            continue;
                        }

                        try
                        {
                            _PaHandle.CloseStream(handle);
                        }
                        catch (Exception ex)
                        {
                            CLog.Error(ex, "Error closing PortAudio record stream:");
                        }
                        finally
                        {
                            _RecHandle[i] = IntPtr.Zero;
                        }
                    }
                }

                _RecHandle = new IntPtr[_Devices.Count];
            }

            if (_PaHandle != null)
            {
                _PaHandle.Close();
                _PaHandle = null;
            }

            _Initialized = false;

            base.Close();
        }

        private PortAudioSharp.PortAudio.PaStreamCallbackResult _MyPaStreamCallback(
            IntPtr input,
            IntPtr output,
            uint frameCount,
            ref PortAudioSharp.PortAudio.PaStreamCallbackTimeInfo timeInfo,
            PortAudioSharp.PortAudio.PaStreamCallbackFlags statusFlags,
            IntPtr userData)
        {
            try
            {
                if (frameCount > 0 && input != IntPtr.Zero)
                {
                    var dev = _Devices[userData.ToInt32()];
                    uint numBytes;
                    numBytes = frameCount * (uint)dev.Channels * 2;

                    var recbuffer = new byte[numBytes];

                    // Copy interleaved PCM from native memory, then normalize
                    // the rate before splitting the channels into player buffers.
                    Marshal.Copy(input, recbuffer, 0, (int)numBytes);
                    var converted = _Resamplers[userData.ToInt32()].Convert(recbuffer);
                    if (converted.Length > 0) _HandleData(dev, converted);
                }
            }
            catch (Exception e)
            {
                CLog.Error("Error on Stream Callback (rec): " + e);
            }

            return PortAudioSharp.PortAudio.PaStreamCallbackResult.paContinue;
        }
    }
}
