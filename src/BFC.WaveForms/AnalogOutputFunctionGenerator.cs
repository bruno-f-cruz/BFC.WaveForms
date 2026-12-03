using System;
using System.ComponentModel;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Bonsai;
using WaveForms.Net;

namespace BFC.WaveForms
{
    /// <summary>
    /// Generates a waveform on an AnalogOut (function generator) channel for as long as the workflow runs, with
    /// optional amplitude and frequency modulation.
    /// </summary>
    /// <remarks>
    /// The channel starts when the workflow starts and stops when it ends. Properties are applied to the device
    /// immediately, also while running, so they can be driven by property mappings. The operator never emits.
    /// An unsupported channel, waveform or modulation raises an error when the workflow starts.
    /// </remarks>
    [Description("Generates a waveform on an AnalogOut channel for as long as the workflow runs, with optional AM and FM. Properties apply live.")]
    public class AnalogOutputFunctionGenerator : Source<Unit>
    {
        readonly object sync = new();
        AnalogOutChannel? active;
        string? serialNumber;
        int channel;
        AnalogOutFunction waveform = AnalogOutFunction.Sine;
        double frequency = 1000;
        double amplitude = 1;
        double offset;
        double symmetry = 50;
        double phase;
        double runTime;
        double waitTime;
        int repeat;
        TriggerSource triggerSource = TriggerSource.None;
        AnalogOutputModulation amplitudeModulation = new();
        AnalogOutputModulation frequencyModulation = new();

        /// <summary>Initializes a new instance of the <see cref="AnalogOutputFunctionGenerator"/> class.</summary>
        public AnalogOutputFunctionGenerator()
        {
            amplitudeModulation.Changed = Refresh;
            frequencyModulation.Changed = Refresh;
        }

        /// <summary>Gets or sets the serial number of the device. Empty selects the first device.</summary>
        [Category("Device")]
        [TypeConverter(typeof(SerialNumberConverter))]
        [Description("The serial number of the device. Empty selects the first device.")]
        public string? SerialNumber { get => serialNumber; set => serialNumber = value; }

        /// <summary>Gets or sets the output channel; 0 is W1.</summary>
        [Category("Device")]
        [Description("The output channel; 0 is W1. Changing it while running takes effect on the next start.")]
        public int Channel { get => channel; set => channel = value; }

        /// <summary>Gets or sets the carrier waveform.</summary>
        [Category("Carrier")]
        [Description("The carrier waveform. Custom and Play are not supported here; use AnalogOutput to play data.")]
        public AnalogOutFunction Waveform { get => waveform; set => Set(ref waveform, value); }

        /// <summary>Gets or sets the carrier frequency in Hz.</summary>
        [Category("Carrier")]
        [Description("The carrier frequency in Hz.")]
        public double Frequency { get => frequency; set => Set(ref frequency, value); }

        /// <summary>Gets or sets the carrier amplitude in volts.</summary>
        [Category("Carrier")]
        [Description("The carrier amplitude in volts (peak).")]
        public double Amplitude { get => amplitude; set => Set(ref amplitude, value); }

        /// <summary>Gets or sets the carrier offset in volts.</summary>
        [Category("Carrier")]
        [Description("The carrier offset in volts.")]
        public double Offset { get => offset; set => Set(ref offset, value); }

        /// <summary>Gets or sets the carrier symmetry in percent.</summary>
        [Category("Carrier")]
        [Description("The carrier symmetry in percent (duty cycle of a square or pulse, position of a triangle peak).")]
        public double Symmetry { get => symmetry; set => Set(ref symmetry, value); }

        /// <summary>Gets or sets the carrier phase in degrees.</summary>
        [Category("Carrier")]
        [Description("The carrier phase in degrees.")]
        public double Phase { get => phase; set => Set(ref phase, value); }

        /// <summary>Gets or sets the amplitude modulation.</summary>
        [Category("Modulation")]
        [Description("Amplitude modulation of the carrier. The amplitude is the modulation depth in percent.")]
        public AnalogOutputModulation AmplitudeModulation
        {
            get => amplitudeModulation;
            set
            {
                amplitudeModulation = value ?? new AnalogOutputModulation();
                amplitudeModulation.Changed = Refresh;
                Refresh();
            }
        }

        /// <summary>Gets or sets the frequency modulation.</summary>
        [Category("Modulation")]
        [Description("Frequency modulation of the carrier. The amplitude is the frequency deviation in percent.")]
        public AnalogOutputModulation FrequencyModulation
        {
            get => frequencyModulation;
            set
            {
                frequencyModulation = value ?? new AnalogOutputModulation();
                frequencyModulation.Changed = Refresh;
                Refresh();
            }
        }

        /// <summary>Gets or sets how long the channel runs in seconds; 0 runs until the workflow stops.</summary>
        [Category("Timing")]
        [Description("How long the channel runs in seconds; 0 runs until the workflow stops.")]
        public double RunTime { get => runTime; set => Set(ref runTime, value); }

        /// <summary>Gets or sets the delay in seconds between the start (or trigger) and the output.</summary>
        [Category("Timing")]
        [Description("The delay in seconds between the start (or trigger) and the output.")]
        public double WaitTime { get => waitTime; set => Set(ref waitTime, value); }

