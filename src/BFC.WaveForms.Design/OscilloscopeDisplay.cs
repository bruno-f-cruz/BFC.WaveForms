using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Bonsai;
using Bonsai.Design;
using Bonsai.Expressions;
using Hexa.NET.ImGui;

[assembly: TypeVisualizer(typeof(BFC.WaveForms.Design.OscilloscopeDisplay), Target = typeof(BFC.WaveForms.OscilloscopeVisualizer))]

namespace BFC.WaveForms.Design
{
    /// <summary>
    /// Draws an <see cref="OscilloscopeVisualizer"/>: a 12 x 8 division graticule, one trace per channel (overlaid or
    /// in stacked lanes), scope-style controls, cursors and measurements. Every setting lives in the operator, so the
    /// controls here and the property grid edit the same values.
    /// </summary>
    public class OscilloscopeDisplay : ImGuiVisualizer
    {
        const int HDiv = 12;
        const int VDiv = 8;

        static readonly double[] VoltsPerDiv = { 0.001, 0.002, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5, 10 };
        static readonly double[] SecondsPerDiv = BuildTimeBase();
        static readonly string[] TriggerModes = { "Off", "Auto", "Normal" };
        static readonly string[] TriggerTypes = { "Edge", "Software" };
        static readonly string[] Slopes = { "Rising", "Falling", "Either" };

        // Rigol-like channel colors (CH1 yellow, CH2 cyan, CH3 magenta, CH4 blue, then more).
        static readonly uint[] ChannelColors =
        {
            Rgb(255, 214, 10), Rgb(0, 214, 255), Rgb(255, 79, 216), Rgb(86, 145, 255),
            Rgb(120, 230, 120), Rgb(255, 140, 90), Rgb(190, 150, 255), Rgb(230, 230, 230),
        };

        static readonly uint ColBackground = Rgb(10, 13, 18);
        static readonly uint ColLaneFill = Rgb(14, 18, 25);
        static readonly uint ColGridMinor = Rgb(34, 42, 54);
        static readonly uint ColGridMajor = Rgb(58, 70, 88);
        static readonly uint ColBorder = Rgb(88, 102, 124);
        static readonly uint ColText = Rgb(214, 222, 235);
        static readonly uint ColDim = Rgb(124, 138, 160);
        static readonly uint ColTrigger = Rgb(255, 150, 20);
        static readonly uint ColCursor = Rgb(120, 255, 170);
        static readonly uint ColGood = Rgb(70, 210, 120);
        static readonly uint ColBad = Rgb(240, 80, 80);
        static readonly uint ColWarn = Rgb(255, 190, 40);
        static readonly uint ColOnChannel = Rgb(10, 13, 18);

        enum DragTarget { None, TriggerLevel, TriggerPosition, CursorA, CursorB }

        OscilloscopeVisualizer? scope;
        float cursorA = 0.3f;
        float cursorB = 0.7f;
        DragTarget drag;
        Vector2[] points = new Vector2[8192];
        (long Left, long Window) lastWindow = (long.MinValue, 0);

        /// <inheritdoc/>
        protected override string Title => "Oscilloscope";

        static double[] BuildTimeBase()
        {
            var list = new List<double>();
            for (int exponent = -6; exponent <= 0; exponent++)
            {
                foreach (var mantissa in new[] { 1.0, 2.0, 5.0 }) list.Add(mantissa * Math.Pow(10, exponent));
            }
            list.Add(10);
            return list.ToArray();
        }

        static uint Rgb(int r, int g, int b, int a = 255) => (uint)((a << 24) | (b << 16) | (g << 8) | r);

        static uint WithAlpha(uint color, int alpha) => (color & 0x00FFFFFFu) | ((uint)alpha << 24);

        static Vector4 Vec(int r, int g, int b, int a = 255) => new(r / 255f, g / 255f, b / 255f, a / 255f);

        /// <inheritdoc/>
        public override void Load(IServiceProvider provider)
        {
            var context = (ITypeVisualizerContext?)provider.GetService(typeof(ITypeVisualizerContext));
            scope = context == null ? null : ExpressionBuilder.GetWorkflowElement(context.Source.Builder) as OscilloscopeVisualizer;
            base.Load(provider);
        }

        /// <inheritdoc/>
        public override void Show(object value)
        {
            // Frames are recorded by the operator; the display only reads its buffer.
        }

        /// <inheritdoc/>
        public override void Unload()
        {
            base.Unload();
            scope = null;
        }

