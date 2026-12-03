#if NETFRAMEWORK
using System.Linq;
using Xunit;

namespace BFC.WaveForms.Tests
{
    public class ScopeBufferTests
    {
        static readonly int[] Channel0 = { 0 };
        static readonly double[] Range5 = { 5.0 };

        // A sawtooth with a period of 100 samples: sample i is (i % 100) / 100 volts.
        static double[] Sawtooth(int start, int count) => Enumerable.Range(start, count).Select(i => (i % 100) / 100.0).ToArray();

        static void AppendSawtooth(ScopeBuffer buffer, int start, int count, long lost = 0)
        {
            buffer.Append(start, 1000, 1, count, Sawtooth(start, count), Channel0, Range5, lost, 0);
        }

        static ScopeBuffer CreateSawtooth(OscilloscopeVisualizer scope, int samples)
        {
            var buffer = new ScopeBuffer(scope);
            AppendSawtooth(buffer, 0, samples);
            return buffer;
        }

        [Fact]
        public void EdgeTrigger_PlacesRisingCrossingAtTriggerPosition()
        {
            var scope = new OscilloscopeVisualizer { TriggerLevel = 0.5, TriggerMode = OscilloscopeTriggerMode.Normal };
            var buffer = CreateSawtooth(scope, 1000);

            var left = buffer.ResolveWindow(window: 200, pre: 50);

            Assert.True(buffer.Triggered);
            Assert.Equal(0.5f, buffer.Sample(0, left + 50), 3); // the sample at the trigger position is the crossing
            Assert.Equal(50, (left + 50) % 100);
        }

        [Fact]
        public void EdgeTrigger_FallingSlopeFindsDrop()
        {
            var scope = new OscilloscopeVisualizer { TriggerLevel = 0.5, TriggerSlope = OscilloscopeTriggerSlope.Falling };
            var buffer = CreateSawtooth(scope, 1000);

            Assert.NotEqual(long.MinValue, buffer.ResolveWindow(200, 100));
            Assert.True(buffer.Triggered);
        }

        [Fact]
        public void NormalMode_WaitsWhenLevelNeverCrossed()
        {
            var scope = new OscilloscopeVisualizer { TriggerLevel = 5, TriggerMode = OscilloscopeTriggerMode.Normal };
            var buffer = CreateSawtooth(scope, 1000);

            Assert.Equal(long.MinValue, buffer.ResolveWindow(200, 100));
            Assert.False(buffer.Triggered);
        }

        [Fact]
        public void AutoMode_FreeRunsWhenLevelNeverCrossed()
        {
            var scope = new OscilloscopeVisualizer { TriggerLevel = 5, TriggerMode = OscilloscopeTriggerMode.Auto };
            var buffer = CreateSawtooth(scope, 1000);

            Assert.Equal(800, buffer.ResolveWindow(200, 100));
            Assert.False(buffer.Triggered);
        }

        [Fact]
        public void SoftwareTrigger_IsIgnoredForEdgeType()
        {
            var scope = new OscilloscopeVisualizer { TriggerType = OscilloscopeTriggerType.Edge, TriggerLevel = 5, TriggerMode = OscilloscopeTriggerMode.Normal };
            var buffer = CreateSawtooth(scope, 1000);

            buffer.RequestSoftwareTrigger();

            Assert.Equal(long.MinValue, buffer.ResolveWindow(200, 100));
        }

        [Fact]
        public void SoftwareTrigger_CapturesWhenEnoughSamplesFollow()
        {
            var scope = new OscilloscopeVisualizer { TriggerType = OscilloscopeTriggerType.Software, TriggerMode = OscilloscopeTriggerMode.Normal };
            var buffer = CreateSawtooth(scope, 1000);
            Assert.Equal(long.MinValue, buffer.ResolveWindow(200, 100)); // no event yet

            buffer.RequestSoftwareTrigger(); // at sample 1000
            Assert.Equal(long.MinValue, buffer.ResolveWindow(200, 100)); // needs 100 more samples after the event

            AppendSawtooth(buffer, 1000, 150);
            Assert.Equal(900, buffer.ResolveWindow(200, 100)); // event sample 1000 sits at the trigger position
            Assert.True(buffer.Triggered);

            // The capture is held while later samples arrive.
            AppendSawtooth(buffer, 1150, 500);
            Assert.Equal(900, buffer.ResolveWindow(200, 100));
        }

        [Fact]
        public void SoftwareTrigger_IsIgnoredWhenModeIsOff()
        {
            var scope = new OscilloscopeVisualizer { TriggerType = OscilloscopeTriggerType.Software, TriggerMode = OscilloscopeTriggerMode.Off };
            var buffer = CreateSawtooth(scope, 1000);

            buffer.RequestSoftwareTrigger();

            Assert.Equal(800, buffer.ResolveWindow(200, 100));
            Assert.False(buffer.Triggered);
        }

        [Fact]
        public void Single_StopsRecordingAfterTrigger()
        {
            var scope = new OscilloscopeVisualizer { TriggerLevel = 0.5 };
            var buffer = CreateSawtooth(scope, 1000);
            buffer.Arm();
            Assert.Equal(1000, buffer.ResolveWindow(200, 100)); // record restarted: too few samples, so it draws from the start

            AppendSawtooth(buffer, 1000, 600);
            Assert.NotEqual(long.MinValue, buffer.ResolveWindow(200, 100));

            Assert.False(buffer.Running);
            Assert.False(buffer.SingleArmed);
        }