        /// <summary>Gets or sets how many times the run repeats; 0 repeats indefinitely.</summary>
        [Category("Timing")]
        [Description("How many times the run repeats; 0 repeats indefinitely.")]
        public int Repeat { get => repeat; set => Set(ref repeat, value); }

        /// <summary>Gets or sets the trigger source that starts the output.</summary>
        [Category("Timing")]
        [Description("The trigger source that starts the output. None starts it immediately; PC starts it from TriggerDevice.")]
        public TriggerSource TriggerSource { get => triggerSource; set => Set(ref triggerSource, value); }

        void Set<T>(ref T field, T value)
        {
            field = value;
            Refresh();
        }

        /// <summary>Sends the current properties to the device if the generator is running.</summary>
        void Refresh()
        {
            lock (sync)
            {
                if (active != null) Configure(active, start: false);
            }
        }

        void Configure(AnalogOutChannel target, bool start)
        {
            {
                var carrier = target.Carrier;
                carrier.Enabled = true;
                carrier.Function = waveform;
                carrier.Frequency = frequency;
                carrier.Amplitude = amplitude;
                carrier.Offset = offset;
                carrier.Symmetry = symmetry;
                carrier.Phase = phase;
                amplitudeModulation.ApplyTo(target.AmplitudeModulation);
                frequencyModulation.ApplyTo(target.FrequencyModulation);
                target.RunTime = runTime;
                target.WaitTime = waitTime;
                target.Repeat = repeat;
                target.TriggerSource = triggerSource;
                if (start) target.Start();
                else target.Apply();
            }
        }

        /// <inheritdoc/>
        public override IObservable<Unit> Generate()
        {
            return Observable.Create<Unit>(_ =>
            {
                var reservation = DeviceManager.Reserve(SerialNumber);
                try
                {
                    var analogOut = reservation.Device.AnalogOut
                        ?? throw new InvalidOperationException($"{reservation.Device} has no AnalogOut instrument.");
                    if (channel < 0 || channel >= analogOut.Channels.Count)
                        throw new InvalidOperationException($"Channel {channel} does not exist; the device has {analogOut.Channels.Count} output channel(s).");
                    var target = analogOut.Channels[channel];
                    lock (sync)
                    {
                        target.Reset();
                        Configure(target, start: true);
                        active = target;
                    }
                    return Disposable.Create(() =>
                    {
                        lock (sync)
                        {
                            active = null;
                            target.Stop();
                            target.Reset();
                        }
                        reservation.Dispose();
                    });
                }
                catch
                {
                    reservation.Dispose();
                    throw;
                }
            });
        }
    }

    /// <summary>The settings of an amplitude or frequency modulation signal of <see cref="AnalogOutputFunctionGenerator"/>.</summary>
    public class AnalogOutputModulation
    {
        bool enabled;
        AnalogOutFunction waveform = AnalogOutFunction.Sine;
        double frequency = 10;
        double amplitude = 50;
        double offset;
        double symmetry = 50;
        double phase;

        internal Action? Changed { get; set; }

        /// <summary>Gets or sets whether the modulation is active.</summary>
        [Description("Whether the modulation is active.")]
        public bool Enabled { get => enabled; set { enabled = value; Changed?.Invoke(); } }

        /// <summary>Gets or sets the waveform of the modulating signal.</summary>
        [Description("The waveform of the modulating signal.")]
        public AnalogOutFunction Waveform { get => waveform; set { waveform = value; Changed?.Invoke(); } }

        /// <summary>Gets or sets the frequency of the modulating signal in Hz.</summary>
        [Description("The frequency of the modulating signal in Hz.")]
        public double Frequency { get => frequency; set { frequency = value; Changed?.Invoke(); } }

        /// <summary>Gets or sets the modulation amplitude in percent: the depth for AM, the frequency deviation for FM.</summary>
        [Description("The modulation amplitude in percent: the depth for amplitude modulation, the frequency deviation for frequency modulation.")]
        public double Amplitude { get => amplitude; set { amplitude = value; Changed?.Invoke(); } }

        /// <summary>Gets or sets the offset of the modulating signal in percent.</summary>
        [Description("The offset of the modulating signal in percent.")]
        public double Offset { get => offset; set { offset = value; Changed?.Invoke(); } }

        /// <summary>Gets or sets the symmetry of the modulating signal in percent.</summary>
        [Description("The symmetry of the modulating signal in percent.")]
        public double Symmetry { get => symmetry; set { symmetry = value; Changed?.Invoke(); } }

        /// <summary>Gets or sets the phase of the modulating signal in degrees.</summary>
        [Description("The phase of the modulating signal in degrees.")]
        public double Phase { get => phase; set { phase = value; Changed?.Invoke(); } }

        internal void ApplyTo(AnalogOutNode node)
        {
            node.Enabled = enabled;
            if (!enabled) return;
            node.Function = waveform;
            node.Frequency = frequency;
            node.Amplitude = amplitude;
            node.Offset = offset;
            node.Symmetry = symmetry;
            node.Phase = phase;
        }

        /// <inheritdoc/>
        public override string ToString() => enabled ? $"{waveform} {frequency} Hz, {amplitude}%" : "Off";
    }
}
