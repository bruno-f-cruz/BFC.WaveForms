using System;
using OpenCV.Net;
using WaveForms.Net;

namespace BFC.WaveForms
{
    /// <summary>
    /// A frame of analog samples: one row per acquired channel, one column per sample.
    /// </summary>
    public class AnalogInputFrame
    {
        internal AnalogInputFrame(Mat data, FrameInfo info)
        {
            Data = data;
            SampleIndex = info.SampleIndex;
            SampleCount = info.SampleCount;
            Lost = info.Lost;
            Corrupted = info.Corrupted;
            Frequency = info.Frequency;
            StartTime = info.StartTime.TotalSeconds;
            Timestamp = info.Timestamp;
        }

        /// <summary>
        /// Gets the samples: <see cref="Depth.F64"/> in volts, or <see cref="Depth.S16"/> raw values
        /// (volts = raw * range / 65536 + offset).
        /// </summary>
        public Mat Data { get; }

        /// <summary>
        /// Gets the index of the first sample since the acquisition started, counting lost samples. In triggered
        /// mode, the index of the acquisition.
        /// </summary>
        public long SampleIndex { get; }

        /// <summary>Gets the number of valid samples per channel.</summary>
        public int SampleCount { get; }

        /// <summary>Gets the number of samples lost since the previous frame.</summary>
        public int Lost { get; }

        /// <summary>Gets the number of possibly corrupted samples since the previous frame.</summary>
        public int Corrupted { get; }

        /// <summary>Gets the sample frequency in Hz.</summary>
        public double Frequency { get; }

        /// <summary>
        /// Gets the acquisition trigger time in seconds, as reported by the device. Newer devices report a device
        /// counter; the Analog Discovery 2 reports host time.
        /// </summary>
        public double StartTime { get; }

        /// <summary>Gets the time of the first sample in seconds: <see cref="StartTime"/> + <see cref="SampleIndex"/> / <see cref="Frequency"/>.</summary>
        public double Timestamp { get; }
    }

    /// <summary>Allocates <see cref="Mat"/> frames whose rows the driver fills directly.</summary>
    sealed class MatFrameAllocator<TSample> : IFrameAllocator<Mat, TSample> where TSample : unmanaged
    {
        readonly Depth depth;

        public MatFrameAllocator(Depth depth) => this.depth = depth;

        public Mat Allocate(int channelCount, int sampleCount) => new(channelCount, sampleCount, depth, 1);

        public unsafe Span<TSample> GetChannel(Mat frame, int channelIndex)
        {
            var row = (byte*)frame.Data.ToPointer() + (long)channelIndex * frame.Step;
            return new Span<TSample>(row, frame.Cols);
        }
    }
}
