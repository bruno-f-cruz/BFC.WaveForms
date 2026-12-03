using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Xml.Serialization;
using Bonsai;

namespace BFC.WaveForms
{
    /// <summary>
    /// Shows analog frames on an oscilloscope-style display: a graticule, one trace per channel (overlaid or in
    /// stacked lanes), a time base, and a display trigger that stabilises the streaming waveform.
    /// </summary>
    /// <remarks>
    /// The trigger acts on the data being displayed; it does not change the device trigger of
    /// <see cref="AnalogInput"/>. All properties can be changed from the property grid or from the visualizer.
    /// The optional second input is a software trigger: when <see cref="TriggerType"/> is
    /// <see cref="OscilloscopeTriggerType.Software"/>, each element captures the display at that moment.
    /// </remarks>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Sink)]
    [Description("Shows analog frames on an oscilloscope-style display with a graticule, per-channel traces and a display trigger. The optional second input is a software trigger.")]
    public class OscilloscopeVisualizer
    {
        /// <summary>Gets or sets the time per horizontal division in seconds.</summary>
        [Category("Horizontal")]
        [Description("The time per horizontal division in seconds. The display has 12 divisions.")]
        public double TimePerDivision { get; set; } = 1e-3;

        /// <summary>Gets or sets how the display responds when no trigger occurs.</summary>
        [Category("Trigger")]
        [Description("Off: free-run. Auto: trigger when possible, otherwise free-run. Normal: hold the last capture and wait for a trigger.")]
        public OscilloscopeTriggerMode TriggerMode { get; set; } = OscilloscopeTriggerMode.Auto;

        /// <summary>Gets or sets what triggers the display.</summary>
        [Category("Trigger")]
        [Description("Edge: trigger on a level crossing of the trigger channel. Software: trigger on each element of the second input.")]
        public OscilloscopeTriggerType TriggerType { get; set; } = OscilloscopeTriggerType.Edge;

        /// <summary>Gets or sets the index of the displayed channel (row of the frame) watched by the edge trigger.</summary>
        [Category("Trigger")]
        [Description("The index of the channel (row of the frame) watched by the edge trigger.")]
        public int TriggerChannel { get; set; }

        /// <summary>Gets or sets the slope of the edge trigger.</summary>
        [Category("Trigger")]
        [Description("The slope of the edge trigger.")]
        public OscilloscopeTriggerSlope TriggerSlope { get; set; } = OscilloscopeTriggerSlope.Rising;

        /// <summary>Gets or sets the level of the edge trigger in volts.</summary>
        [Category("Trigger")]
        [Description("The level of the edge trigger in volts.")]
        public double TriggerLevel { get; set; }

        /// <summary>Gets or sets where the trigger sits on the screen, from 0 (left) to 1 (right).</summary>
        [Category("Trigger")]
        [Description("Where the trigger sits on the screen, from 0 (left edge) to 1 (right edge).")]
        public double TriggerPosition
        {
            get => triggerPosition;
            set => triggerPosition = Math.Max(0.02, Math.Min(0.98, value));
        }

        double triggerPosition = 0.5;

        /// <summary>Gets or sets a value indicating whether each channel is drawn in its own lane.</summary>
        [Category("Display")]
        [Description("Draw each channel in its own lane instead of overlaying all channels on one graticule.")]
        public bool Stacked { get; set; }

        /// <summary>Gets or sets a value indicating whether the measurement cursors are shown.</summary>
        [Category("Display")]
        [Description("Show two time cursors with their time and voltage differences.")]
        public bool Cursors { get; set; }

        /// <summary>Gets the display settings of each channel, in frame row order. Missing entries use defaults.</summary>
        [Category("Display")]
        [Description("The display settings of each channel, in frame row order. Missing entries use defaults.")]
        [XmlArrayItem("Channel")]
        public Collection<OscilloscopeChannel> Channels { get; } = new();

        /// <summary>The buffer of the running subscription, read by the visualizer.</summary>
        [Browsable(false)]
        [XmlIgnore]
        internal ScopeBuffer? Buffer { get; private set; }

