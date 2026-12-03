using System;
using Xunit;

namespace WaveForms.Net.Tests
{
    /// <summary>Tests of the pure calculations used by <see cref="DigitalOut"/>; they need no device.</summary>
    public class DigitalOutTests
    {
        // Typical limits: a 100 MHz clock, 32-bit divider, 16-bit counters.
        const double Clock = 100e6;
        const uint DividerMax = uint.MaxValue;
        const uint CounterMax = 32767;

        [Theory]
        [InlineData(1000, 0.5)]
        [InlineData(1e6, 0.25)]
        [InlineData(10, 0.9)]
        [InlineData(10e6, 0.5)]
        public void CalculatePulse_ReproducesFrequencyAndDuty(double frequency, double duty)
        {
            var (divider, low, high) = DigitalOut.CalculatePulse(Clock, frequency, duty, 1, DividerMax, 1, CounterMax);

            var actual = Clock / (divider * (double)(low + high));
            Assert.InRange(actual / frequency, 0.99, 1.01);
            Assert.InRange((double)high / (low + high), duty - 0.02, duty + 0.02);
            Assert.InRange(low, 1u, CounterMax);
            Assert.InRange(high, 1u, CounterMax);
        }

        [Fact]
        public void CalculatePulse_PrefersTheFinestPeriod()
        {
            // 1 kHz needs 100000 ticks per period at divider 1, which does not fit two 15-bit counters.
            var (divider, low, high) = DigitalOut.CalculatePulse(Clock, 1000, 0.5, 1, DividerMax, 1, CounterMax);

            Assert.True(divider > 1);
            Assert.True(low + high > 1000);
        }

        [Fact]
        public void CalculatePulse_RejectsFrequenciesTheDeviceCannotMake()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => DigitalOut.CalculatePulse(Clock, 80e6, 0.5, 1, DividerMax, 1, CounterMax));
            Assert.Throws<ArgumentOutOfRangeException>(() => DigitalOut.CalculatePulse(Clock, 1e-3, 0.5, 1, 1000, 1, CounterMax));
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(1.0)]
        [InlineData(-0.5)]
        public void CalculatePulse_RejectsInvalidDutyCycle(double duty)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => DigitalOut.CalculatePulse(Clock, 1000, duty, 1, DividerMax, 1, CounterMax));
        }

        [Fact]
        public void PackBits_IsLeastSignificantBitFirst()
        {
            var packed = DigitalOut.PackBits(new[] { true, false, true, true, false, false, false, false, true });

            Assert.Equal(new byte[] { 0b0000_1101, 0b0000_0001 }, packed);
        }
    }
}
