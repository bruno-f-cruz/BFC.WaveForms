using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Serialization;
using Bonsai;
using OpenCV.Net;
using WaveForms.Net;

namespace BFC.WaveForms
{
    /// <summary>
    /// Acquires analog frames from the AnalogIn (oscilloscope) instrument of a WaveForms device.
    /// </summary>
    /// <remarks>
    /// In <see cref="AnalogInputMode.Continuous"/> mode the device streams samples and each frame holds the next
    /// <see cref="BufferLength"/> samples. In <see cref="AnalogInputMode.Triggered"/> mode each frame is one
    /// buffer, captured on the trigger. Use one AnalogInput per device.
    /// </remarks>
    [Description("Acquires analog frames from the AnalogIn (oscilloscope) instrument of a WaveForms device.")]
    public class AnalogInput : Source<AnalogInputFrame>
    {
        /// <summary>Gets or sets the serial number of the device. Empty selects the first device.</summary>
        [Category("Device")]
        [TypeConverter(typeof(SerialNumberConverter))]
        [Description("The serial number of the device. Empty selects the first device.")]
        public string? SerialNumber { get; set; }

        /// <summary>Gets or sets the acquisition mode.</summary>
        [Category("Acquisition")]
        [Description("Continuous streams samples; Triggered captures one buffer per trigger.")]
        public AnalogInputMode Mode { get; set; } = AnalogInputMode.Continuous;

        /// <summary>Gets or sets the sample frequency in Hz.</summary>
        [Category("Acquisition")]
        [Description("The sample frequency in Hz.")]
        public double Frequency { get; set; } = 10000;

        /// <summary>Gets or sets the number of samples per channel in each frame.</summary>
        [Category("Acquisition")]
        [Description("The number of samples per channel in each frame. In continuous mode, 0 emits whatever is available at each poll.")]
        public int BufferLength { get; set; } = 1000;

        /// <summary>Gets or sets the length of a continuous record in seconds; 0 records until stopped.</summary>
        [Category("Acquisition")]
        [Description("The length of a continuous record in seconds; 0 records until the workflow stops.")]
        public double RecordLength { get; set; }

        /// <summary>Gets or sets whether frames hold volts or raw 16-bit samples.</summary>
        [Category("Acquisition")]
        [Description("Volts (64-bit floating point) or raw 16-bit samples.")]
        public SampleFormat SampleFormat { get; set; } = SampleFormat.Volts;

        /// <summary>Gets the channels to acquire, in frame row order.</summary>
        [Category("Acquisition")]
        [Description("The channels to acquire, in frame row order. Channel 0 is the first scope input. Empty acquires channel 0 with a 5 V range.")]
        [XmlArrayItem("Channel")]
        public Collection<AnalogInputChannel> Channels { get; } = new();

        AnalogInputChannel[] GetChannels() => Channels.Count > 0 ? Channels.ToArray() : new[] { new AnalogInputChannel() };

        /// <summary>Gets or sets the trigger source.</summary>
        [Category("Trigger")]
        [Description("The trigger source. None starts immediately; DetectorAnalogIn triggers on the input signal; PC triggers from TriggerDevice.")]
        public TriggerSource TriggerSource { get; set; } = TriggerSource.None;

        /// <summary>Gets or sets the channel watched by the trigger detector.</summary>
        [Category("Trigger")]
        [Description("The channel watched by the analog trigger detector.")]
        public int TriggerChannel { get; set; }

        /// <summary>Gets or sets the trigger level in volts.</summary>
        [Category("Trigger")]
        [Description("The analog trigger level in volts.")]
        public double TriggerLevel { get; set; }

        /// <summary>Gets or sets the trigger slope.</summary>
        [Category("Trigger")]
        [Description("The analog trigger slope.")]
        public TriggerSlope TriggerCondition { get; set; } = TriggerSlope.Rise;

        /// <summary>Gets or sets the trigger position in seconds relative to the buffer center (triggered mode).</summary>
        [Category("Trigger")]
        [Description("The trigger position in seconds relative to the buffer center (triggered mode).")]
        public double TriggerPosition { get; set; }

        /// <summary>Gets or sets the auto trigger timeout in seconds; 0 waits for a trigger indefinitely.</summary>
        [Category("Trigger")]
        [Description("Triggered mode: seconds to wait before triggering automatically; 0 waits indefinitely.")]
        public double TriggerAutoTimeout { get; set; }

        /// <summary>Gets or sets how often to poll the device for data, in milliseconds.</summary>
        [Category("Advanced")]
        [Description("How often to poll the device for data, in milliseconds. Affects latency only, not sample timing.")]
        public int PollInterval { get; set; } = 1;

        /// <summary>Gets or sets whether lost or corrupted samples raise an error instead of being reported in the frame.</summary>
        [Category("Advanced")]
        [Description("Raise an error when samples are lost or corrupted, instead of only reporting them in each frame.")]
        public bool ThrowOnDataLoss { get; set; }