        [Fact]
        public void LostSamples_RestartTheRecord()
        {
            var scope = new OscilloscopeVisualizer();
            var buffer = CreateSawtooth(scope, 500);

            AppendSawtooth(buffer, 600, 100, lost: 100);

            Assert.Equal(600, buffer.BeginIndex);
            Assert.Equal(700, buffer.EndIndex);
            Assert.Equal(100, buffer.TotalLost);
        }

        // Pin 0 toggles every 50 samples (period 100); pin 1 is always high; pin 2 is always low.
        static int[] DigitalPattern(int start, int count) =>
            Enumerable.Range(start, count).Select(i => ((i / 50) % 2) | 0b010).ToArray();

        [Fact]
        public void Digital_ExposesEachPinAsABit()
        {
            var scope = new OscilloscopeVisualizer();
            var buffer = new ScopeBuffer(scope);

            buffer.AppendDigital(0, 1000, 3, DigitalPattern(0, 200), 0, 0);

            Assert.True(buffer.IsDigital);
            Assert.Equal(3, buffer.ChannelCount);
            Assert.Equal(new[] { "D0", "D1", "D2" }, buffer.Names);
            Assert.Equal(0f, buffer.Sample(0, 10));
            Assert.Equal(1f, buffer.Sample(0, 60));
            Assert.All(Enumerable.Range(0, 200), i => Assert.Equal(1f, buffer.Sample(1, i)));
            Assert.All(Enumerable.Range(0, 200), i => Assert.Equal(0f, buffer.Sample(2, i)));
            Assert.Equal(3, scope.Channels.Count);
        }

        [Fact]
        public void Digital_EdgeTriggerWatchesAPin()
        {
            var scope = new OscilloscopeVisualizer { TriggerChannel = 0, TriggerSlope = OscilloscopeTriggerSlope.Rising, TriggerMode = OscilloscopeTriggerMode.Normal };
            var buffer = new ScopeBuffer(scope);
            buffer.AppendDigital(0, 1000, 3, DigitalPattern(0, 1000), 0, 0);

            var left = buffer.ResolveWindow(window: 200, pre: 50);

            Assert.True(buffer.Triggered);
            Assert.Equal(0f, buffer.Sample(0, left + 49));
            Assert.Equal(1f, buffer.Sample(0, left + 50)); // the rising edge sits at the trigger position
        }

        [Fact]
        public void Digital_TriggerOnAPinThatNeverChangesWaitsInNormalMode()
        {
            var scope = new OscilloscopeVisualizer { TriggerChannel = 1, TriggerMode = OscilloscopeTriggerMode.Normal };
            var buffer = new ScopeBuffer(scope);
            buffer.AppendDigital(0, 1000, 3, DigitalPattern(0, 1000), 0, 0);

            Assert.Equal(long.MinValue, buffer.ResolveWindow(200, 100));
        }

        [Fact]
        public void Digital_SoftwareTriggerAndLostSamplesBehaveLikeAnalog()
        {
            var scope = new OscilloscopeVisualizer { TriggerType = OscilloscopeTriggerType.Software, TriggerMode = OscilloscopeTriggerMode.Normal };
            var buffer = new ScopeBuffer(scope);
            buffer.AppendDigital(0, 1000, 3, DigitalPattern(0, 1000), 0, 0);
            buffer.RequestSoftwareTrigger();
            buffer.AppendDigital(1000, 1000, 3, DigitalPattern(1000, 150), 0, 0);

            Assert.Equal(900, buffer.ResolveWindow(200, 100));

            buffer.AppendDigital(1300, 1000, 3, DigitalPattern(1300, 100), 150, 0);
            Assert.Equal(1300, buffer.BeginIndex);
            Assert.Equal(150, buffer.TotalLost);
        }

        [Fact]
        public void SwitchingFromDigitalToAnalog_ReplacesTheRecord()
        {
            var scope = new OscilloscopeVisualizer();
            var buffer = new ScopeBuffer(scope);
            buffer.AppendDigital(0, 1000, 3, DigitalPattern(0, 100), 0, 0);

            AppendSawtooth(buffer, 0, 100);

            Assert.False(buffer.IsDigital);
            Assert.Equal(1, buffer.ChannelCount);
        }

        [Fact]
        public void UnconfiguredChannels_GetScaleFromRange()
        {
            var scope = new OscilloscopeVisualizer();
            var buffer = new ScopeBuffer(scope);

            buffer.Append(0, 1000, 2, 4, new double[8], new[] { 0, 1 }, new[] { 5.0, 50.0 }, 0, 0);

            Assert.Equal(2, scope.Channels.Count);
            Assert.Equal(1, scope.Channels[0].VoltsPerDivision); // 5 V / 8 divisions -> 1 V/div
            Assert.Equal(10, scope.Channels[1].VoltsPerDivision);
            Assert.Equal(new[] { "1", "2" }, buffer.Names);
        }
    }
}
#endif
