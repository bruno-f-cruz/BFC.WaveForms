using System;
using System.ComponentModel;
using System.Reactive.Linq;
using Bonsai;
using OpenCV.Net;
using WaveForms.Net;

namespace BFC.WaveForms
{
    /// <summary>
    /// Drives the digital IO pins of a device. Each input element sets the state of all pins that can be outputs,
    /// either from an integer (bit N is DIO N) or from a matrix with one element per pin.
    /// </summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Sink)]
    [Description("Drives the digital IO pins from an integer (bit N is DIO N) or from a Mat with one element per pin (non-zero is high).")]
    public class DigitalOutput
    {
        /// <summary>Gets or sets the serial number of the device. Empty selects the first device.</summary>
        [TypeConverter(typeof(SerialNumberConverter))]
        [Description("The serial number of the device. Empty selects the first device.")]
        public string? SerialNumber { get; set; }

        /// <summary>Writes each integer to the pins: bit N sets DIO N.</summary>
        public IObservable<int> Process(IObservable<int> source) => Write(source, (value, _) => ToMask(value));

        /// <summary>
        /// Writes each matrix to the pins: element N (in row-major order) sets DIO N, and non-zero is high. The matrix
        /// must have one element per pin of the device.
        /// </summary>
        public IObservable<Mat> Process(IObservable<Mat> source) => Write(source, ToMask);

        IObservable<TSource> Write<TSource>(IObservable<TSource> source, Func<TSource, int, ulong> selector)
        {
            return Observable.Using(
                () => DeviceManager.Reserve(SerialNumber),
                reservation =>
                {
                    var dio = reservation.Device.DigitalIO
                        ?? throw new InvalidOperationException($"{reservation.Device} has no DigitalIO instrument.");
                    var mask = dio.OutputEnableMask;
                    dio.SetOutputEnable(mask, true);
                    return source.Do(value => dio.SetOutput(mask, selector(value, dio.PinCount)));
                });
        }

        /// <summary>Demultiplexes an integer into pin states: bit N is pin DIO N.</summary>
        internal static ulong ToMask(int value) => unchecked((ulong)(uint)value);

        /// <summary>Converts a matrix with one element per pin into pin states: element N is pin DIO N.</summary>
        internal static ulong ToMask(Mat value, int pinCount)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (value.Channels != 1) throw new ArgumentException("The matrix must have a single channel.", nameof(value));
            var count = value.Rows * value.Cols;
            if (count != pinCount)
                throw new ArgumentException($"The matrix has {count} element(s) but the device has {pinCount} digital IO pin(s).", nameof(value));

            ulong mask = 0;
            for (int i = 0; i < count; i++)
            {
                if (value.GetReal(i / value.Cols, i % value.Cols) != 0) mask |= 1UL << i;
            }
            return mask;
        }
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
}
