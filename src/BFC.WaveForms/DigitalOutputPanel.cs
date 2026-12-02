using System;
using System.ComponentModel;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Bonsai;

namespace BFC.WaveForms
{
    /// <summary>
    /// Emits a pin mask set interactively from its visualizer, which shows one toggle per pin. Connect it to
    /// <see cref="DigitalPortOutput"/> to drive pins from the UI.
    /// </summary>
    [Description("Emits a pin mask set interactively from its visualizer (one toggle per pin). Connect it to DigitalPortOutput.")]
    public class DigitalOutputPanel : Source<ulong>
    {
        readonly BehaviorSubject<ulong> state = new(0);

        /// <summary>Gets or sets the number of pins shown in the panel.</summary>
        [Description("The number of pins shown in the panel.")]
        public int PinCount { get; set; } = 16;

        /// <summary>Gets or sets the initial mask, emitted when the workflow starts.</summary>
        [Description("The initial mask, emitted when the workflow starts.")]
        public ulong InitialValue { get; set; }

        internal ulong Value => state.Value;

        /// <summary>Sets the mask and emits it.</summary>
        public void SetValue(ulong value) => state.OnNext(value);

        /// <inheritdoc/>
        public override IObservable<ulong> Generate()
        {
            return Observable.Defer(() =>
            {
                state.OnNext(InitialValue);
                return state.AsObservable();
            });
        }
    }
}
