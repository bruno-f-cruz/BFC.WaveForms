using System;
using System.ComponentModel;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bonsai;
using OpenCV.Net;
using WaveForms.Net;

namespace BFC.WaveForms
{
    /// <summary>
    /// Acquires digital frames from the DigitalIn (logic analyzer) instrument of a WaveForms device.
    /// </summary>
    /// <remarks>
    /// The same model as <see cref="AnalogInput"/>. In <see cref="DigitalInputMode.Continuous"/> mode the device
    /// streams samples and each frame holds the next <see cref="BufferLength"/> samples. In
    /// <see cref="DigitalInputMode.Triggered"/> mode each frame is one buffer, captured on the trigger. Each sample
    /// is one integer holding every pin: bit N is DIO N. Use one DigitalInput per device.
    /// </remarks>
    [Description("Acquires digital frames from the DigitalIn (logic analyzer) instrument of a WaveForms device. Each sample is an integer: bit N is DIO N.")]
    public class DigitalInput : Source<DigitalInputFrame>
    {
        /// <summary>Gets or sets the serial number of the device. Empty selects the first device.</summary>
        [Category("Device")]
        [TypeConverter(typeof(SerialNumberConverter))]
        [Description("The serial number of the device. Empty selects the first device.")]
        public string? SerialNumber { get; set; }

        /// <summary>Gets or sets the acquisition mode.</summary>
        [Category("Acquisition")]
        [Description("Continuous streams samples; Triggered captures one buffer per trigger.")]
        public DigitalInputMode Mode { get; set; } = DigitalInputMode.Continuous;

        /// <summary>Gets or sets the sample frequency in Hz.</summary>
        [Category("Acquisition")]
        [Description("The sample frequency in Hz. The device uses its internal clock divided by an integer, so the applied frequency is reported in each frame.")]
        public double Frequency { get; set; } = 1000000;

        /// <summary>Gets or sets the number of samples in each frame.</summary>
        [Category("Acquisition")]
        [Description("The number of samples in each frame. In continuous mode, 0 emits whatever is available at each poll.")]
        public int BufferLength { get; set; } = 10000;

        /// <summary>Gets or sets the trigger source.</summary>
        [Category("Trigger")]
        [Description("The trigger source (triggered mode). None starts immediately; DetectorDigitalIn triggers on the pin pattern; PC triggers from TriggerDevice.")]
        public TriggerSource TriggerSource { get; set; } = TriggerSource.None;

        /// <summary>Gets or sets the pins that must be low for the pin pattern trigger.</summary>
        [Category("Trigger")]
        [Description("Pin pattern trigger: pins that must be low (bit N is DIO N).")]
        public uint TriggerLow { get; set; }

        /// <summary>Gets or sets the pins that must be high for the pin pattern trigger.</summary>
        [Category("Trigger")]
        [Description("Pin pattern trigger: pins that must be high (bit N is DIO N).")]
        public uint TriggerHigh { get; set; }

        /// <summary>Gets or sets the pins that must have a rising edge for the pin pattern trigger.</summary>
        [Category("Trigger")]
        [Description("Pin pattern trigger: pins that must have a rising edge (bit N is DIO N).")]
        public uint TriggerRising { get; set; }

        /// <summary>Gets or sets the pins that must have a falling edge for the pin pattern trigger.</summary>
        [Category("Trigger")]
        [Description("Pin pattern trigger: pins that must have a falling edge (bit N is DIO N).")]
        public uint TriggerFalling { get; set; }

        /// <summary>Gets or sets the number of samples kept from before the trigger (triggered mode).</summary>
        [Category("Trigger")]
        [Description("Triggered mode: the number of samples kept from before the trigger. The rest of the buffer follows the trigger.")]
        public int PreTriggerSamples { get; set; }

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
        public override IObservable<DigitalInputFrame> Generate()
        {
            return Observable.Create<DigitalInputFrame>((observer, cancellationToken) => Task.Factory.StartNew(() =>
            {
                using var reservation = DeviceManager.Reserve(SerialNumber);
                var digitalIn = reservation.Device.DigitalIn
                    ?? throw new InvalidOperationException($"{reservation.Device} has no DigitalIn instrument.");
                Configure(digitalIn);
                var metadata = ReadMetadata(reservation.Device.Info.SerialNumber, digitalIn);
                Run(digitalIn, metadata, observer, cancellationToken);
            }, cancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default));
        }

