using System;
using System.ComponentModel;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Bonsai;
using OpenCV.Net;
using WaveForms.Net;

namespace BFC.WaveForms
{
    /// <summary>
    /// Plays data on an AnalogOut channel: each input element is one period of a waveform, repeated at
    /// <see cref="Frequency"/>. The counterpart of <see cref="AnalogInput"/>.
    /// </summary>
    /// <remarks>
    /// Samples are normalized to the range -1 to 1 and scaled by <see cref="Amplitude"/>. Each element replaces the
    /// waveform and restarts the channel. The channel stops when the workflow ends. Elements are passed through.
    /// </remarks>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Sink)]
    [Description("Plays each input element, one period of samples in the range -1 to 1, repeated at Frequency on an AnalogOut channel.")]
    public class AnalogOutput
    {
        /// <summary>Gets or sets the serial number of the device. Empty selects the first device.</summary>
        [Category("Device")]
        [TypeConverter(typeof(SerialNumberConverter))]
        [Description("The serial number of the device. Empty selects the first device.")]
        public string? SerialNumber { get; set; }

        /// <summary>Gets or sets the output channel; 0 is W1.</summary>
        [Category("Device")]
        [Description("The output channel; 0 is W1.")]
        public int Channel { get; set; }

        /// <summary>Gets or sets how often the waveform repeats, in Hz.</summary>
        [Category("Waveform")]
        [Description("How often the waveform (one period of the samples) repeats, in Hz.")]
        public double Frequency { get; set; } = 1000;

        /// <summary>Gets or sets the amplitude in volts that a sample of 1 produces.</summary>
        [Category("Waveform")]
        [Description("The amplitude in volts that a sample of 1 produces.")]
        public double Amplitude { get; set; } = 1;

        /// <summary>Gets or sets the offset in volts.</summary>
        [Category("Waveform")]
        [Description("The offset in volts.")]
        public double Offset { get; set; }

        /// <summary>Gets or sets how long each waveform plays in seconds; 0 plays until replaced or the workflow stops.</summary>
        [Category("Timing")]
        [Description("How long each waveform plays in seconds; 0 plays until the next element or the workflow stops.")]
        public double RunTime { get; set; }

        /// <summary>Gets or sets the trigger source that starts the output.</summary>
        [Category("Timing")]
        [Description("The trigger source that starts the output. None starts it immediately; PC starts it from TriggerDevice.")]
        public TriggerSource TriggerSource { get; set; } = TriggerSource.None;

        /// <summary>Plays each array of samples.</summary>
        public IObservable<double[]> Process(IObservable<double[]> source) => Play(source, samples => samples);

        /// <summary>Plays each matrix of samples; the matrix is read in row-major order.</summary>
        public IObservable<Mat> Process(IObservable<Mat> source) => Play(source, ToSamples);

        internal static double[] ToSamples(Mat mat)
        {
            if (mat.Channels != 1) throw new ArgumentException("The matrix must have a single channel.", nameof(mat));
            var count = mat.Rows * mat.Cols;
            if (count == 0) return Array.Empty<double>();
            using var converted = new Mat(mat.Rows, mat.Cols, Depth.F64, 1);
            CV.Convert(mat, converted);
            var samples = new double[count];
            for (int i = 0; i < count; i++) samples[i] = converted.GetReal(i / mat.Cols, i % mat.Cols);
            return samples;
        }

        IObservable<TSource> Play<TSource>(IObservable<TSource> source, Func<TSource, double[]> selector)
        {
            return Observable.Create<TSource>(observer =>
            {
                var reservation = DeviceManager.Reserve(SerialNumber);
                try
                {
                    var analogOut = reservation.Device.AnalogOut
                        ?? throw new InvalidOperationException($"{reservation.Device} has no AnalogOut instrument.");
                    if (Channel < 0 || Channel >= analogOut.Channels.Count)
                        throw new InvalidOperationException($"Channel {Channel} does not exist; the device has {analogOut.Channels.Count} output channel(s).");
                    var target = analogOut.Channels[Channel];
                    target.Reset();

                    var subscription = source.Do(value =>
                    {
                        var samples = selector(value);
                        lock (analogOut.SyncRoot)
                        {
                            var carrier = target.Carrier;
                            carrier.Enabled = true;
                            carrier.Function = AnalogOutFunction.Custom;
                            carrier.Frequency = Frequency;
                            carrier.Amplitude = Amplitude;
                            carrier.Offset = Offset;
                            carrier.SetData(samples);
                            target.RunTime = RunTime;
                            target.TriggerSource = TriggerSource;
                            target.Start();
                        }
                    }).SubscribeSafe(observer);

                    return new CompositeDisposable(subscription, Disposable.Create(() =>
                    {
                        lock (analogOut.SyncRoot)
                        {
                            target.Stop();
                            target.Reset();
                        }
                        reservation.Dispose();
                    }));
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
