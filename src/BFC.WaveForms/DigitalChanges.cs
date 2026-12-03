using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reactive.Linq;
using Bonsai;
using OpenCV.Net;

namespace BFC.WaveForms
{
    /// <summary>The state of every pin at the sample where at least one pin changed.</summary>
    public readonly struct DigitalChange
    {
        /// <summary>Initializes a new instance of the <see cref="DigitalChange"/> struct.</summary>
        public DigitalChange(double timestamp, bool[] pins)
        {
            Timestamp = timestamp;
            Pins = pins;
        }

        /// <summary>Gets the device time of the sample in seconds: <see cref="DigitalInputFrame.Timestamp"/> + index / frequency.</summary>
        public double Timestamp { get; }

        /// <summary>Gets the state of each pin after the change; element N is pin DIO N.</summary>
        public bool[] Pins { get; }

        /// <inheritdoc/>
        public override string ToString() => $"{Timestamp:F6} s: {string.Concat(Array.ConvertAll(Pins, pin => pin ? "1" : "0"))}";
    }

    /// <summary>
    /// Reduces digital frames to the samples where at least one pin changed. Each output element is the list of
    /// changes in one frame, with the state of every pin and the time of the sample.
    /// </summary>
    /// <remarks>
    /// The last sample is remembered across frames, so a change on the first sample of a frame is detected. The first
    /// sample of an acquisition is emitted as the initial state. Frames without changes produce no output.
    /// </remarks>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Transform)]
    [Description("Emits, for each frame, the samples where at least one pin changed, with the state of every pin and the sample time.")]
    public class DigitalChanges
    {
        /// <summary>Emits the changes of each frame, skipping frames without changes.</summary>
        public IObservable<IList<DigitalChange>> Process(IObservable<DigitalInputFrame> source)
        {
            return Observable.Defer(() =>
            {
                var detector = new ChangeDetector();
                return source
                    .Select(frame => detector.Process(frame.GetSamples(), frame.SampleIndex, frame.Lost, frame.Frequency, frame.Timestamp, frame.Metadata.PinCount))
                    .Where(changes => changes.Count > 0);
            });
        }

        /// <summary>Finds changes between consecutive samples, remembering the last sample across frames.</summary>
        internal sealed class ChangeDetector
        {
            bool hasPrevious;
            int previous;
            long nextIndex;

            public IList<DigitalChange> Process(int[] samples, long sampleIndex, long lost, double frequency, double timestamp, int pinCount)
            {
                // A frame that neither continues the previous one nor reports lost samples is a new capture
                // (triggered mode), so its first sample is not compared with the previous capture.
                if (hasPrevious && lost == 0 && sampleIndex != nextIndex) hasPrevious = false;
                nextIndex = sampleIndex + samples.Length;

                var changes = new List<DigitalChange>();
                for (int i = 0; i < samples.Length; i++)
                {
                    var sample = samples[i];
                    if (!hasPrevious || sample != previous)
                    {
                        changes.Add(new DigitalChange(timestamp + (frequency > 0 ? i / frequency : 0), Decode(sample, pinCount)));
                        previous = sample;
                        hasPrevious = true;
                    }
                }
                return changes;
            }

            static bool[] Decode(int sample, int pinCount)
            {
                var pins = new bool[pinCount];
                for (int pin = 0; pin < pins.Length; pin++) pins[pin] = (sample & (1 << pin)) != 0;
                return pins;
            }
        }
    }

    public partial class DigitalInputFrame
    {
        /// <summary>Copies the valid samples into a new array: one integer per sample, where bit N is pin DIO N.</summary>
        public int[] GetSamples()
        {
            var count = Math.Min(SampleCount, Data.Cols);
            var samples = new int[count];
            if (count == 0 || Data.Rows == 0) return samples;
            using var source = Data.GetSubRect(new Rect(0, 0, count, 1));
            using var copy = new Mat(1, count, Depth.S32, 1);
            CV.Copy(source, copy);
            System.Runtime.InteropServices.Marshal.Copy(copy.Data, samples, 0, count);
            return samples;
        }
    }
}