        /// <summary>Shows each analog frame and passes it through.</summary>
        public IObservable<AnalogInputFrame> Process(IObservable<AnalogInputFrame> source)
        {
            return Process(source, Observable.Never<Unit>());
        }

        /// <summary>Shows each analog frame and passes it through. Each element of <paramref name="trigger"/> is a software trigger.</summary>
        public IObservable<AnalogInputFrame> Process<TTrigger>(IObservable<AnalogInputFrame> source, IObservable<TTrigger> trigger)
        {
            return Show(source, trigger, (buffer, frame) => buffer.Append(frame));
        }

        /// <summary>
        /// Shows each digital frame as one lane per pin, like a logic analyzer, and passes it through. Edge triggers
        /// watch <see cref="TriggerChannel"/> as a pin number; the level and the voltage scales do not apply.
        /// </summary>
        public IObservable<DigitalInputFrame> Process(IObservable<DigitalInputFrame> source)
        {
            return Process(source, Observable.Never<Unit>());
        }

        /// <summary>Shows each digital frame and passes it through. Each element of <paramref name="trigger"/> is a software trigger.</summary>
        public IObservable<DigitalInputFrame> Process<TTrigger>(IObservable<DigitalInputFrame> source, IObservable<TTrigger> trigger)
        {
            return Show(source, trigger, (buffer, frame) => buffer.Append(frame));
        }

        IObservable<TFrame> Show<TFrame, TTrigger>(IObservable<TFrame> source, IObservable<TTrigger> trigger, Action<ScopeBuffer, TFrame> append)
        {
            return Observable.Create<TFrame>(observer =>
            {
                var buffer = new ScopeBuffer(this);
                Buffer = buffer;
                var triggers = trigger.Subscribe(_ => buffer.RequestSoftwareTrigger(), observer.OnError);
                var frames = source.Do(frame => append(buffer, frame)).SubscribeSafe(observer);
                return new CompositeDisposable(frames, triggers, Disposable.Create(() =>
                {
                    if (ReferenceEquals(Buffer, buffer)) Buffer = null;
                }));
            });
        }
    }

    /// <summary>The display settings of one channel of an <see cref="OscilloscopeVisualizer"/>.</summary>
    public class OscilloscopeChannel
    {
        /// <summary>Gets or sets a value indicating whether the channel is drawn.</summary>
        [Description("Whether the channel is drawn.")]
        public bool Enabled { get; set; } = true;

        /// <summary>Gets or sets the vertical scale in volts per division.</summary>
        [Description("The vertical scale in volts per division. The display has 8 divisions.")]
        public double VoltsPerDivision { get; set; } = 1;

        /// <summary>Gets or sets the vertical offset in volts added to the trace for display.</summary>
        [Description("The vertical offset in volts added to the trace for display.")]
        public double Offset { get; set; }

        /// <inheritdoc/>
        public override string ToString() => $"{VoltsPerDivision} V/div";
    }

    /// <summary>Specifies how an <see cref="OscilloscopeVisualizer"/> responds when no trigger occurs.</summary>
    public enum OscilloscopeTriggerMode
    {
        /// <summary>Free-run on the latest samples.</summary>
        Off,
        /// <summary>Trigger when possible, otherwise free-run.</summary>
        Auto,
        /// <summary>Hold the last capture and wait for a trigger.</summary>
        Normal,
    }

    /// <summary>Specifies what triggers an <see cref="OscilloscopeVisualizer"/>.</summary>
    public enum OscilloscopeTriggerType
    {
        /// <summary>A level crossing of the trigger channel.</summary>
        Edge,
        /// <summary>An element of the second input.</summary>
        Software,
    }

    /// <summary>Specifies the slope of the edge trigger of an <see cref="OscilloscopeVisualizer"/>.</summary>
    public enum OscilloscopeTriggerSlope
    {
        /// <summary>The signal crosses the level going up.</summary>
        Rising,
        /// <summary>The signal crosses the level going down.</summary>
        Falling,
        /// <summary>The signal crosses the level in either direction.</summary>
        Either,
    }
}