        void Configure(DigitalIn digitalIn)
        {
            var continuous = Mode == DigitalInputMode.Continuous;
            lock (digitalIn.SyncRoot)
            {
                digitalIn.Reset();
                digitalIn.AcquisitionMode = continuous ? AcquisitionMode.Record : AcquisitionMode.Single;
                digitalIn.SampleBits = DigitalIn.SampleBitsFor(digitalIn.PinCount);
                digitalIn.Frequency = Frequency;
                if (!continuous)
                {
                    if (BufferLength <= 0) throw new InvalidOperationException("BufferLength must be positive in triggered mode.");
                    if (PreTriggerSamples < 0 || PreTriggerSamples >= BufferLength)
                        throw new InvalidOperationException("PreTriggerSamples must be at least 0 and less than BufferLength.");
                    digitalIn.BufferSize = BufferLength;
                    digitalIn.TriggerPrefill = (uint)PreTriggerSamples;
                    digitalIn.TriggerPosition = (uint)(BufferLength - PreTriggerSamples);
                    digitalIn.TriggerAutoTimeout = TriggerAutoTimeout;
                }

                digitalIn.TriggerSource = continuous ? TriggerSource.None : TriggerSource;
                if (!continuous && TriggerSource == TriggerSource.DetectorDigitalIn)
                {
                    digitalIn.SetTriggerPattern(TriggerLow, TriggerHigh, TriggerRising, TriggerFalling);
                }
            }
        }

        DigitalInputMetadata ReadMetadata(string serialNumber, DigitalIn digitalIn)
        {
            lock (digitalIn.SyncRoot)
            {
                return new DigitalInputMetadata(serialNumber, digitalIn.Frequency, digitalIn.PinCount, digitalIn.SampleBits);
            }
        }

        void Run(DigitalIn digitalIn, DigitalInputMetadata metadata, IObserver<DigitalInputFrame> observer, CancellationToken cancellationToken)
        {
            var samplesPerFrame = Mode == DigitalInputMode.Continuous ? Math.Max(0, BufferLength) : 0;
            var reader = new DigitalInReader<Mat>(digitalIn, samplesPerFrame, new MatFrameAllocator<int>(Depth.S32))
            {
                PollInterval = TimeSpan.FromMilliseconds(Math.Max(0, PollInterval)),
            };
            reader.Start();
            try
            {
                while (reader.TryRead(out var data, out var info, cancellationToken))
                {
                    if (ThrowOnDataLoss && (info.Lost > 0 || info.Corrupted > 0))
                        throw new InvalidOperationException($"{info.Lost} samples lost and {info.Corrupted} corrupted at sample {info.SampleIndex}. Reduce the frequency.");
                    observer.OnNext(new DigitalInputFrame(data, info, metadata));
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

    /// <summary>Specifies how <see cref="DigitalInput"/> acquires frames.</summary>
    public enum DigitalInputMode
    {
        /// <summary>Stream samples continuously.</summary>
        Continuous,
        /// <summary>Capture one buffer per trigger.</summary>
        Triggered,
    }

    /// <summary>
    /// A frame of digital samples: a single row with one integer per sample, where bit N is pin DIO N.
    /// </summary>
    public partial class DigitalInputFrame
    {
        internal DigitalInputFrame(Mat data, FrameInfo info, DigitalInputMetadata metadata)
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

        /// <summary>Gets the samples: one row of 32-bit integers, where bit N is pin DIO N.</summary>
        public Mat Data { get; }

        /// <summary>
        /// Gets the index of the first sample since the acquisition started, counting lost samples. In triggered
        /// mode, the index of the acquisition.
        /// </summary>
        public long SampleIndex { get; }

        /// <summary>Gets the number of valid samples.</summary>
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

        /// <summary>Gets the acquisition settings as applied by the device.</summary>
        public DigitalInputMetadata Metadata { get; }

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

    /// <summary>The settings of a digital acquisition, read back from the device after configuration.</summary>
    public sealed class DigitalInputMetadata
    {
        internal DigitalInputMetadata(string serialNumber, double frequency, int pinCount, int sampleBits)
        {
            SerialNumber = serialNumber;
            Frequency = frequency;
            PinCount = pinCount;
            SampleBits = sampleBits;
        }

        /// <summary>Gets the serial number of the device.</summary>
        public string SerialNumber { get; }

        /// <summary>Gets the sample frequency in Hz applied by the device.</summary>
        public double Frequency { get; }

        /// <summary>Gets the number of pins in each sample (bit N is DIO N).</summary>
        public int PinCount { get; }

        /// <summary>Gets the number of bits the device stores per sample before they are widened to 32 bits.</summary>
        public int SampleBits { get; }

        /// <inheritdoc/>
        public override string ToString() => $"{SerialNumber}: {PinCount} pin(s) at {Frequency} Hz";
    }
}
