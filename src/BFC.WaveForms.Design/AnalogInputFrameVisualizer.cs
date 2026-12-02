using System;
using Bonsai;
using Hexa.NET.ImGui;
using Hexa.NET.ImPlot;
using OpenCV.Net;

[assembly: TypeVisualizer(typeof(BFC.WaveForms.Design.AnalogInputFrameVisualizer), Target = typeof(BFC.WaveForms.AnalogInputFrame))]

namespace BFC.WaveForms.Design
{
    /// <summary>
    /// Plots analog frames like an oscilloscope: the latest frame, or a rolling history of continuous frames.
    /// </summary>
    public class AnalogInputFrameVisualizer : ImGuiVisualizer
    {
        readonly object sync = new();
        double[][] history = Array.Empty<double[]>();
        double[] time = Array.Empty<double>();
        int count;
        string status = "Waiting for data";
        bool rolling = true;
        int historyLength = 10000;

        /// <inheritdoc/>
        protected override string Title => "Analog Input";

        /// <inheritdoc/>
        public override void Show(object value)
        {
            var frame = (AnalogInputFrame)value;
            var data = frame.Data;
            var rows = data.Rows;
            var cols = Math.Min(frame.SampleCount, data.Cols);
            using var samples = new Mat(rows, cols, Depth.F64, 1);
            using (var source = data.GetSubRect(new Rect(0, 0, cols, rows))) CV.Convert(source, samples);
            var values = new double[rows * cols];
            System.Runtime.InteropServices.Marshal.Copy(samples.Data, values, 0, values.Length);

            lock (sync)
            {
                var length = rolling ? Math.Max(historyLength, cols) : cols;
                if (history.Length != rows || time.Length != length || !rolling)
                {
                    history = new double[rows][];
                    for (int r = 0; r < rows; r++) history[r] = new double[length];
                    time = new double[length];
                    count = 0;
                }

                // Shift the history left and append the new samples.
                var keep = Math.Min(count, length - cols);
                for (int r = 0; r < rows; r++)
                {
                    Array.Copy(history[r], count - keep, history[r], 0, keep);
                    Array.Copy(values, r * cols, history[r], keep, cols);
                }
                Array.Copy(time, count - keep, time, 0, keep);
                for (int i = 0; i < cols; i++) time[keep + i] = (frame.SampleIndex + i) / frame.Frequency;
                count = keep + cols;
                status = $"{rows} channel(s) at {frame.Frequency:G4} Hz, sample {frame.SampleIndex}" +
                    (frame.Lost > 0 || frame.Corrupted > 0 ? $", LOST {frame.Lost} / CORRUPTED {frame.Corrupted}" : string.Empty);
            }
        }

        /// <inheritdoc/>
        protected override unsafe void Draw()
        {
            lock (sync)
            {
                ImGui.TextUnformatted(status);
                ImGui.SameLine();
                ImGui.Checkbox("Rolling", ref rolling);
                if (rolling)
                {
                    ImGui.SameLine();
                    ImGui.SetNextItemWidth(120);
                    if (ImGui.InputInt("History (samples)", ref historyLength, 1000, 10000)) historyLength = Math.Max(100, historyLength);
                }

                if (ImPlot.BeginPlot("##analog", new System.Numerics.Vector2(-1, -1)))
                {
                    ImPlot.SetupAxes("Time (s)", "Value");
                    if (count > 0)
                    {
                        ImPlot.SetupAxisLimits(ImAxis.X1, time[0], time[count - 1], ImPlotCond.Always);
                        fixed (double* x = time)
                        {
                            for (int r = 0; r < history.Length; r++)
                            {
                                fixed (double* y = history[r]) ImPlot.PlotLine($"Row {r}", x, y, count);
                            }
                        }
                    }
                    ImPlot.EndPlot();
                }
            }
        }
    }
}
