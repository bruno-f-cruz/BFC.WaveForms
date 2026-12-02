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
        internal AnalogInputFrame(Mat data, FrameInfo info, AnalogInputMetadata metadata)
        {
            Data = data;
            Metadata = metadata;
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

        /// <summary>
        /// Gets the acquisition settings as applied by the device. Shared by all frames of one acquisition.
        /// </summary>
        public AnalogInputMetadata Metadata { get; }

        /// <summary>Gets the time in seconds of every sample in the frame, using the device clock.</summary>
        public double[] GetTimestamps()
        {
            var timestamps = new double[SampleCount];
            for (int i = 0; i < timestamps.Length; i++)
            {
                timestamps[i] = Timestamp + i / Frequency;
            }
            return timestamps;
        }
    }

    /// <summary>
    /// The settings of an analog acquisition, read back from the device after configuration.
    /// </summary>
    public sealed class AnalogInputMetadata
    {
        internal AnalogInputMetadata(string serialNumber, SampleFormat sampleFormat, double frequency, int[] channels, double[] ranges, double[] offsets)
        {
            SerialNumber = serialNumber;
            SampleFormat = sampleFormat;
            Frequency = frequency;
            Channels = channels;
            Ranges = ranges;
            Offsets = offsets;
            RawScales = Array.ConvertAll(ranges, range => range / 65536.0);
        }

        /// <summary>Gets the serial number of the device.</summary>
        public string SerialNumber { get; }

        /// <summary>Gets the sample format of <see cref="AnalogInputFrame.Data"/>.</summary>
        public SampleFormat SampleFormat { get; }

        /// <summary>Gets the sample frequency in Hz applied by the device.</summary>
        public double Frequency { get; }

        /// <summary>Gets the device channel of each row of <see cref="AnalogInputFrame.Data"/>.</summary>
        public int[] Channels { get; }

        /// <summary>Gets the input range (peak to peak) in volts applied to each row.</summary>
        public double[] Ranges { get; }

        /// <summary>Gets the input offset in volts applied to each row.</summary>
        public double[] Offsets { get; }

        /// <summary>
        /// Gets the volts per raw unit of each row: volts = raw * <see cref="RawScales"/>[row] + <see cref="Offsets"/>[row].
        /// </summary>
        public double[] RawScales { get; }

        /// <inheritdoc/>
        public override string ToString() => $"{SerialNumber}: {Channels.Length} channel(s) at {Frequency} Hz ({SampleFormat})";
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