        /// <inheritdoc/>
        public override IObservable<AnalogInputFrame> Generate()
        {
            return Observable.Create<AnalogInputFrame>((observer, cancellationToken) => Task.Factory.StartNew(() =>
            {
                using var reservation = DeviceManager.Reserve(SerialNumber);
                var analogIn = reservation.Device.AnalogIn
                    ?? throw new InvalidOperationException($"{reservation.Device} has no AnalogIn instrument.");
                Configure(analogIn);
                var metadata = ReadMetadata(reservation.Device.Info.SerialNumber, analogIn);
                if (SampleFormat == SampleFormat.Raw) Run<short>(analogIn, Depth.S16, metadata, observer, cancellationToken);
                else Run<double>(analogIn, Depth.F64, metadata, observer, cancellationToken);
            }, cancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default));
        }

        void Configure(AnalogIn analogIn)
        {
            var continuous = Mode == AnalogInputMode.Continuous;
            lock (analogIn.SyncRoot)
            {
                analogIn.Reset();
                analogIn.AcquisitionMode = continuous ? AcquisitionMode.Record : AcquisitionMode.Single;
                analogIn.Frequency = Frequency;
                if (continuous) analogIn.RecordLength = RecordLength;
                else
                {
                    if (BufferLength <= 0) throw new InvalidOperationException("BufferLength must be positive in triggered mode.");
                    analogIn.BufferSize = BufferLength;
                }

                foreach (var settings in GetChannels())
                {
                    if (settings.Channel < 0 || settings.Channel >= analogIn.Channels.Count)
                        throw new InvalidOperationException($"Channel {settings.Channel} does not exist; the device has {analogIn.Channels.Count} channel(s).");
                    var channel = analogIn.Channels[settings.Channel];
                    channel.Range = settings.Range;
                    channel.Offset = settings.Offset;
                    if (settings.Filter.HasValue) channel.Filter = settings.Filter.Value;
                }

                var trigger = analogIn.Trigger;
                trigger.Source = TriggerSource;
                if (TriggerSource == TriggerSource.DetectorAnalogIn)
                {
                    trigger.Type = TriggerType.Edge;
                    trigger.Channel = TriggerChannel;
                    trigger.Level = TriggerLevel;
                    trigger.Condition = TriggerCondition;
                }
                if (!continuous)
                {
                    trigger.Position = TriggerPosition;
                    trigger.AutoTimeout = TriggerAutoTimeout;
                }
            }
        }

        AnalogInputMetadata ReadMetadata(string serialNumber, AnalogIn analogIn)
        {
            var channels = GetChannels().Select(channel => channel.Channel).ToArray();
            lock (analogIn.SyncRoot)
            {
                return new AnalogInputMetadata(
                    serialNumber,
                    SampleFormat,
                    analogIn.Frequency,
                    channels,
                    channels.Select(channel => analogIn.Channels[channel].Range).ToArray(),
                    channels.Select(channel => analogIn.Channels[channel].Offset).ToArray());
            }
        }

        void Run<TSample>(AnalogIn analogIn, Depth depth, AnalogInputMetadata metadata, IObserver<AnalogInputFrame> observer, CancellationToken cancellationToken)
            where TSample : unmanaged
        {
            var channels = GetChannels().Select(channel => channel.Channel).ToArray();
            var samplesPerFrame = Mode == AnalogInputMode.Continuous ? Math.Max(0, BufferLength) : 0;
            var reader = new AnalogInReader<Mat, TSample>(analogIn, channels, samplesPerFrame, new MatFrameAllocator<TSample>(depth))
            {
                PollInterval = TimeSpan.FromMilliseconds(Math.Max(0, PollInterval)),
            };
            reader.Start();
            try
            {
                while (reader.TryRead(out var data, out var info, cancellationToken))
                {
                    if (ThrowOnDataLoss && (info.Lost > 0 || info.Corrupted > 0))
                        throw new InvalidOperationException($"{info.Lost} samples lost and {info.Corrupted} corrupted at sample {info.SampleIndex}. Reduce the frequency or the number of channels.");
                    observer.OnNext(new AnalogInputFrame(data, info, metadata));
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            finally
            {
                reader.Stop();
            }
        }
    }

    /// <summary>The settings of one acquired channel.</summary>
    public class AnalogInputChannel
    {
        /// <summary>Gets or sets the channel index; 0 is the first scope input.</summary>
        [Description("The channel index; 0 is the first scope input.")]
        public int Channel { get; set; }

        /// <summary>Gets or sets the input range (peak to peak) in volts.</summary>
        [Description("The input range (peak to peak) in volts. The device picks the nearest supported range.")]
        public double Range { get; set; } = 5;

        /// <summary>Gets or sets the input offset in volts.</summary>
        [Description("The input offset in volts.")]
        public double Offset { get; set; }

        /// <summary>Gets or sets the sample filter, or null for the device default.</summary>
        [Description("The sample filter, or empty for the device default (decimate).")]
        public AnalogInFilter? Filter { get; set; }

        /// <inheritdoc/>
        public override string ToString() => $"Channel {Channel} ({Range} V)";
    }

    /// <summary>Specifies how <see cref="AnalogInput"/> acquires frames.</summary>
    public enum AnalogInputMode
    {
        /// <summary>Stream samples continuously.</summary>
        Continuous,
        /// <summary>Capture one buffer per trigger.</summary>
        Triggered,
    }

    /// <summary>Specifies the sample format of analog frames.</summary>
    public enum SampleFormat
    {
        /// <summary>Samples in volts (64-bit floating point).</summary>
        Volts,
        /// <summary>Raw 16-bit samples.</summary>
        Raw,
    }
}
