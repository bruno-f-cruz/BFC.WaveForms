using System;
using OpenCV.Net;

namespace BFC.WaveForms
{
    /// <summary>
    /// The sample history and trigger logic behind <see cref="OscilloscopeVisualizer"/>. Samples are kept per channel
    /// in a ring, addressed by absolute sample index. All members must be used while holding <see cref="Sync"/>,
    /// except <see cref="Append(AnalogInputFrame)"/> and <see cref="RequestSoftwareTrigger"/>, which lock themselves.
    /// </summary>
    internal sealed class ScopeBuffer
    {
        /// <summary>The number of samples kept per channel. A power of two: ring indexing uses a mask.</summary>
        public const int Capacity = 1 << 21;

        readonly OscilloscopeVisualizer settings;
        float[][] ring = Array.Empty<float[]>();
        int[] digitalRing = Array.Empty<int>();
        int digitalPins;
        long softAnchor;
        bool softPending;
        long anchor;
        bool hasAnchor;
        OscilloscopeTriggerType lastType;

        public ScopeBuffer(OscilloscopeVisualizer settings)
        {
            this.settings = settings;
            lastType = settings.TriggerType;
        }

        public object Sync { get; } = new();

        /// <summary>Gets or sets a value indicating whether incoming samples are recorded.</summary>
        public bool Running { get; set; } = true;

        /// <summary>Gets a value indicating whether a single capture is armed.</summary>
        public bool SingleArmed { get; private set; }

        /// <summary>Gets a value indicating whether the last resolved window was triggered.</summary>
        public bool Triggered { get; private set; }

        /// <summary>Gets a value indicating whether the buffer holds digital samples (one channel per pin).</summary>
        public bool IsDigital { get; private set; }

        public int ChannelCount => IsDigital ? digitalPins : ring.Length;
        public string[] Names { get; private set; } = Array.Empty<string>();
        public double Frequency { get; private set; } = 1;
        public long BeginIndex { get; private set; }
        public long EndIndex { get; private set; }
        public long LastLost { get; private set; }
        public long LastCorrupted { get; private set; }
        public long TotalLost { get; private set; }

        /// <summary>Gets a sample: volts for an analog channel, 0 or 1 for a digital pin.</summary>
        public float Sample(int channel, long index)
        {
            var slot = (int)(index & (Capacity - 1));
            return IsDigital ? (digitalRing[slot] >> channel) & 1 : ring[channel][slot];
        }

        /// <summary>Records a frame.</summary>
        public void Append(AnalogInputFrame frame)
        {
            var data = frame.Data;
            var rows = data.Rows;
            var cols = Math.Min(frame.SampleCount, data.Cols);
            if (rows == 0 || cols == 0) return;

            using var samples = new Mat(rows, cols, Depth.F64, 1);
            using (var source = data.GetSubRect(new Rect(0, 0, cols, rows))) CV.Convert(source, samples);
            var values = new double[rows * cols];
            System.Runtime.InteropServices.Marshal.Copy(samples.Data, values, 0, values.Length);

            var metadata = frame.Metadata;
            if (metadata.SampleFormat == SampleFormat.Raw)
            {
                for (int r = 0; r < rows; r++)
                {
                    for (int c = 0; c < cols; c++) values[r * cols + c] = values[r * cols + c] * metadata.RawScales[r] + metadata.Offsets[r];
                }
            }
            Append(frame.SampleIndex, frame.Frequency, rows, cols, values, metadata.Channels, metadata.Ranges, frame.Lost, frame.Corrupted);
        }

        /// <summary>Records a digital frame.</summary>
        public void Append(DigitalInputFrame frame)
        {
            var data = frame.Data;
            var count = Math.Min(frame.SampleCount, data.Cols);
            if (data.Rows == 0 || count == 0) return;

            var samples = new int[count];
            using (var source = data.GetSubRect(new Rect(0, 0, count, 1)))
            using (var copy = new Mat(1, count, Depth.S32, 1))
            {
                CV.Copy(source, copy);
                System.Runtime.InteropServices.Marshal.Copy(copy.Data, samples, 0, count);
            }
            AppendDigital(frame.SampleIndex, frame.Frequency, frame.Metadata.PinCount, samples, frame.Lost, frame.Corrupted);
        }

