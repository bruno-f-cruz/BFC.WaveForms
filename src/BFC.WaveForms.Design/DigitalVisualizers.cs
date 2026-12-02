using System;
using System.Numerics;
using Bonsai;
using Bonsai.Design;
using Bonsai.Expressions;
using Hexa.NET.ImGui;

[assembly: TypeVisualizer(typeof(BFC.WaveForms.Design.DigitalStateVisualizer), Target = typeof(BFC.WaveForms.DigitalState))]
[assembly: TypeVisualizer(typeof(BFC.WaveForms.Design.DigitalOutputPanelVisualizer), Target = typeof(BFC.WaveForms.DigitalOutputPanel))]

namespace BFC.WaveForms.Design
{
    /// <summary>Shows the state of digital IO pins as LEDs.</summary>
    public class DigitalStateVisualizer : ImGuiVisualizer
    {
        volatile DigitalState? state;

        /// <inheritdoc/>
        protected override string Title => "Digital Input";

        /// <inheritdoc/>
        public override void Show(object value) => state = (DigitalState)value;

        /// <inheritdoc/>
        protected override void Draw()
        {
            var current = state;
            if (current == null)
            {
                ImGui.TextUnformatted("Waiting for data");
                return;
            }
            ImGui.TextUnformatted($"Value 0x{current.Value:X}");
            DrawLeds(current.Pins);
        }

        internal static void DrawLeds(bool[] pins)
        {
            var drawList = ImGui.GetWindowDrawList();
            var on = ImGui.GetColorU32(new Vector4(0.2f, 0.85f, 0.3f, 1));
            var off = ImGui.GetColorU32(new Vector4(0.3f, 0.3f, 0.3f, 1));
            for (int i = 0; i < pins.Length; i++)
            {
                if (i % 8 != 0) ImGui.SameLine();
                ImGui.BeginGroup();
                var position = ImGui.GetCursorScreenPos();
                drawList.AddCircleFilled(position + new Vector2(14, 14), 10, pins[i] ? on : off);
                ImGui.Dummy(new Vector2(28, 28));
                ImGui.TextUnformatted($"DIO {i}");
                ImGui.EndGroup();
            }
        }
    }

    /// <summary>Shows one toggle per pin and emits the resulting mask from the <see cref="DigitalOutputPanel"/>.</summary>
    public class DigitalOutputPanelVisualizer : ImGuiVisualizer
    {
        DigitalOutputPanel? panel;

        /// <inheritdoc/>
        protected override string Title => "Digital Output";

        /// <inheritdoc/>
        public override void Load(IServiceProvider provider)
        {
            var context = (ITypeVisualizerContext?)provider.GetService(typeof(ITypeVisualizerContext));
            panel = context == null ? null : ExpressionBuilder.GetWorkflowElement(context.Source.Builder) as DigitalOutputPanel;
            base.Load(provider);
        }

        /// <inheritdoc/>
        public override void Show(object value)
        {
        }

        /// <inheritdoc/>
        protected override void Draw()
        {
            if (panel == null)
            {
                ImGui.TextUnformatted("This visualizer only works on a DigitalOutputPanel node.");
                return;
            }

            var value = panel.Value;
            var changed = value;
            var pinCount = Math.Max(1, Math.Min(64, panel.PinCount));
            for (int i = 0; i < pinCount; i++)
            {
                if (i % 8 != 0) ImGui.SameLine();
                var bit = 1UL << i;
                var on = (value & bit) != 0;
                if (ImGui.Checkbox($"DIO {i}", ref on)) changed = on ? changed | bit : changed & ~bit;
            }
            if (ImGui.Button("All off")) changed = 0;
            ImGui.SameLine();
            if (ImGui.Button("All on")) changed = pinCount >= 64 ? ulong.MaxValue : (1UL << pinCount) - 1;
            ImGui.SameLine();
            ImGui.TextUnformatted($"0x{changed:X}");
            if (changed != value) panel.SetValue(changed);
        }

        /// <inheritdoc/>
        public override void Unload()
        {
            base.Unload();
            panel = null;
        }
    }
}
