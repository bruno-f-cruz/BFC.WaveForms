using System;
using System.ComponentModel;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Bonsai;
using WaveForms.Net;

namespace BFC.WaveForms
{
    /// <summary>The kind of signal produced by <see cref="DigitalOutputPatternGenerator"/>.</summary>
    public enum DigitalPatternType
    {
        /// <summary>A square wave at <see cref="DigitalOutputPatternGenerator.Frequency"/> and duty cycle.</summary>
        Pulse,
        /// <summary>A repeating bit pattern clocked at <see cref="DigitalOutputPatternGenerator.Frequency"/> bits per second.</summary>
        Pattern,
        /// <summary>Random bits clocked at <see cref="DigitalOutputPatternGenerator.Frequency"/> bits per second.</summary>
        Random
    }

    /// <summary>Generates a pulse train, bit pattern or random signal on one digital pin while the workflow runs.</summary>
    [Description("Generates a pulse train, repeating bit pattern or random bits on a digital pin for as long as the workflow runs. Properties apply live.")]
    public class DigitalOutputPatternGenerator : Source<Unit>
    {
        readonly object sync = new();
        DigitalOut? instrument;
        DigitalOutChannel? active;
        DigitalPatternType type = DigitalPatternType.Pulse;
        double frequency = 1000;
        double dutyCycle = 0.5;
        string pattern = "10";
        DigitalOutIdle idle = DigitalOutIdle.Low;
        double runTime;
        double waitTime;
        int repeat;
        TriggerSource triggerSource = TriggerSource.None;

        /// <summary>Gets or sets the serial number of the device.</summary>
        [Category("Device")]
        [TypeConverter(typeof(SerialNumberConverter))]
        public string? SerialNumber { get; set; }

        /// <summary>Gets or sets the pin (DIO index).</summary>
        [Category("Device")]
        public int Pin { get; set; }

        /// <summary>Gets or sets the signal type.</summary>
        [Category("Signal")]
        public DigitalPatternType Type { get => type; set { type = value; Refresh(); } }

        /// <summary>Gets or sets the pulse frequency, or the bit rate for patterns and random bits, in Hz.</summary>
        [Category("Signal")]
        public double Frequency { get => frequency; set { frequency = value; Refresh(); } }

        /// <summary>Gets or sets the duty cycle (0 to 1, exclusive) of a pulse train.</summary>
        [Category("Signal")]
        public double DutyCycle { get => dutyCycle; set { dutyCycle = value; Refresh(); } }

        /// <summary>Gets or sets the repeating pattern as a string of 0 and 1.</summary>
        [Category("Signal")]
        [Description("The repeating pattern as a string of 0 and 1, sent first character first.")]
        public string Pattern { get => pattern; set { pattern = value ?? string.Empty; Refresh(); } }

        /// <summary>Gets or sets the pin level while idle.</summary>
        [Category("Signal")]
        public DigitalOutIdle Idle { get => idle; set { idle = value; Refresh(); } }

        /// <summary>Gets or sets how long the output runs in seconds; 0 runs until the workflow stops.</summary>
        [Category("Timing")]
        public double RunTime { get => runTime; set { runTime = value; Refresh(); } }

        /// <summary>Gets or sets the delay in seconds before the output starts.</summary>
        [Category("Timing")]
        public double WaitTime { get => waitTime; set { waitTime = value; Refresh(); } }

        /// <summary>Gets or sets how many times the run repeats; 0 repeats indefinitely.</summary>
        [Category("Timing")]
        public int Repeat { get => repeat; set { repeat = value; Refresh(); } }

        /// <summary>Gets or sets the trigger source that starts the output.</summary>
        [Category("Timing")]
        public TriggerSource TriggerSource { get => triggerSource; set { triggerSource = value; Refresh(); } }

        internal static bool[] ParsePattern(string text)
        {
            var bits = new bool[text.Length];
            for (int i = 0; i < text.Length; i++)
            {
                bits[i] = text[i] switch
                {
                    '1' => true,
                    '0' => false,
                    _ => throw new ArgumentException($"The pattern may only contain 0 and 1, but has '{text[i]}'.", nameof(text))
                };
            }
            return bits;
        }

        void Refresh()
        {
            lock (sync)
            {
                if (instrument != null && active != null) Configure(instrument, active, start: false);
            }
        }

        void Configure(DigitalOut owner, DigitalOutChannel channel, bool start)
        {
            channel.Enabled = true;
            channel.Idle = idle;
            switch (type)
            {
                case DigitalPatternType.Pulse:
                    channel.SetPulse(frequency, dutyCycle);
                    break;
                case DigitalPatternType.Pattern:
                    channel.Type = DigitalOutType.Custom;
                    channel.SetBitRate(frequency);
                    channel.SetPattern(ParsePattern(pattern));
                    break;
                default:
                    channel.Type = DigitalOutType.Random;
                    channel.SetBitRate(frequency);
                    break;
            }
            owner.RunTime = runTime;
            owner.WaitTime = waitTime;
            owner.Repeat = (uint)Math.Max(0, repeat);
            owner.TriggerSource = triggerSource;
            if (start) owner.Start();
            else owner.Apply();
        }

        /// <inheritdoc/>
        public override IObservable<Unit> Generate()
        {
            return Observable.Create<Unit>(_ =>
            {
                var reservation = DeviceManager.Reserve(SerialNumber);
                try
                {
                    var digitalOut = reservation.Device.DigitalOut
                        ?? throw new InvalidOperationException($"{reservation.Device} has no DigitalOut instrument.");
                    if (Pin < 0 || Pin >= digitalOut.Channels.Count)
                        throw new InvalidOperationException($"Pin {Pin} does not exist; the device has {digitalOut.Channels.Count} digital output(s).");
                    var channel = digitalOut.Channels[Pin];
                    lock (sync)
                    {
                        digitalOut.Reset();
                        Configure(digitalOut, channel, start: true);
                        instrument = digitalOut;
                        active = channel;
                    }
                    return Disposable.Create(() =>
                    {
                        lock (sync)
                        {
                            instrument = null;
                            active = null;
                            digitalOut.Stop();
                            digitalOut.Reset();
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
}
