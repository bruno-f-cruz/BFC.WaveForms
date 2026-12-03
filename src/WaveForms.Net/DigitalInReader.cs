using System;
using System.Threading;

namespace WaveForms.Net
{
    /// <summary>
    /// Reads frames from a DigitalIn instrument, in <see cref="AcquisitionMode.Record"/> (continuous streaming) or
    /// <see cref="AcquisitionMode.Single"/> (one buffer per trigger) mode. Each sample is one integer holding every
    /// pin: bit N is DIO N.
    /// </summary>
    /// <remarks>
    /// The same pattern as <see cref="AnalogInReader{TFrame, TSample}"/>, with a single channel of <see cref="int"/>
    /// samples. The WaveForms SDK has no callbacks: the reader polls the instrument. In record mode the device clocks
    /// the samples, so the poll interval only affects latency.
    /// </remarks>
    public sealed class DigitalInReader<TFrame>
    {
        readonly DigitalIn digitalIn;
        readonly int samplesPerFrame;
        readonly IFrameAllocator<TFrame, int> allocator;
        AcquisitionMode mode;
        bool started, completed;
        double frequency;
        TriggerTime startTime;
        bool hasStartTime;
        byte[] scratch = Array.Empty<byte>();
        int bytesPerSample;

        // Record mode state
        long sampleIndex;
        int chunkAvailable, chunkOffset;
        int lost, corrupted;
        TFrame? frame;
        bool hasFrame;
        int frameSize, filled;
        long frameStart;

        /// <summary>Initializes a new reader.</summary>
        /// <param name="digitalIn">The instrument, already configured (frequency, mode, trigger).</param>
        /// <param name="samplesPerFrame">
        /// Samples in each frame for record mode, or 0 to return whatever is available at each poll. Ignored in
        /// single mode, where each frame is one buffer.
        /// </param>
        /// <param name="allocator">The frame allocator; frames have one channel.</param>
        public DigitalInReader(DigitalIn digitalIn, int samplesPerFrame, IFrameAllocator<TFrame, int> allocator)
        {
            if (samplesPerFrame < 0) throw new ArgumentOutOfRangeException(nameof(samplesPerFrame));
            this.digitalIn = digitalIn ?? throw new ArgumentNullException(nameof(digitalIn));
            this.samplesPerFrame = samplesPerFrame;
            this.allocator = allocator ?? throw new ArgumentNullException(nameof(allocator));
        }

        /// <summary>Gets or sets how often to poll the instrument while waiting for data.</summary>
        public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(1);

        /// <summary>Starts the acquisition, in the instrument's current acquisition mode.</summary>
        public void Start()
        {
            lock (digitalIn.SyncRoot)
            {
                mode = digitalIn.AcquisitionMode;
                if (mode != AcquisitionMode.Record && mode != AcquisitionMode.Single)
                    throw new NotSupportedException($"Acquisition mode {mode} is not supported by the reader; use Record or Single.");
                frequency = digitalIn.Frequency;
                bytesPerSample = digitalIn.BytesPerSample;
                // Apply the settings first, then start, as in the SDK record samples.
                digitalIn.Configure(reconfigure: true, start: false);
                if (mode == AcquisitionMode.Record) digitalIn.Configure(reconfigure: false, start: true);
            }
            started = true;
        }

        /// <summary>Stops the acquisition.</summary>
        public void Stop()
        {
            if (!started) return;
            started = false;
            digitalIn.Stop();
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
            digitalIn.Configure(reconfigure: false, start: true);
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                lock (digitalIn.SyncRoot)
                {
                    if (digitalIn.GetStatus(readData: true) == InstrumentState.Done)
                    {
                        var count = digitalIn.SamplesValid;
                        if (count == 0)
                        {
                            digitalIn.Configure(reconfigure: false, start: true);
                            continue;
                        }
                        result = allocator.Allocate(1, count);
                        Read(allocator.GetChannel(result, 0).Slice(0, count), 0);
                        digitalIn.TryGetTriggerTime(out var time);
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
                    frame = allocator.Allocate(1, frameSize);
                    hasFrame = true;
                    filled = 0;
                    frameStart = sampleIndex;
                }

                var take = Math.Min(frameSize - filled, chunkAvailable - chunkOffset);
                lock (digitalIn.SyncRoot)
                {
                    Read(allocator.GetChannel(frame!, 0).Slice(filled, take), chunkOffset);
                }
                filled += take;
                chunkOffset += take;
                sampleIndex += take;
                if (filled == frameSize) return Emit(out result, out info, filled);
            }
        }

        void Poll()
        {
            lock (digitalIn.SyncRoot)
            {
                var state = digitalIn.GetStatus(readData: true);
                var record = digitalIn.GetRecordStatus();
                chunkAvailable = record.Available;
                chunkOffset = 0;
                lost += record.Lost;
                corrupted += record.Corrupted;
                sampleIndex += record.Lost;
                if (!hasStartTime && (record.Available > 0 || state == InstrumentState.Running))
                {
                    hasStartTime = digitalIn.TryGetTriggerTime(out startTime);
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

        /// <summary>Reads samples from the status buffer and widens them to integers.</summary>
        void Read(Span<int> destination, int sourceIndex)
        {
            var bytes = destination.Length * bytesPerSample;
            if (scratch.Length < bytes) scratch = new byte[bytes];
            digitalIn.ReadData(scratch.AsSpan(0, bytes), sourceIndex);
            switch (bytesPerSample)
            {
                case 1:
                    for (int i = 0; i < destination.Length; i++) destination[i] = scratch[i];
                    break;
                case 2:
                    for (int i = 0; i < destination.Length; i++) destination[i] = scratch[2 * i] | (scratch[2 * i + 1] << 8);
                    break;
                default:
                    for (int i = 0; i < destination.Length; i++)
                    {
                        destination[i] = scratch[4 * i] | (scratch[4 * i + 1] << 8) | (scratch[4 * i + 2] << 16) | (scratch[4 * i + 3] << 24);
                    }
                    break;
            }
        }

        void Wait(CancellationToken cancellationToken)
        {
            if (cancellationToken.WaitHandle.WaitOne(PollInterval)) cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