        /// <inheritdoc/>
        protected override void Draw()
        {
            var settings = scope;
            if (settings == null)
            {
                ImGui.TextUnformatted("This visualizer only works on an OscilloscopeVisualizer node.");
                return;
            }

            var buffer = settings.Buffer;
            if (buffer == null)
            {
                ImGui.TextUnformatted("Waiting for data");
                return;
            }

            lock (buffer.Sync)
            {
                var scale = ImGui.GetFontSize() / 13f;
                ImGui.PushStyleColor(ImGuiCol.ChildBg, Vec(18, 22, 30));
                ImGui.PushStyleColor(ImGuiCol.FrameBg, Vec(30, 38, 52));
                ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Vec(42, 54, 74));
                ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Vec(52, 68, 94));
                ImGui.PushStyleColor(ImGuiCol.Button, Vec(40, 52, 72));
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Vec(58, 76, 106));
                ImGui.PushStyleColor(ImGuiCol.ButtonActive, Vec(74, 98, 136));
                ImGui.PushStyleColor(ImGuiCol.Header, Vec(40, 52, 72));
                ImGui.PushStyleColor(ImGuiCol.HeaderHovered, Vec(58, 76, 106));
                ImGui.PushStyleColor(ImGuiCol.SliderGrab, Vec(255, 150, 20));
                ImGui.PushStyleColor(ImGuiCol.CheckMark, Vec(255, 150, 20));
                ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 4 * scale);
                ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 6 * scale);
                ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6 * scale, 6 * scale));
                try
                {
                    var origin = ImGui.GetCursorScreenPos();
                    var available = ImGui.GetContentRegionAvail();
                    var panelWidth = Math.Min(260 * scale, available.X * 0.42f);
                    var plotSize = new Vector2(Math.Max(120, available.X - panelWidth - 8 * scale), Math.Max(120, available.Y));

                    ImGui.InvisibleButton("##scope", plotSize);
                    var hovered = ImGui.IsItemHovered();
                    DrawScope(settings, buffer, origin, plotSize, scale, hovered);

                    ImGui.SameLine();
                    if (ImGui.BeginChild("##controls", new Vector2(panelWidth, plotSize.Y), ImGuiChildFlags.None, ImGuiWindowFlags.None))
                    {
                        DrawControls(settings, buffer, scale);
                    }
                    ImGui.EndChild();
                }
                finally
                {
                    ImGui.PopStyleVar(3);
                    ImGui.PopStyleColor(11);
                }
            }
        }

        static int NearestIndex(double[] values, double target)
        {
            var best = 0;
            for (int i = 1; i < values.Length; i++)
            {
                if (Math.Abs(Math.Log(values[i] / target)) < Math.Abs(Math.Log(values[best] / target))) best = i;
            }
            return best;
        }

        /// <summary>Returns the time per division, limited to what the record can hold.</summary>
        static double SecondsPerDivision(OscilloscopeVisualizer settings, ScopeBuffer buffer)
        {
            var limit = 0;
            for (int i = 0; i < SecondsPerDiv.Length; i++)
            {
                if (SecondsPerDiv[i] * HDiv * buffer.Frequency <= ScopeBuffer.Capacity) limit = i;
            }
            var index = Math.Min(NearestIndex(SecondsPerDiv, Math.Max(1e-9, settings.TimePerDivision)), limit);
            return SecondsPerDiv[index];
        }

        static OscilloscopeChannel Channel(OscilloscopeVisualizer settings, int index) => settings.Channels[index];

        static uint ChannelColor(int channel) => ChannelColors[channel % ChannelColors.Length];

        static float ChannelY(OscilloscopeVisualizer settings, int channel, double volts, float laneTop, float laneHeight)
        {
            var state = Channel(settings, channel);
            var pixelsPerVolt = (laneHeight / VDiv) / Math.Max(1e-9, state.VoltsPerDivision);
            return (float)(laneTop + laneHeight / 2 - (volts + state.Offset) * pixelsPerVolt);
        }

        unsafe void DrawScope(OscilloscopeVisualizer settings, ScopeBuffer buffer, Vector2 origin, Vector2 size, float scale, bool hovered)
        {
            var list = ImGui.GetWindowDrawList();
            list.AddRectFilled(origin, origin + size, ColBackground, 6 * scale);

            var channelCount = Math.Min(buffer.ChannelCount, settings.Channels.Count);
            var digital = buffer.IsDigital;
            var stacked = digital || settings.Stacked;
            var header = 30 * scale;
            var footer = channelCount > 0 && !digital ? 28 * scale : 0;
            var x0 = origin.X + 8 * scale;
            var y0 = origin.Y + header;
            var width = size.X - 16 * scale;
            var height = size.Y - header - footer - 6 * scale;

            var enabled = new List<int>();
            for (int r = 0; r < channelCount; r++) if (Channel(settings, r).Enabled) enabled.Add(r);

            var timePerDivision = SecondsPerDivision(settings, buffer);
            var window = (long)Math.Max(2, Math.Round(timePerDivision * HDiv * buffer.Frequency));
            var pre = (long)Math.Round(settings.TriggerPosition * window);
            var left = channelCount > 0 ? buffer.ResolveWindow(window, pre) : long.MinValue;
            var waiting = left == long.MinValue;
            lastWindow = (left, window);

            var triggerChannel = Math.Max(0, Math.Min(channelCount - 1, settings.TriggerChannel));
            var edgeTrigger = settings.TriggerType == OscilloscopeTriggerType.Edge && (settings.TriggerMode != OscilloscopeTriggerMode.Off || buffer.SingleArmed);

            // Lanes: one shared graticule (overlay) or one per enabled channel (stacked). Digital pins always get lanes.
            var laneCount = stacked ? Math.Max(1, enabled.Count) : 1;
            var gap = (digital ? 3 : 6) * scale;
            var laneHeight = (height - gap * (laneCount - 1)) / laneCount;
            float LaneTop(int lane) => y0 + lane * (laneHeight + gap);

            for (int lane = 0; lane < laneCount; lane++)
            {
                if (digital) DrawDigitalLane(list, x0, LaneTop(lane), width, laneHeight, scale);
                else DrawGraticule(list, x0, LaneTop(lane), width, laneHeight, scale);
            }

            var mouse = ImGui.GetMousePos();
            var inPlot = hovered && mouse.X >= x0 && mouse.X <= x0 + width && mouse.Y >= y0 && mouse.Y <= y0 + height;

            if (channelCount > 0 && !waiting)
            {
                for (int k = 0; k < enabled.Count; k++)
                {
                    DrawTrace(list, settings, buffer, enabled[k], left, window, x0, LaneTop(stacked ? k : 0), width, laneHeight, scale);
                }
            }

            for (int k = 0; k < enabled.Count; k++)
            {
                var top = LaneTop(stacked ? k : 0);
                // Analog channels mark their ground level; digital pins label their lane.
                var y = digital ? top + laneHeight / 2 : ChannelY(settings, enabled[k], 0, top, laneHeight);
                DrawMarker(list, new Vector2(x0 - 1, y), buffer.Names[enabled[k]], ChannelColor(enabled[k]), scale, true);
            }

            if (channelCount > 0)
            {
                var sourceLane = stacked ? Math.Max(0, enabled.IndexOf(triggerChannel)) : 0;
                var sourceTop = LaneTop(sourceLane);

                if (edgeTrigger && !digital)
                {
                    var levelY = ChannelY(settings, triggerChannel, settings.TriggerLevel, sourceTop, laneHeight);
                    levelY = Math.Max(sourceTop, Math.Min(sourceTop + laneHeight, levelY));
                    DrawDashed(list, new Vector2(x0, levelY), new Vector2(x0 + width, levelY), WithAlpha(ColTrigger, drag == DragTarget.TriggerLevel ? 200 : 90), scale);
                    DrawMarker(list, new Vector2(x0 + width + 1, levelY), "T", ColTrigger, scale, false);
                }
                if (edgeTrigger || settings.TriggerType == OscilloscopeTriggerType.Software)
                {
                    var tx = x0 + (float)settings.TriggerPosition * width;
                    list.AddLine(new Vector2(tx, y0), new Vector2(tx, y0 + height), WithAlpha(ColTrigger, 50), 1 * scale);
                    list.AddTriangleFilled(new Vector2(tx - 6 * scale, y0), new Vector2(tx + 6 * scale, y0), new Vector2(tx, y0 + 9 * scale), ColTrigger);
                }

                if (settings.Cursors)
                {
                    DrawCursor(list, "A", x0 + cursorA * width, y0, height, scale);
                    DrawCursor(list, "B", x0 + cursorB * width, y0, height, scale);
                }

                HandleMouse(settings, inPlot, mouse, x0, width, sourceTop, laneHeight, scale, triggerChannel, edgeTrigger, edgeTrigger && !digital);
            }

            DrawHeader(list, settings, buffer, origin, size.X, header, scale, waiting, timePerDivision);
            DrawFooter(list, settings, buffer, origin, size, footer, scale, channelCount);

            if (waiting || channelCount == 0)
            {
                var text = waiting ? "WAITING FOR TRIGGER" : "Waiting for data";
                var textSize = ImGui.CalcTextSize(text);
                list.AddText(new Vector2(x0 + (width - textSize.X) / 2, y0 + (height - textSize.Y) / 2), waiting ? ColTrigger : ColDim, text);
            }

            if (inPlot)
            {
                var wheel = ImGui.GetIO().MouseWheel;
                if (wheel != 0)
                {
                    var index = NearestIndex(SecondsPerDiv, timePerDivision) + (wheel > 0 ? -1 : 1);
                    settings.TimePerDivision = SecondsPerDiv[Math.Max(0, Math.Min(SecondsPerDiv.Length - 1, index))];
                }
            }
        }

        static void DrawCursor(ImDrawListPtr list, string label, float x, float y, float height, float scale)
        {
            DrawDashed(list, new Vector2(x, y), new Vector2(x, y + height), ColCursor, scale);
            list.AddText(new Vector2(x + 4 * scale, y + 2 * scale), ColCursor, label);
        }

        static void DrawDigitalLane(ImDrawListPtr list, float x, float y, float width, float height, float scale)
        {
            list.AddRectFilled(new Vector2(x, y), new Vector2(x + width, y + height), ColLaneFill, 3 * scale);
            for (int i = 1; i < HDiv; i++)
            {
                var gx = x + width * i / HDiv;
                list.AddLine(new Vector2(gx, y), new Vector2(gx, y + height), i == HDiv / 2 ? ColGridMajor : ColGridMinor, 1);
            }
            list.AddRect(new Vector2(x, y), new Vector2(x + width, y + height), ColGridMinor, 3 * scale, ImDrawFlags.None, 1f * scale);
        }

        /// <summary>The y of a digital level (0 or 1) inside a lane: low near the bottom, high near the top.</summary>
        static float DigitalY(float level, float laneTop, float laneHeight)
        {
            var pad = laneHeight * 0.2f;
            return laneTop + laneHeight - pad - level * (laneHeight - 2 * pad);
        }

        static void DrawGraticule(ImDrawListPtr list, float x, float y, float width, float height, float scale)
        {
            list.AddRectFilled(new Vector2(x, y), new Vector2(x + width, y + height), ColLaneFill, 3 * scale);
            for (int i = 1; i < HDiv; i++)
            {
                var gx = x + width * i / HDiv;
                list.AddLine(new Vector2(gx, y), new Vector2(gx, y + height), i == HDiv / 2 ? ColGridMajor : ColGridMinor, 1);
            }
            for (int j = 1; j < VDiv; j++)
            {
                var gy = y + height * j / VDiv;
                list.AddLine(new Vector2(x, gy), new Vector2(x + width, gy), j == VDiv / 2 ? ColGridMajor : ColGridMinor, 1);
            }

            // Fine ticks along the center axes, like a bench scope.
            var cx = x + width / 2;
            var cy = y + height / 2;
            var tick = 3 * scale;
            for (int i = 0; i <= HDiv * 5; i++)
            {
                var tx = x + width * i / (HDiv * 5);
                list.AddLine(new Vector2(tx, cy - tick), new Vector2(tx, cy + tick), ColGridMajor, 1);
            }
            for (int j = 0; j <= VDiv * 5; j++)
            {
                var ty = y + height * j / (VDiv * 5);
                list.AddLine(new Vector2(cx - tick, ty), new Vector2(cx + tick, ty), ColGridMajor, 1);
            }
            list.AddRect(new Vector2(x, y), new Vector2(x + width, y + height), ColBorder, 3 * scale, ImDrawFlags.None, 1.2f * scale);
        }

        unsafe void DrawTrace(ImDrawListPtr list, OscilloscopeVisualizer settings, ScopeBuffer buffer, int channel, long left, long window, float x0, float laneTop, float width, float laneHeight, float scale)
        {
            var first = Math.Max(left, buffer.BeginIndex);
            var last = Math.Min(left + window, buffer.EndIndex) - 1;
            if (last <= first) return;

            var color = ChannelColor(channel);
            var digital = buffer.IsDigital;
            float Y(float value) => digital ? DigitalY(value, laneTop, laneHeight) : ChannelY(settings, channel, value, laneTop, laneHeight);
            var columns = Math.Max(1, (int)width);
            var needed = Math.Max(columns, (int)Math.Min(window, columns)) * 2 + 8;
            if (points.Length < needed) points = new Vector2[needed];
            var count = 0;
            var span = (double)window;

            list.PushClipRect(new Vector2(x0, laneTop), new Vector2(x0 + width, laneTop + laneHeight), true);
            if (window <= columns)
            {
                // Zoomed in: connect the individual samples (digital pins hold each level until the next sample).
                for (long i = first; i <= last; i++)
                {
                    var x = x0 + (float)((i - left) / span * width);
                    var y = Y(buffer.Sample(channel, i));
                    points[count++] = new Vector2(x, y);
                    if (digital) points[count++] = new Vector2(x0 + (float)((i + 1 - left) / span * width), y);
                }
                fixed (Vector2* p = points) list.AddPolyline(p, count, color, ImDrawFlags.None, 1.8f * scale);
                if (!digital && width / window > 7 * scale)
                {
                    for (int i = 0; i < count; i++) list.AddCircleFilled(points[i], 2.5f * scale, color, 8);
                }
            }
            else
            {
                // Zoomed out: one min/max span per pixel column.
                var perColumn = window / (double)columns;
                var stride = Math.Max(1, (int)(perColumn / 16));
                var ascending = true;
                for (int c = 0; c < columns; c++)
                {
                    var from = Math.Max(left + (long)(c * perColumn), first);
                    var to = Math.Min(left + (long)((c + 1) * perColumn), last + 1);
                    if (to <= from) continue;
                    var lo = float.MaxValue;
                    var hi = float.MinValue;
                    for (long i = from; i < to; i += stride)
                    {
                        var v = buffer.Sample(channel, i);
                        if (v < lo) lo = v;
                        if (v > hi) hi = v;
                    }
                    var x = x0 + c + 0.5f;
                    var yLo = Y(lo);
                    var yHi = Y(hi);
                    // Alternate the stroke direction so the polyline reads as a continuous waveform.
                    points[count++] = new Vector2(x, ascending ? yLo : yHi);
                    points[count++] = new Vector2(x, ascending ? yHi : yLo);
                    ascending = !ascending;
                }
                if (count > 1)
                {
                    fixed (Vector2* p = points)
                    {
                        if (!digital) list.AddPolyline(p, count, WithAlpha(color, 70), ImDrawFlags.None, 4f * scale);
                        list.AddPolyline(p, count, color, ImDrawFlags.None, 1.5f * scale);
                    }
                }
            }
            list.PopClipRect();
        }

        static void DrawMarker(ImDrawListPtr list, Vector2 tip, string label, uint color, float scale, bool leftSide)
        {
            var w = 16 * scale;
            var h = 11 * scale;
            var d = leftSide ? -1 : 1;
            list.AddTriangleFilled(tip, new Vector2(tip.X + d * 8 * scale, tip.Y - h / 2), new Vector2(tip.X + d * 8 * scale, tip.Y + h / 2), color);
            var boxLeft = leftSide ? tip.X - 8 * scale - w : tip.X + 8 * scale;
            list.AddRectFilled(new Vector2(boxLeft, tip.Y - h / 2), new Vector2(boxLeft + w, tip.Y + h / 2), color, 2 * scale);
            list.AddText(new Vector2(boxLeft + 4 * scale, tip.Y - h / 2 - 1 * scale), ColOnChannel, label);
        }

        static void DrawDashed(ImDrawListPtr list, Vector2 from, Vector2 to, uint color, float scale)
        {
            var delta = to - from;
            var length = delta.Length();
            if (length < 1) return;
            var direction = delta / length;
            var dash = 6 * scale;
            for (float d = 0; d < length; d += dash * 2)
            {
                var end = Math.Min(d + dash, length);
                list.AddLine(from + direction * d, from + direction * end, color, 1.2f * scale);
            }
        }

        static void DrawHeader(ImDrawListPtr list, OscilloscopeVisualizer settings, ScopeBuffer buffer, Vector2 origin, float width, float height, float scale, bool waiting, double timePerDivision)
        {
            var x = origin.X + 12 * scale;
            var y = origin.Y + (height - ImGui.GetFontSize()) / 2;

            var armed = settings.TriggerMode != OscilloscopeTriggerMode.Off || buffer.SingleArmed;
            var state = !buffer.Running ? "STOP" : buffer.SingleArmed || waiting ? "WAIT" : buffer.Triggered ? "T'D" : armed ? "AUTO" : "RUN";
            var stateColor = state == "STOP" ? ColBad : state == "WAIT" ? ColWarn : state == "T'D" ? ColGood : ColDim;
            var chip = ImGui.CalcTextSize(state);
            var chipMin = new Vector2(x, y - 3 * scale);
            var chipMax = new Vector2(x + chip.X + 16 * scale, y + chip.Y + 3 * scale);
            list.AddRectFilled(chipMin, chipMax, WithAlpha(stateColor, 60), 4 * scale);
            list.AddRect(chipMin, chipMax, stateColor, 4 * scale, ImDrawFlags.None, 1.2f * scale);
            list.AddText(new Vector2(x + 8 * scale, y), stateColor, state);
            x += chip.X + 28 * scale;

            var text = $"{FormatTime(timePerDivision)}/div    {FormatFrequency(buffer.Frequency)}S/s    {FormatCount(Math.Max(0, buffer.EndIndex - buffer.BeginIndex))} pts";
            list.AddText(new Vector2(x, y), ColText, text);
            x += ImGui.CalcTextSize(text).X + 24 * scale;

            if (buffer.TotalLost > 0 || buffer.LastCorrupted > 0)
            {
                list.AddText(new Vector2(x, y), ColWarn, $"LOST {buffer.TotalLost}" + (buffer.LastCorrupted > 0 ? $"  CORRUPT {buffer.LastCorrupted}" : string.Empty));
            }

            string trigger;
            if (settings.TriggerMode == OscilloscopeTriggerMode.Off && !buffer.SingleArmed) trigger = "Trig: off";
            else if (settings.TriggerType == OscilloscopeTriggerType.Software) trigger = "Trig: software";
            else
            {
                var channel = Math.Max(0, Math.Min(buffer.ChannelCount - 1, settings.TriggerChannel));
                var name = buffer.ChannelCount > 0 ? buffer.Names[channel] : "-";
                trigger = buffer.IsDigital
                    ? $"Trig: {name} {settings.TriggerSlope}"
                    : $"Trig: CH{name} {settings.TriggerSlope} {FormatVolts(settings.TriggerLevel)}";
            }
            var triggerSize = ImGui.CalcTextSize(trigger);
            list.AddText(new Vector2(origin.X + width - triggerSize.X - 14 * scale, y), ColTrigger, trigger);
        }

        static void DrawFooter(ImDrawListPtr list, OscilloscopeVisualizer settings, ScopeBuffer buffer, Vector2 origin, Vector2 size, float height, float scale, int channelCount)
        {
            if (height <= 0) return;
            var x = origin.X + 10 * scale;
            var y = origin.Y + size.Y - height;
            for (int r = 0; r < channelCount; r++)
            {
                var color = ChannelColor(r);
                var state = Channel(settings, r);
                var label = $"{buffer.Names[r]}  {FormatVolts(state.VoltsPerDivision)}/div";
                var textSize = ImGui.CalcTextSize(label);
                var boxWidth = textSize.X + 18 * scale;
                var min = new Vector2(x, y);
                var max = new Vector2(x + boxWidth, y + height - 6 * scale);
                var textPosition = new Vector2(x + 9 * scale, y + (height - 6 * scale - textSize.Y) / 2);
                if (state.Enabled)
                {
                    list.AddRectFilled(min, max, color, 4 * scale);
                    list.AddText(textPosition, ColOnChannel, label);
                }
                else
                {
                    list.AddRect(min, max, WithAlpha(color, 120), 4 * scale, ImDrawFlags.None, 1.2f * scale);
                    list.AddText(textPosition, WithAlpha(color, 140), label);
                }
                x += boxWidth + 8 * scale;
            }
        }

        void HandleMouse(OscilloscopeVisualizer settings, bool inPlot, Vector2 mouse, float x0, float width, float sourceTop, float laneHeight, float scale, int triggerChannel, bool edgeTrigger, bool levelTrigger)
        {
            if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) drag = DragTarget.None;
            else if (drag == DragTarget.None && inPlot && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                var best = 9 * scale;
                if (levelTrigger)
                {
                    var levelY = ChannelY(settings, triggerChannel, settings.TriggerLevel, sourceTop, laneHeight);
                    if (Math.Abs(mouse.Y - levelY) < best) { best = Math.Abs(mouse.Y - levelY); drag = DragTarget.TriggerLevel; }
                }
                if (edgeTrigger || settings.TriggerType == OscilloscopeTriggerType.Software)
                {
                    var positionX = x0 + (float)settings.TriggerPosition * width;
                    if (Math.Abs(mouse.X - positionX) < best && mouse.Y < sourceTop + 18 * scale) { best = Math.Abs(mouse.X - positionX); drag = DragTarget.TriggerPosition; }
                }
                if (settings.Cursors)
                {
                    var a = Math.Abs(mouse.X - (x0 + cursorA * width));
                    var b = Math.Abs(mouse.X - (x0 + cursorB * width));
                    if (a < best) { best = a; drag = DragTarget.CursorA; }
                    if (b < best) drag = DragTarget.CursorB;
                }
            }

            switch (drag)
            {
                case DragTarget.TriggerLevel:
                    var state = Channel(settings, triggerChannel);
                    var pixelsPerVolt = (laneHeight / VDiv) / Math.Max(1e-9, state.VoltsPerDivision);
                    settings.TriggerLevel = (sourceTop + laneHeight / 2 - mouse.Y) / pixelsPerVolt - state.Offset;
                    break;
                case DragTarget.TriggerPosition:
                    settings.TriggerPosition = (mouse.X - x0) / width;
                    break;
                case DragTarget.CursorA:
                    cursorA = Math.Max(0, Math.Min(1, (mouse.X - x0) / width));
                    break;
                case DragTarget.CursorB:
                    cursorB = Math.Max(0, Math.Min(1, (mouse.X - x0) / width));
                    break;
            }
        }

        void DrawControls(OscilloscopeVisualizer settings, ScopeBuffer buffer, float scale)
        {
            var half = (ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) / 2;
            var running = buffer.Running;

            ImGui.PushStyleColor(ImGuiCol.Button, running ? Vec(30, 120, 70) : Vec(150, 50, 50));
            if (ImGui.Button(running ? "RUN" : "STOP", new Vector2(half, 28 * scale)))
            {
                buffer.Running = !running;
                buffer.Disarm();
            }
            ImGui.PopStyleColor();
            ImGui.SameLine();
            if (ImGui.Button("SINGLE", new Vector2(half, 28 * scale)) && buffer.ChannelCount > 0) buffer.Arm();

            SectionLabel("HORIZONTAL");
            var timeIndex = NearestIndex(SecondsPerDiv, SecondsPerDivision(settings, buffer));
            ImGui.SetNextItemWidth(-1);
            if (ImGui.SliderInt("##timediv", ref timeIndex, 0, SecondsPerDiv.Length - 1, FormatTime(SecondsPerDiv[timeIndex]) + "/div", ImGuiSliderFlags.None))
            {
                settings.TimePerDivision = SecondsPerDiv[timeIndex];
            }

            SectionLabel("TRIGGER");
            var type = (int)settings.TriggerType;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.Combo("##type", ref type, TriggerTypes, TriggerTypes.Length)) settings.TriggerType = (OscilloscopeTriggerType)type;
            var mode = (int)settings.TriggerMode;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.Combo("##mode", ref mode, TriggerModes, TriggerModes.Length)) settings.TriggerMode = (OscilloscopeTriggerMode)mode;

            if (settings.TriggerType == OscilloscopeTriggerType.Edge)
            {
                if (buffer.ChannelCount > 0)
                {
                    var sources = new string[buffer.ChannelCount];
                    for (int i = 0; i < sources.Length; i++) sources[i] = buffer.IsDigital ? "Source " + buffer.Names[i] : "Source CH" + buffer.Names[i];
                    var source = Math.Max(0, Math.Min(sources.Length - 1, settings.TriggerChannel));
                    ImGui.SetNextItemWidth(-1);
                    if (ImGui.Combo("##source", ref source, sources, sources.Length)) settings.TriggerChannel = source;
                }
                var slope = (int)settings.TriggerSlope;
                ImGui.SetNextItemWidth(-1);
                if (ImGui.Combo("##slope", ref slope, Slopes, Slopes.Length)) settings.TriggerSlope = (OscilloscopeTriggerSlope)slope;
                if (!buffer.IsDigital)
                {
                    var level = (float)settings.TriggerLevel;
                    ImGui.SetNextItemWidth(-1);
                    if (ImGui.DragFloat("##level", ref level, 0.005f, -50, 50, "Level %.3f V", ImGuiSliderFlags.None)) settings.TriggerLevel = level;
                }
            }
            else
            {
                ImGui.TextUnformatted("Captures on each element of");
                ImGui.TextUnformatted("the operator's second input.");
            }
            var position = (float)settings.TriggerPosition;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.SliderFloat("##position", ref position, 0.02f, 0.98f, "Position %.2f", ImGuiSliderFlags.None)) settings.TriggerPosition = position;

            SectionLabel("DISPLAY");
            if (!buffer.IsDigital)
            {
                var stacked = settings.Stacked;
                if (ImGui.Checkbox("Stacked lanes", ref stacked)) settings.Stacked = stacked;
                ImGui.SameLine();
            }
            var cursors = settings.Cursors;
            if (ImGui.Checkbox("Cursors", ref cursors)) settings.Cursors = cursors;

            var channelCount = Math.Min(buffer.ChannelCount, settings.Channels.Count);
            if (buffer.IsDigital)
            {
                // Pins: a compact grid of toggles instead of per-channel scale controls.
                ImGui.Spacing();
                for (int r = 0; r < channelCount; r++)
                {
                    if (r % 4 != 0) ImGui.SameLine();
                    var state = Channel(settings, r);
                    ImGui.PushStyleColor(ImGuiCol.Text, ImGui.ColorConvertU32ToFloat4(ChannelColor(r)));
                    var pinEnabled = state.Enabled;
                    if (ImGui.Checkbox($"{buffer.Names[r]}##pin{r}", ref pinEnabled)) state.Enabled = pinEnabled;
                    ImGui.PopStyleColor();
                }
                channelCount = 0;
            }
            for (int r = 0; r < channelCount; r++)
            {
                var state = Channel(settings, r);
                ImGui.Spacing();
                ImGui.PushStyleColor(ImGuiCol.Text, ImGui.ColorConvertU32ToFloat4(ChannelColor(r)));
                var channelEnabled = state.Enabled;
                if (ImGui.Checkbox($"CH{buffer.Names[r]}##enable{r}", ref channelEnabled)) state.Enabled = channelEnabled;
                ImGui.PopStyleColor();

                var scaleIndex = NearestIndex(VoltsPerDiv, state.VoltsPerDivision);
                ImGui.SetNextItemWidth(-1);
                if (ImGui.SliderInt($"##vdiv{r}", ref scaleIndex, 0, VoltsPerDiv.Length - 1, FormatVolts(VoltsPerDiv[scaleIndex]) + "/div", ImGuiSliderFlags.None))
                {
                    state.VoltsPerDivision = VoltsPerDiv[scaleIndex];
                }
                var offset = (float)state.Offset;
                ImGui.SetNextItemWidth(-1);
                if (ImGui.DragFloat($"##offset{r}", ref offset, 0.01f, -50, 50, "Offset %.3f V", ImGuiSliderFlags.None)) state.Offset = offset;
            }

            SectionLabel("MEASURE");
            DrawMeasurements(settings, buffer, Math.Min(buffer.ChannelCount, settings.Channels.Count));
        }

        static void SectionLabel(string text)
        {
            ImGui.Spacing();
            ImGui.PushStyleColor(ImGuiCol.Text, Vec(124, 138, 160));
            ImGui.TextUnformatted(text);
            ImGui.PopStyleColor();
            ImGui.Separator();
        }

        void DrawMeasurements(OscilloscopeVisualizer settings, ScopeBuffer buffer, int channelCount)
        {
            var (left, window) = lastWindow;
            if (channelCount == 0 || left == long.MinValue) { ImGui.TextUnformatted("-"); return; }
            var first = Math.Max(left, buffer.BeginIndex);
            var last = Math.Min(left + window, buffer.EndIndex) - 1;
            if (last <= first) { ImGui.TextUnformatted("-"); return; }

            var stride = (int)Math.Max(1, (last - first) / 20000);
            if (buffer.IsDigital)
            {
                DrawDigitalMeasurements(settings, buffer, channelCount, first, last, stride);
                return;
            }
            for (int r = 0; r < channelCount; r++)
            {
                if (!Channel(settings, r).Enabled) continue;
                float min = float.MaxValue, max = float.MinValue;
                double sum = 0, squares = 0;
                long n = 0;
                for (long i = first; i <= last; i += stride)
                {
                    var v = buffer.Sample(r, i);
                    if (v < min) min = v;
                    if (v > max) max = v;
                    sum += v;
                    squares += (double)v * v;
                    n++;
                }

                // Frequency from rising crossings of the mid level (with hysteresis against noise).
                var mid = (min + max) / 2;
                var hysteresis = (max - min) * 0.1f;
                var armed = false;
                long firstCross = -1, lastCross = -1;
                var crossings = 0;
                for (long i = first; i <= last; i += stride)
                {
                    var v = buffer.Sample(r, i);
                    if (v < mid - hysteresis) armed = true;
                    else if (armed && v > mid + hysteresis)
                    {
                        armed = false;
                        crossings++;
                        if (firstCross < 0) firstCross = i;
                        lastCross = i;
                    }
                }

                var frequencyText = crossings >= 2 ? FormatFrequency((crossings - 1) * buffer.Frequency / (lastCross - firstCross)) + "Hz" : "--";
                ImGui.TextColored(ImGui.ColorConvertU32ToFloat4(ChannelColor(r)), $"CH{buffer.Names[r]}");
                ImGui.SameLine();
                ImGui.TextUnformatted($"Vpp {FormatVolts(max - min)}  Vavg {FormatVolts(sum / n)}");
                ImGui.TextUnformatted($"     Vrms {FormatVolts(Math.Sqrt(squares / n))}  f {frequencyText}");
            }

            DrawCursorMeasurements(settings, buffer, channelCount, left, window);
        }

        void DrawDigitalMeasurements(OscilloscopeVisualizer settings, ScopeBuffer buffer, int channelCount, long first, long last, int stride)
        {
            for (int r = 0; r < channelCount; r++)
            {
                if (!Channel(settings, r).Enabled) continue;
                long n = 0, high = 0, rising = 0, falling = 0;
                long firstRise = -1, lastRise = -1;
                var previous = buffer.Sample(r, first);
                for (long i = first; i <= last; i += stride)
                {
                    var v = buffer.Sample(r, i);
                    n++;
                    if (v > 0.5f) high++;
                    if (v > previous) { rising++; if (firstRise < 0) firstRise = i; lastRise = i; }
                    else if (v < previous) falling++;
                    previous = v;
                }

                var frequencyText = rising >= 2 ? FormatFrequency((rising - 1) * buffer.Frequency / (lastRise - firstRise)) + "Hz" : "--";
                ImGui.TextColored(ImGui.ColorConvertU32ToFloat4(ChannelColor(r)), buffer.Names[r]);
                ImGui.SameLine();
                ImGui.TextUnformatted($"f {frequencyText}  duty {100.0 * high / Math.Max(1, n):0}%  edges {rising + falling}");
            }
            DrawCursorMeasurements(settings, buffer, channelCount, lastWindow.Left, lastWindow.Window);
        }

        void DrawCursorMeasurements(OscilloscopeVisualizer settings, ScopeBuffer buffer, int channelCount, long left, long window)
        {
            if (settings.Cursors)
            {
                var dt = Math.Abs(cursorB - cursorA) * window / buffer.Frequency;
                ImGui.Spacing();
                ImGui.TextColored(Vec(120, 255, 170), $"dT {FormatTime(dt)}   1/dT {(dt > 0 ? FormatFrequency(1 / dt) + "Hz" : "--")}");
                if (buffer.IsDigital) return;
                var aIndex = left + (long)(cursorA * window);
                var bIndex = left + (long)(cursorB * window);
                for (int r = 0; r < channelCount; r++)
                {
                    if (!Channel(settings, r).Enabled || aIndex < buffer.BeginIndex || bIndex < buffer.BeginIndex || aIndex >= buffer.EndIndex || bIndex >= buffer.EndIndex) continue;
                    ImGui.TextColored(ImGui.ColorConvertU32ToFloat4(ChannelColor(r)), $"CH{buffer.Names[r]}  dV {FormatVolts(buffer.Sample(r, bIndex) - buffer.Sample(r, aIndex))}");
                }
            }
        }

        // The default ImGui font is ASCII only, so units avoid micro and Greek symbols.
        static string FormatTime(double seconds)
        {
            var magnitude = Math.Abs(seconds);
            if (magnitude >= 1) return seconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";
            if (magnitude >= 1e-3) return (seconds * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " ms";
            if (magnitude >= 1e-6) return (seconds * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " us";
            return (seconds * 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " ns";
        }

        static string FormatVolts(double volts)
        {
            var magnitude = Math.Abs(volts);
            if (magnitude >= 1 || magnitude == 0) return volts.ToString("0.###", CultureInfo.InvariantCulture) + " V";
            return (volts * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " mV";
        }

        static string FormatFrequency(double hertz)
        {
            if (hertz >= 1e6) return (hertz / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " M";
            if (hertz >= 1e3) return (hertz / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " k";
            return hertz.ToString("0.###", CultureInfo.InvariantCulture) + " ";
        }

        static string FormatCount(long count)
        {
            if (count >= 1_000_000) return (count / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " M";
            if (count >= 1_000) return (count / 1e3).ToString("0.#", CultureInfo.InvariantCulture) + " k";
            return count.ToString(CultureInfo.InvariantCulture);
        }
    }
}
