using System;
using System.ComponentModel;
using System.Reactive.Linq;
using Bonsai;
using WaveForms.Net;

namespace BFC.WaveForms
{
    /// <summary>The base class for operators that write to digital IO pins.</summary>
    public abstract class DigitalOutputBase
    {
        /// <summary>Gets or sets the serial number of the device. Empty selects the first device.</summary>
        [Category("Device")]
        [TypeConverter(typeof(SerialNumberConverter))]
        [Description("The serial number of the device. Empty selects the first device.")]
        public string? SerialNumber { get; set; }

        /// <summary>Gets the mask of the pins this operator drives.</summary>
        protected abstract ulong GetMask();

        /// <summary>Enables the pins as outputs and writes each value of <paramref name="source"/>.</summary>
        protected IObservable<TSource> Write<TSource>(IObservable<TSource> source, Func<TSource, ulong> selector)
        {
            return Observable.Using(
                () => DeviceManager.Reserve(SerialNumber),
                reservation =>
                {
                    var dio = reservation.Device.DigitalIO
                        ?? throw new InvalidOperationException($"{reservation.Device} has no DigitalIO instrument.");
                    var mask = GetMask();
                    if ((mask & ~dio.OutputEnableMask) != 0)
                        throw new InvalidOperationException($"Some selected pins (0x{mask:X}) cannot be outputs on this device (0x{dio.OutputEnableMask:X}).");
                    dio.SetOutputEnable(mask, true);
                    return source.Do(value => dio.SetOutput(mask, selector(value)));
                });
        }
    }

    /// <summary>
    /// Sets one digital IO pin high or low for each Boolean input.
    /// </summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Sink)]
    [Description("Sets one digital IO pin high or low for each Boolean input.")]
    public class DigitalOutput : DigitalOutputBase
    {
        /// <summary>Gets or sets the pin index (DIO N).</summary>
        [Description("The pin index (DIO N).")]
        public int Pin { get; set; }

        /// <inheritdoc/>
        protected override ulong GetMask()
        {
            if (Pin < 0 || Pin > 63) throw new InvalidOperationException("Pin must be between 0 and 63.");
            return 1UL << Pin;
        }

        /// <summary>Writes each value to the pin.</summary>
        public IObservable<bool> Process(IObservable<bool> source) => Write(source, value => value ? ulong.MaxValue : 0);
    }

    /// <summary>
    /// Writes each input value to the digital IO pins selected by a mask, where bit N is pin DIO N.
    /// </summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Sink)]
    [Description("Writes each input value to the digital IO pins selected by a mask, where bit N is pin DIO N.")]
    public class DigitalPortOutput : DigitalOutputBase
    {
        /// <summary>Gets or sets the mask of the pins to drive.</summary>
        [Description("The mask of the pins to drive, where bit N is pin DIO N. Other pins are left unchanged.")]
        public ulong Mask { get; set; } = 0xFFFF;

        /// <inheritdoc/>
        protected override ulong GetMask() => Mask;

        /// <summary>Writes each value to the pins.</summary>
        public IObservable<ulong> Process(IObservable<ulong> source) => Write(source, value => value);

        /// <summary>Writes each value to the pins.</summary>
        public IObservable<int> Process(IObservable<int> source) => Write(source, value => unchecked((ulong)(uint)value));
    }

    /// <summary>
    /// Generates a software trigger on the device for each input element, for instruments whose trigger source is PC.
    /// </summary>
    [Description("Generates a software trigger on the device for each input element, for instruments whose trigger source is PC.")]
    public class TriggerDevice : Sink
    {
        /// <summary>Gets or sets the serial number of the device. Empty selects the first device.</summary>
        [TypeConverter(typeof(SerialNumberConverter))]
        [Description("The serial number of the device. Empty selects the first device.")]
        public string? SerialNumber { get; set; }

        /// <inheritdoc/>
        public override IObservable<TSource> Process<TSource>(IObservable<TSource> source)
        {
            return Observable.Using(
                () => DeviceManager.Reserve(SerialNumber),
                reservation => source.Do(_ => reservation.Device.TriggerPC()));
        }
    }

    /// <summary>Lists the connected WaveForms devices.</summary>
    [Description("Lists the connected WaveForms devices.")]
    public class ListDevices : Source<DeviceInfo[]>
    {
        /// <inheritdoc/>
        public override IObservable<DeviceInfo[]> Generate()
        {
            return Observable.Defer(() => Observable.Return(System.Linq.Enumerable.ToArray(DeviceInfo.Enumerate())));
        }
    }
}
