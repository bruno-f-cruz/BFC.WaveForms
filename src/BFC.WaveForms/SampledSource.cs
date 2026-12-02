using System;
using System.ComponentModel;
using System.Reactive.Linq;
using Bonsai;
using WaveForms.Net;

namespace BFC.WaveForms
{
    /// <summary>
    /// The base class for operators that read the device in software: either at a fixed frequency (no input) or
    /// once per element of an input sequence.
    /// </summary>
    public abstract class SampledSource<TResult> : Source<TResult>
    {
        /// <summary>Gets or sets the serial number of the device. Empty selects the first device.</summary>
        [Category("Device")]
        [TypeConverter(typeof(SerialNumberConverter))]
        [Description("The serial number of the device. Empty selects the first device.")]
        public string? SerialNumber { get; set; }

        /// <summary>Gets or sets the sampling frequency in Hz, used when the operator has no input.</summary>
        [Description("The sampling frequency in Hz, used when the operator has no input. With an input, the device is read once per input element.")]
        public double Frequency { get; set; } = 100;

        /// <summary>Reads the device at <see cref="Frequency"/>.</summary>
        public override IObservable<TResult> Generate()
        {
            return Observable.Defer(() =>
            {
                if (Frequency <= 0) throw new InvalidOperationException("Frequency must be positive.");
                return Generate(Observable.Interval(TimeSpan.FromSeconds(1 / Frequency)));
            });
        }

        /// <summary>Reads the device once for each element of <paramref name="source"/>.</summary>
        public IObservable<TResult> Generate<TSource>(IObservable<TSource> source)
        {
            return Observable.Using(
                () => DeviceManager.Reserve(SerialNumber),
                reservation =>
                {
                    var read = CreateReader(reservation.Device);
                    return source.Select(_ => read());
                });
        }

        /// <summary>Configures the device and returns the function that reads one value.</summary>
        protected abstract Func<TResult> CreateReader(DwfDevice device);
    }

    /// <summary>
    /// Reads the latest voltage of one AnalogIn channel, at a fixed frequency or on each input element.
    /// </summary>
    /// <remarks>
    /// For continuous, precisely timed data use <see cref="AnalogInput"/> instead. Do not use both on the same device.
    /// </remarks>
    [Description("Reads the latest voltage of one AnalogIn channel, at a fixed frequency or on each input element.")]
    public class AnalogInputSample : SampledSource<double>
    {
        /// <summary>Gets or sets the channel index; 0 is the first scope input.</summary>
        [Description("The channel index; 0 is the first scope input.")]
        public int Channel { get; set; }

        /// <summary>Gets or sets the input range (peak to peak) in volts.</summary>
        [Description("The input range (peak to peak) in volts.")]
        public double Range { get; set; } = 5;

        /// <inheritdoc/>
        protected override Func<double> CreateReader(DwfDevice device)
        {
            var analogIn = device.AnalogIn ?? throw new InvalidOperationException($"{device} has no AnalogIn instrument.");
            var channel = Channel;
            if (channel < 0 || channel >= analogIn.Channels.Count)
                throw new InvalidOperationException($"Channel {channel} does not exist; the device has {analogIn.Channels.Count} channel(s).");
            lock (analogIn.SyncRoot)
            {
                analogIn.Channels[channel].Enabled = true;
                analogIn.Channels[channel].Range = Range;
                analogIn.Configure(reconfigure: true, start: false);
            }
            return () =>
            {
                lock (analogIn.SyncRoot)
                {
                    analogIn.GetStatus(readData: false);
                    return analogIn.ReadSample(channel);
                }
            };
        }
    }

    /// <summary>
    /// Reads the state of the digital IO pins, at a fixed frequency or on each input element.
    /// </summary>
    [Description("Reads the state of the digital IO pins, at a fixed frequency or on each input element.")]
    public class DigitalInput : SampledSource<DigitalState>
    {
        /// <inheritdoc/>
        protected override Func<DigitalState> CreateReader(DwfDevice device)
        {
            var dio = device.DigitalIO ?? throw new InvalidOperationException($"{device} has no DigitalIO instrument.");
            return () => new DigitalState(dio.ReadInputs(), dio.PinCount);
        }
    }

    /// <summary>The state of the digital IO pins.</summary>
    public class DigitalState
    {
        /// <summary>Initializes a new instance of the <see cref="DigitalState"/> class.</summary>
        public DigitalState(ulong value, int pinCount)
        {
            Value = value;
            Pins = new bool[pinCount];
            for (int i = 0; i < pinCount; i++) Pins[i] = (value & (1UL << i)) != 0;
        }

        /// <summary>Gets the pin states as a mask, where bit N is pin DIO N.</summary>
        public ulong Value { get; }

        /// <summary>Gets the state of each pin.</summary>
        public bool[] Pins { get; }

        /// <inheritdoc/>
        public override string ToString() => $"0x{Value:X}";
    }
}