        /// <summary>Records digital samples: one integer per sample, where bit N is pin N.</summary>
        public void AppendDigital(long sampleIndex, double frequency, int pinCount, int[] samples, long lost, long corrupted)
        {
            lock (Sync)
            {
                LastLost = lost;
                LastCorrupted = corrupted;
                TotalLost += lost;
                if (!Running) return;

                if (!IsDigital || digitalPins != Math.Max(1, Math.Min(32, pinCount)) || Frequency != frequency) ConfigureDigital(pinCount, frequency);
                if (sampleIndex != EndIndex)
                {
                    BeginIndex = EndIndex = sampleIndex;
                    hasAnchor = false;
                }

                var mask = Capacity - 1;
                for (int c = 0; c < samples.Length; c++) digitalRing[(int)((EndIndex + c) & mask)] = samples[c];
                EndIndex += samples.Length;
                if (EndIndex - BeginIndex > Capacity) BeginIndex = EndIndex - Capacity;
            }
        }

        void ConfigureDigital(int pinCount, double frequency)
        {
            IsDigital = true;
            ring = Array.Empty<float[]>();
            digitalRing = new int[Capacity];
            digitalPins = Math.Max(1, Math.Min(32, pinCount));
            Names = new string[digitalPins];
            for (int pin = 0; pin < digitalPins; pin++) Names[pin] = "D" + pin.ToString(System.Globalization.CultureInfo.InvariantCulture);
            while (settings.Channels.Count < digitalPins) settings.Channels.Add(new OscilloscopeChannel());

            Frequency = frequency;
            BeginIndex = EndIndex = 0;
            hasAnchor = false;
            softPending = false;
        }

        /// <summary>Records samples given as a row-major matrix of volts.</summary>
        public void Append(long sampleIndex, double frequency, int rows, int cols, double[] values, int[] channelIds, double[] ranges, long lost, long corrupted)
        {
            lock (Sync)
            {
                LastLost = lost;
                LastCorrupted = corrupted;
                TotalLost += lost;
                if (!Running) return;

                if (IsDigital || ring.Length != rows || Frequency != frequency) Configure(rows, frequency, channelIds, ranges);
                // A discontinuity (lost samples, or a new triggered capture) restarts the record.
                if (sampleIndex != EndIndex)
                {
                    BeginIndex = EndIndex = sampleIndex;
                    hasAnchor = false;
                }

                var mask = Capacity - 1;
                for (int r = 0; r < rows; r++)
                {
                    var buffer = ring[r];
                    for (int c = 0; c < cols; c++) buffer[(int)((EndIndex + c) & mask)] = (float)values[r * cols + c];
                }
                EndIndex += cols;
                if (EndIndex - BeginIndex > Capacity) BeginIndex = EndIndex - Capacity;
            }
        }

