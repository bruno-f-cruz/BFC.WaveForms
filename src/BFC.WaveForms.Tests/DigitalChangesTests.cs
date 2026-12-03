using System.Linq;
using Xunit;

namespace BFC.WaveForms.Tests
{
    public class DigitalChangesTests
    {
        static DigitalChanges.ChangeDetector Create() => new();

        [Fact]
        public void FirstSample_IsEmittedAsInitialState()
        {
            var detector = Create();

            var changes = detector.Process(new[] { 0b101, 0b101, 0b101 }, sampleIndex: 0, lost: 0, frequency: 1000, timestamp: 10, pinCount: 3);

            var change = Assert.Single(changes);
            Assert.Equal(10, change.Timestamp);
            Assert.Equal(new[] { true, false, true }, change.Pins);
        }

        [Fact]
        public void OnlySamplesWherePinsChangeAreEmitted()
        {
            var detector = Create();

            var changes = detector.Process(new[] { 0, 0, 1, 1, 3, 3, 2 }, 0, 0, frequency: 1000, timestamp: 0, pinCount: 2);

            Assert.Equal(new[] { 0.0, 0.002, 0.004, 0.006 }, changes.Select(c => c.Timestamp).ToArray());
            Assert.Equal(new[] { false, false }, changes[0].Pins);
            Assert.Equal(new[] { true, false }, changes[1].Pins);
            Assert.Equal(new[] { true, true }, changes[2].Pins);
            Assert.Equal(new[] { false, true }, changes[3].Pins);
        }

        [Fact]
        public void LastSampleIsRememberedAcrossFrames()
        {
            var detector = Create();
            detector.Process(new[] { 0, 0, 0 }, 0, 0, 1000, 0, 1);

            var unchanged = detector.Process(new[] { 0, 0 }, 3, 0, 1000, 0.003, 1);
            var changed = detector.Process(new[] { 1, 1 }, 5, 0, 1000, 0.005, 1);

            Assert.Empty(unchanged);
            var change = Assert.Single(changed);
            Assert.Equal(0.005, change.Timestamp, 6); // the change is on the first sample of the frame
            Assert.Equal(new[] { true }, change.Pins);
        }

        [Fact]
        public void LostSamples_KeepMemoryAndMoveTheTimestamp()
        {
            var detector = Create();
            detector.Process(new[] { 0, 0 }, 0, 0, 1000, 0, 1);

            // 100 samples were lost, so this frame starts at index 102.
            var changes = detector.Process(new[] { 1, 1 }, 102, lost: 100, frequency: 1000, timestamp: 0.102, pinCount: 1);

            var change = Assert.Single(changes);
            Assert.Equal(0.102, change.Timestamp, 6);
        }

        [Fact]
        public void NewTriggeredCapture_ResetsMemory()
        {
            var detector = Create();
            detector.Process(new[] { 1, 1 }, 0, 0, 1000, 0, 1);

            // Triggered captures are numbered 0, 1, 2...: not contiguous with the previous samples and nothing lost.
            var changes = detector.Process(new[] { 1, 1 }, 1, lost: 0, frequency: 1000, timestamp: 5, pinCount: 1);

            var change = Assert.Single(changes); // the initial state of the new capture, although the level did not change
            Assert.Equal(5, change.Timestamp);
        }

        [Fact]
        public void AllThirtyTwoPinsAreDecoded()
        {
            var detector = Create();

            var change = Assert.Single(detector.Process(new[] { unchecked((int)0x80000001) }, 0, 0, 1000, 0, 32));

            Assert.Equal(32, change.Pins.Length);
            Assert.True(change.Pins[0]);
            Assert.True(change.Pins[31]);
            Assert.Equal(2, change.Pins.Count(pin => pin));
        }
    }
}
