using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace WaveForms.Net
{
    /// <summary>
    /// Allocates frames for <see cref="AnalogInReader{TFrame, TSample}"/> and exposes the memory of each channel,
    /// so the driver writes samples directly into the frame without intermediate copies.
    /// </summary>
    /// <typeparam name="TFrame">The frame type.</typeparam>
    /// <typeparam name="TSample">The sample type: <see cref="double"/> (volts) or <see cref="short"/> (raw).</typeparam>
    public interface IFrameAllocator<TFrame, TSample> where TSample : unmanaged
    {
        /// <summary>Allocates a frame with the specified number of channels and samples per channel.</summary>
        TFrame Allocate(int channelCount, int sampleCount);

        /// <summary>Gets the memory of one channel of the frame, <c>sampleCount</c> elements long.</summary>
        Span<TSample> GetChannel(TFrame frame, int channelIndex);
    }

    /// <summary>Describes a frame returned by <see cref="AnalogInReader{TFrame, TSample}"/>.</summary>
    /// <param name="SampleIndex">
    /// The index of the first sample since the acquisition started, counting lost samples. In single mode, the
    /// index of the acquisition.
    /// </param>
    /// <param name="SampleCount">The number of valid samples per channel (less than the frame size only for the last frame of a finite record).</param>
    /// <param name="Lost">The number of samples lost since the previous frame.</param>
    /// <param name="Corrupted">The number of possibly corrupted samples since the previous frame.</param>
    /// <param name="Frequency">The sample frequency in Hz.</param>
    /// <param name="StartTime">The trigger time of the acquisition.</param>
    public readonly record struct FrameInfo(long SampleIndex, int SampleCount, int Lost, int Corrupted, double Frequency, TriggerTime StartTime)
    {
        /// <summary>Gets the time of the first sample in seconds, from the acquisition start time and the sample index.</summary>
        public double Timestamp => StartTime.TotalSeconds + (Frequency > 0 ? SampleIndex / Frequency : 0);
    }

    /// <summary>
    /// Reads frames from an AnalogIn instrument, in <see cref="AcquisitionMode.Record"/> (continuous streaming) or
    /// <see cref="AcquisitionMode.Single"/> (one buffer per trigger) mode.
    /// </summary>
    /// <remarks>
    /// The WaveForms SDK has no callbacks: the reader polls the instrument. In record mode the device clocks the
    /// samples, so the poll interval only affects latency. Do not call <see cref="AnalogIn.GetStatus"/> from other
    /// code while a reader is running on the same device.
    /// </remarks>
    public sealed class AnalogInReader<TFrame, TSample> where TSample : unmanaged
    {
        readonly AnalogIn analogIn;
        readonly int[] channels;
        readonly int samplesPerFrame;
        readonly IFrameAllocator<TFrame, TSample> allocator;
        AcquisitionMode mode;
        bool started, completed;
        double frequency;
        TriggerTime startTime;
        bool hasStartTime;

        // Record mode state
        long sampleIndex;
        int chunkAvailable, chunkOffset;
        int lost, corrupted;
        TFrame? frame;
        bool hasFrame;
        int frameSize, filled;
        long frameStart;

        /// <summary>Initializes a new reader.</summary>
        /// <param name="analogIn">The instrument, already configured (frequency, ranges, trigger, mode).</param>
        /// <param name="channels">The channel indices to read, in frame order. They are enabled on <see cref="Start"/>.</param>
        /// <param name="samplesPerFrame">
        /// Samples per channel in each frame for record mode, or 0 to return whatever is available at each poll.
        /// Ignored in single mode, where each frame is one buffer.
        /// </param>
        /// <param name="allocator">The frame allocator.</param>
        public AnalogInReader(AnalogIn analogIn, IReadOnlyList<int> channels, int samplesPerFrame, IFrameAllocator<TFrame, TSample> allocator)
        {
            if (typeof(TSample) != typeof(double) && typeof(TSample) != typeof(short))
                throw new NotSupportedException("Samples must be double (volts) or short (raw).");
            if (channels.Count == 0) throw new ArgumentException("At least one channel is required.", nameof(channels));
            if (samplesPerFrame < 0) throw new ArgumentOutOfRangeException(nameof(samplesPerFrame));
            this.analogIn = analogIn ?? throw new ArgumentNullException(nameof(analogIn));
            this.channels = new int[channels.Count];
            for (int i = 0; i < this.channels.Length; i++)
            {
                var channel = channels[i];
                if (channel < 0 || channel >= analogIn.Channels.Count)
                    throw new ArgumentOutOfRangeException(nameof(channels), $"Channel {channel} does not exist on this device.");
                this.channels[i] = channel;
            }
            this.samplesPerFrame = samplesPerFrame;
            this.allocator = allocator ?? throw new ArgumentNullException(nameof(allocator));
        }

        /// <summary>Gets or sets how often to poll the instrument while waiting for data.</summary>
        public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(1);

        /// <summary>Enables the channels and starts the acquisition, in the instrument's current acquisition mode.</summary>
        public void Start()
        {
            lock (analogIn.SyncRoot)
            {
                mode = analogIn.AcquisitionMode;
                if (mode != AcquisitionMode.Record && mode != AcquisitionMode.Single && mode != AcquisitionMode.Single1)
                    throw new NotSupportedException($"Acquisition mode {mode} is not supported by the reader; use Record or Single.");
                foreach (var channel in analogIn.Channels) channel.Enabled = Array.IndexOf(channels, channel.Index) >= 0;
                frequency = analogIn.Frequency;
                // Apply the settings first, then start, as in the SDK record samples.
                analogIn.Configure(reconfigure: true, start: false);
                if (mode == AcquisitionMode.Record) analogIn.Configure(reconfigure: false, start: true);
            }
            started = true;
        }

        /// <summary>Stops the acquisition.</summary>
        public void Stop()
        {
            if (!started) return;
            started = false;
            analogIn.Stop();
        }

        /// <summary>
        /// Waits for the next frame. Returns <see langword="false"/> when a finite record has completed.
        /// </summary>
        public bool TryRead(out TFrame result, out FrameInfo info, CancellationToken cancellationToken = default)
        {
            if (!started) throw new InvalidOperationException("Call Start before reading.");
            return mode == AcquisitionMode.Record
                ? TryReadRecord(out result, out info, cancellationToken)
                : TryReadSingle(out result, out info, cancellationToken);
        }

        bool TryReadSingle(out TFrame result, out FrameInfo info, CancellationToken cancellationToken)
        {
            analogIn.Configure(reconfigure: false, start: true);
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                lock (analogIn.SyncRoot)
                {
                    if (analogIn.GetStatus(readData: true) == InstrumentState.Done)
                    {
                        var count = analogIn.SamplesValid;
                        if (count == 0)
                        {
                            analogIn.Configure(reconfigure: false, start: true);
                            continue;
                        }
                        result = allocator.Allocate(channels.Length, count);
                        for (int c = 0; c < channels.Length; c++)
                        {
                            Read(channels[c], allocator.GetChannel(result, c).Slice(0, count), 0);
                        }
                        analogIn.TryGetTriggerTime(out var time);
                        info = new FrameInfo(sampleIndex++, count, 0, 0, frequency, time);
                        return true;
                    }
                }
                Wait(cancellationToken);
            }
        }

        bool TryReadRecord(out TFrame result, out FrameInfo info, CancellationToken cancellationToken)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (chunkOffset >= chunkAvailable)
                {
                    if (completed)
                    {
                        if (hasFrame && filled > 0) return Emit(out result, out info, filled);
                        result = default!;
                        info = default;
                        return false;
                    }
                    Poll();
                    if (chunkAvailable == 0)
                    {
                        if (!completed) Wait(cancellationToken);
                        continue;
                    }
                }

                if (!hasFrame)
                {
                    frameSize = samplesPerFrame > 0 ? samplesPerFrame : chunkAvailable - chunkOffset;
                    frame = allocator.Allocate(channels.Length, frameSize);
                    hasFrame = true;
                    filled = 0;
                    frameStart = sampleIndex;
                }

                var take = Math.Min(frameSize - filled, chunkAvailable - chunkOffset);
                lock (analogIn.SyncRoot)
                {
                    for (int c = 0; c < channels.Length; c++)
                    {
                        Read(channels[c], allocator.GetChannel(frame!, c).Slice(filled, take), chunkOffset);
                    }
                }
                filled += take;
                chunkOffset += take;
                sampleIndex += take;
                if (filled == frameSize) return Emit(out result, out info, filled);
            }
        }

        void Poll()
        {
            lock (analogIn.SyncRoot)
            {
                var state = analogIn.GetStatus(readData: true);
                var record = analogIn.GetRecordStatus();
                chunkAvailable = record.Available;
                chunkOffset = 0;
                lost += record.Lost;
                corrupted += record.Corrupted;
                sampleIndex += record.Lost;
                if (!hasStartTime && (record.Available > 0 || state == InstrumentState.Running))
                {
                    hasStartTime = analogIn.TryGetTriggerTime(out startTime);
                }
                if (state == InstrumentState.Done && record.Available == 0) completed = true;
            }
        }

        bool Emit(out TFrame result, out FrameInfo info, int sampleCount)
        {
            result = frame!;
            info = new FrameInfo(frameStart, sampleCount, lost, corrupted, frequency, startTime);
            frame = default;
            hasFrame = false;
            lost = corrupted = 0;
            return true;
        }

        void Read(int channel, Span<TSample> destination, int sourceIndex)
        {
            if (typeof(TSample) == typeof(double))
                analogIn.ReadSamples(channel, MemoryMarshal.Cast<TSample, double>(destination), sourceIndex);
            else
                analogIn.ReadSamples(channel, MemoryMarshal.Cast<TSample, short>(destination), sourceIndex);
        }

        void Wait(CancellationToken cancellationToken)
        {
            if (cancellationToken.WaitHandle.WaitOne(PollInterval)) cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Allocates frames as one <see cref="double"/> array per channel.</summary>
    public sealed class ArrayFrameAllocator : IFrameAllocator<double[][], double>
    {
        /// <summary>Gets the shared instance.</summary>
        public static ArrayFrameAllocator Instance { get; } = new();

        /// <inheritdoc/>
        public double[][] Allocate(int channelCount, int sampleCount)
        {
            var frame = new double[channelCount][];
            for (int i = 0; i < channelCount; i++) frame[i] = new double[sampleCount];
            return frame;
        }

        /// <inheritdoc/>
        public Span<double> GetChannel(double[][] frame, int channelIndex) => frame[channelIndex];
    }
}