        void Configure(int rows, double frequency, int[] channelIds, double[] ranges)
        {
            IsDigital = false;
            digitalRing = Array.Empty<int>();
            digitalPins = 0;
            ring = new float[rows][];
            Names = new string[rows];
            for (int r = 0; r < rows; r++)
            {
                ring[r] = new float[Capacity];
                Names[r] = (r < channelIds.Length ? channelIds[r] + 1 : r + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            // Channels the user has not configured start with a scale that fits the input range.
            while (settings.Channels.Count < rows)
            {
                var range = settings.Channels.Count < ranges.Length ? ranges[settings.Channels.Count] : 5;
                settings.Channels.Add(new OscilloscopeChannel { VoltsPerDivision = NearestVoltsPerDivision(range / 8) });
            }

            Frequency = frequency;
            BeginIndex = EndIndex = 0;
            hasAnchor = false;
            softPending = false;
        }

        static readonly double[] Scales = { 0.001, 0.002, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5, 10 };

        static double NearestVoltsPerDivision(double minimum)
        {
            foreach (var scale in Scales) if (scale >= minimum) return scale;
            return Scales[Scales.Length - 1];
        }

        /// <summary>Requests a software capture at the current end of the record.</summary>
        public void RequestSoftwareTrigger()
        {
            lock (Sync)
            {
                if (!Running || settings.TriggerType != OscilloscopeTriggerType.Software || settings.TriggerMode == OscilloscopeTriggerMode.Off) return;
                softAnchor = EndIndex;
                softPending = true;
            }
        }

        /// <summary>Arms a single capture: the record restarts and stops after the next trigger.</summary>
        public void Arm()
        {
            SingleArmed = true;
            Running = true;
            hasAnchor = false;
            softPending = false;
            BeginIndex = EndIndex;
        }

        /// <summary>Stops arming a single capture.</summary>
        public void Disarm() => SingleArmed = false;

        /// <summary>
        /// Chooses what to display: returns the index of the first sample of a screen of <paramref name="window"/>
        /// samples with the trigger at sample <paramref name="pre"/>, or <see cref="long.MinValue"/> when waiting for a trigger.
        /// </summary>
        public long ResolveWindow(long window, long pre)
        {
            var post = window - pre;
            var mode = settings.TriggerMode;
            var type = settings.TriggerType;
            if (type != lastType)
            {
                lastType = type;
                hasAnchor = false;
                softPending = false;
            }
            Triggered = false;

            if (EndIndex - BeginIndex < window)
            {
                // Not enough samples to fill the screen yet: draw from the start of the record.
                hasAnchor = false;
                return BeginIndex;
            }

            long found = 0;
            var isNew = false;
            if (type == OscilloscopeTriggerType.Software)
            {
                if (softPending && softAnchor - pre < BeginIndex) softPending = false; // too old to show
                else if (softPending && softAnchor + post <= EndIndex)
                {
                    found = softAnchor;
                    isNew = true;
                    softPending = false;
                }
            }
            else if ((mode != OscilloscopeTriggerMode.Off || SingleArmed) && (Running || !hasAnchor || SingleArmed))
            {
                var low = BeginIndex + Math.Max(pre, 1);
                var high = EndIndex - post;
                isNew = high >= low && FindEdge(low, high, out found);
            }

            if (isNew)
            {
                anchor = found;
                hasAnchor = true;
                Triggered = true;
                if (SingleArmed)
                {
                    SingleArmed = false;
                    Running = false;
                }
                return anchor - pre;
            }

            var hold = type == OscilloscopeTriggerType.Software || mode == OscilloscopeTriggerMode.Normal || SingleArmed || !Running;
            if (hasAnchor && hold && anchor - pre >= BeginIndex && anchor + post <= EndIndex)
            {
                Triggered = true;
                return anchor - pre;
            }

            if (mode == OscilloscopeTriggerMode.Normal || SingleArmed) return long.MinValue;
            return EndIndex - window; // Off / Auto: free-run on the latest samples
        }

        bool FindEdge(long low, long high, out long found)
        {
            var channel = Math.Max(0, Math.Min(ChannelCount - 1, settings.TriggerChannel));
            var level = IsDigital ? 0.5f : (float)settings.TriggerLevel;
            var slope = settings.TriggerSlope;
            for (long i = high; i >= low; i--)
            {
                var previous = Sample(channel, i - 1);
                var current = Sample(channel, i);
                var rise = previous < level && current >= level;
                var fall = previous > level && current <= level;
                if ((slope == OscilloscopeTriggerSlope.Rising && rise) ||
                    (slope == OscilloscopeTriggerSlope.Falling && fall) ||
                    (slope == OscilloscopeTriggerSlope.Either && (rise || fall)))
                {
                    found = i;
                    return true;
                }
            }
            found = 0;
            return false;
        }
    }
}
