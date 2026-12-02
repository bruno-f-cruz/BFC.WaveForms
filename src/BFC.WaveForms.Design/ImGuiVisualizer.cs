using System;
using System.Drawing;
using System.Windows.Forms;
using Bonsai.Design;
using Bonsai.ImGui.Design;
using Bonsai.ImPlot;
using Hexa.NET.ImGui;

namespace BFC.WaveForms.Design
{
    /// <summary>
    /// The base class for visualizers drawn with Dear ImGui (and ImPlot) in the Bonsai visualizer window.
    /// </summary>
    public abstract class ImGuiVisualizer : DialogTypeVisualizer
    {
        ImGuiControl? control;
        Timer? timer;
        static readonly float displayScale = GetDisplayScale();

        /// <summary>Gets the service provider passed to <see cref="Load"/>.</summary>
        protected IServiceProvider? Provider { get; private set; }

        /// <summary>Gets the window title.</summary>
        protected abstract string Title { get; }

        /// <summary>Draws the visualizer contents.</summary>
        protected abstract void Draw();

        /// <inheritdoc/>
        public override void Load(IServiceProvider provider)
        {
            Provider = provider;
            var service = provider.GetService(typeof(IDialogTypeVisualizerService)) as IDialogTypeVisualizerService
                ?? throw new InvalidOperationException("The Bonsai visualizer service is required.");
            control = new ImGuiControl { Dock = DockStyle.Fill, Size = new Size(480, 320) };
            control.Extensions.Add(ImPlotExtension.Factory);
            control.Render += (_, _) => DrawWindow();
            service.AddControl(control);
            timer = new Timer { Interval = 20 };
            timer.Tick += (_, _) => control?.Invalidate();
            timer.Start();
        }

        void DrawWindow()
        {
            ImGui.SetNextWindowPos(System.Numerics.Vector2.Zero);
            ImGui.SetNextWindowSize(ImGui.GetIO().DisplaySize);
            ImGui.Begin(Title, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
            var style = ImGui.GetStyle();
            style.FontScaleDpi = displayScale;
            try { Draw(); }
            finally { ImGui.End(); }
        }

        static float GetDisplayScale()
        {
            try
            {
                using var graphics = Graphics.FromHwnd(IntPtr.Zero);
                return Math.Max(1f, graphics.DpiX / 96f);
            }
            catch { return 1f; }
        }

        /// <inheritdoc/>
        public override void Unload()
        {
            timer?.Stop();
            timer?.Dispose();
            timer = null;
            control?.Dispose();
            control = null;
        }
    }
}
