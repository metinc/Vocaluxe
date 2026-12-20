using System;
using System.Globalization;
using System.Runtime.InteropServices;
using FFmpeg.AutoGen.Abstractions;

namespace Vocaluxe.Lib.Video.FFmpeg
{
    readonly record struct STrackLoudness(double Integrated, double TruePeak);

    sealed unsafe class CFFmpegLoudnessMeter : IDisposable
    {
        private AVFilterGraph* _Graph;
        private AVFilterContext* _Source;
        private AVFilterContext* _Sink;
        private AVFrame* _Output;
        private long _Samples;
        private STrackLoudness? _Loudness;

        public void AddFrame(AVFrame* frame)
        {
            if (_Graph == null)
            {
                _Init(frame);
            }

            frame->pts = _Samples;
            _Samples += frame->nb_samples;
            _Check(ffmpeg.av_buffersrc_write_frame(_Source, frame));
            _ReadOutput();
        }

        public STrackLoudness? Finish()
        {
            if (_Graph != null)
            {
                _Check(ffmpeg.av_buffersrc_close(_Source, _Samples, 0));
                _ReadOutput();
            }

            return _Loudness;
        }

        private void _Init(AVFrame* frame)
        {
            _Graph = ffmpeg.avfilter_graph_alloc();
            _Output = ffmpeg.av_frame_alloc();
            if (_Graph == null || _Output == null)
            {
                throw new OutOfMemoryException();
            }

            _Graph->nb_threads = 1;
            _Source = ffmpeg.avfilter_graph_alloc_filter(_Graph, _FindFilter("abuffer"), "source");
            if (_Source == null)
            {
                throw new OutOfMemoryException();
            }

            var parameters = ffmpeg.av_buffersrc_parameters_alloc();
            if (parameters == null)
            {
                throw new OutOfMemoryException();
            }

            try
            {
                parameters->format = frame->format;
                parameters->sample_rate = frame->sample_rate;
                parameters->time_base = new AVRational { num = 1, den = frame->sample_rate };
                if (frame->ch_layout.order == AVChannelOrder.AV_CHANNEL_ORDER_UNSPEC)
                {
                    ffmpeg.av_channel_layout_default(&frame->ch_layout, frame->ch_layout.nb_channels);
                }

                parameters->ch_layout = frame->ch_layout;
                _Check(ffmpeg.av_buffersrc_parameters_set(_Source, parameters));
                _Check(ffmpeg.avfilter_init_str(_Source, null));
            }
            finally
            {
                ffmpeg.av_free(parameters);
            }

            // The meter reports metadata every 100 ms. Silence flushes the last partial block and true-peak resampler.
            var pad = _CreateFilter("apad", "pad_dur=0.1");
            var meter = _CreateFilter("ebur128", "metadata=1:peak=true:dualmono=true");
            _Sink = _CreateFilter("abuffersink", null);
            _Check(ffmpeg.avfilter_link(_Source, 0, pad, 0));
            _Check(ffmpeg.avfilter_link(pad, 0, meter, 0));
            _Check(ffmpeg.avfilter_link(meter, 0, _Sink, 0));
            _Check(ffmpeg.avfilter_graph_config(_Graph, null));
        }

        private AVFilterContext* _CreateFilter(string name, string options)
        {
            AVFilterContext* filter;
            _Check(ffmpeg.avfilter_graph_create_filter(&filter, _FindFilter(name), name, options, null, _Graph));
            return filter;
        }

        private static AVFilter* _FindFilter(string name)
        {
            var filter = ffmpeg.avfilter_get_by_name(name);
            if (filter == null)
            {
                throw new InvalidOperationException("FFmpeg does not provide the " + name + " filter.");
            }

            return filter;
        }

        private void _ReadOutput()
        {
            int result;
            while ((result = ffmpeg.av_buffersink_get_frame(_Sink, _Output)) >= 0)
            {
                if (_TryReadMetadata("lavfi.r128.I", out var integrated) && _TryReadMetadata("lavfi.r128.true_peak", out var peak) &&
                    double.IsFinite(integrated) && double.IsFinite(peak) && peak >= 0)
                {
                    _Loudness = new STrackLoudness(integrated, peak);
                }

                ffmpeg.av_frame_unref(_Output);
            }

            if (result != ffmpeg.AVERROR(ffmpeg.EAGAIN) && result != ffmpeg.AVERROR_EOF)
            {
                _Check(result);
            }
        }

        private bool _TryReadMetadata(string key, out double value)
        {
            var entry = ffmpeg.av_dict_get(_Output->metadata, key, null, 0);
            return double.TryParse(entry == null ? null : Marshal.PtrToStringUTF8((IntPtr)entry->value),
                NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static void _Check(int result)
        {
            if (result < 0)
            {
                throw new InvalidOperationException($"FFmpeg loudness measurement failed ({result}).");
            }
        }

        public void Dispose()
        {
            var output = _Output;
            var graph = _Graph;
            ffmpeg.av_frame_free(&output);
            ffmpeg.avfilter_graph_free(&graph);
            _Output = null;
            _Graph = null;
        }
    }
}
