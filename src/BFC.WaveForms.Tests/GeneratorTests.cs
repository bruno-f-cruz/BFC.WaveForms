using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using Bonsai;
using Bonsai.Expressions;
using WaveForms.Net;
using Xunit;

namespace BFC.WaveForms.Tests
{
    /// <summary>Device-free tests of the generator and protocol operators.</summary>
    public class GeneratorTests
    {
        static T RoundTrip<T>(T element) where T : class
        {
            var workflow = new WorkflowBuilder();
            workflow.Workflow.Add(new CombinatorBuilder { Combinator = element });
            var text = new StringBuilder();
            using (var writer = XmlWriter.Create(text, new XmlWriterSettings { Indent = true }))
                WorkflowBuilder.Serializer.Serialize(writer, workflow);
            using var reader = XmlReader.Create(new StringReader(text.ToString()));
            var loaded = (WorkflowBuilder)WorkflowBuilder.Serializer.Deserialize(reader)!;
            return (T)((CombinatorBuilder)loaded.Workflow.Single().Value).Combinator;
        }

        [Fact]
        public void FunctionGenerator_RoundTripsModulation()
        {
            var generator = new AnalogOutputFunctionGenerator { Channel = 1, Waveform = AnalogOutFunction.Square, Frequency = 250, Amplitude = 2.5, Symmetry = 30 };
            generator.AmplitudeModulation.Enabled = true;
            generator.AmplitudeModulation.Frequency = 7;
            generator.FrequencyModulation.Amplitude = 20;

            var loaded = RoundTrip(generator);

            Assert.Equal(1, loaded.Channel);
            Assert.Equal(AnalogOutFunction.Square, loaded.Waveform);
            Assert.Equal(250, loaded.Frequency);
            Assert.Equal(30, loaded.Symmetry);
            Assert.True(loaded.AmplitudeModulation.Enabled);
            Assert.Equal(7, loaded.AmplitudeModulation.Frequency);
            Assert.Equal(20, loaded.FrequencyModulation.Amplitude);
        }

        [Fact]
        public void PatternGenerator_RoundTripsSettings()
        {
            var loaded = RoundTrip(new DigitalOutputPatternGenerator { Pin = 3, Type = DigitalPatternType.Pattern, Pattern = "1101", Frequency = 5000 });

            Assert.Equal(3, loaded.Pin);
            Assert.Equal(DigitalPatternType.Pattern, loaded.Type);
            Assert.Equal("1101", loaded.Pattern);
            Assert.Equal(5000, loaded.Frequency);
        }

        [Fact]
        public void ParsePattern_AcceptsOnlyBits()
        {
            Assert.Equal(new[] { true, false, true }, DigitalOutputPatternGenerator.ParsePattern("101"));
            Assert.Throws<ArgumentException>(() => DigitalOutputPatternGenerator.ParsePattern("10x"));
        }

        [Fact]
        public void ProtocolOperators_RoundTripSettings()
        {
            Assert.Equal(2, RoundTrip(new DigitalSpi { Mosi = 5, Mode = 2, Timeout = 0.25 }).Mode);
            Assert.Equal(0.25, RoundTrip(new DigitalSpi { Timeout = 0.25 }).Timeout);
            Assert.Equal(400e3, RoundTrip(new DigitalI2c { Rate = 400e3 }).Rate);
            Assert.Equal(115200, RoundTrip(new DigitalUart { BaudRate = 115200 }).BaudRate);
            Assert.Equal(500e3, RoundTrip(new DigitalCan { BitRate = 500e3 }).BitRate);
        }

        [Fact]
        public async System.Threading.Tasks.Task RunAsync_FlagsTimeouts()
        {
            using var release = new System.Threading.ManualResetEventSlim();
            var (slow, _) = await ProtocolHelper.RunAsync(() => { release.Wait(); return 1; }, 0.05);
            release.Set();
            var (fast, value) = await ProtocolHelper.RunAsync(() => 7, 60);

            Assert.True(slow);
            Assert.False(fast);
            Assert.Equal(7, value);
        }
    }
}
