using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using Bonsai;
using Bonsai.Expressions;
using OpenCV.Net;
using WaveForms.Net;
using Xunit;

namespace BFC.WaveForms.Tests
{
    /// <summary>
    /// Tests that run without WaveForms or a device: workflows must save, load and be edited anywhere.
    /// </summary>
    public class OperatorTests
    {
        static T RoundTrip<T>(T element) where T : class
        {
            var workflow = new WorkflowBuilder();
            workflow.Workflow.Add(new CombinatorBuilder { Combinator = element });
            var text = new StringBuilder();
            using (var writer = XmlWriter.Create(text, new XmlWriterSettings { Indent = true }))
            {
                WorkflowBuilder.Serializer.Serialize(writer, workflow);
            }
            using var reader = XmlReader.Create(new StringReader(text.ToString()));
            var loaded = (WorkflowBuilder)WorkflowBuilder.Serializer.Deserialize(reader)!;
            var builder = (CombinatorBuilder)loaded.Workflow.Single().Value;
            return (T)builder.Combinator;
        }

        [Fact]
        public void AnalogInput_RoundTripsSettings()
        {
            var source = new AnalogInput
            {
                SerialNumber = "SN:210321ABCDEF",
                Mode = AnalogInputMode.Triggered,
                Frequency = 1e6,
                BufferLength = 8192,
                SampleFormat = SampleFormat.Raw,
                TriggerSource = TriggerSource.DetectorAnalogIn,
                TriggerLevel = 0.5,
                TriggerCondition = TriggerSlope.Fall,
            };
            source.Channels.Clear();
            source.Channels.Add(new AnalogInputChannel { Channel = 0, Range = 50 });
            source.Channels.Add(new AnalogInputChannel { Channel = 1, Range = 5, Offset = 1, Filter = AnalogInFilter.Average });

            var loaded = RoundTrip(source);

            Assert.Equal(source.SerialNumber, loaded.SerialNumber);
            Assert.Equal(AnalogInputMode.Triggered, loaded.Mode);
            Assert.Equal(1e6, loaded.Frequency);
            Assert.Equal(8192, loaded.BufferLength);
            Assert.Equal(SampleFormat.Raw, loaded.SampleFormat);
            Assert.Equal(TriggerSource.DetectorAnalogIn, loaded.TriggerSource);
            Assert.Equal(TriggerSlope.Fall, loaded.TriggerCondition);
            Assert.Equal(2, loaded.Channels.Count);
            Assert.Equal(AnalogInFilter.Average, loaded.Channels[1].Filter);
            Assert.Null(loaded.Channels[0].Filter);
        }

#if NETFRAMEWORK
        [Fact]
        public void OscilloscopeVisualizer_RoundTripsSettings()
        {
            var scope = new OscilloscopeVisualizer
            {
                TimePerDivision = 2e-4,
                TriggerMode = OscilloscopeTriggerMode.Normal,
                TriggerType = OscilloscopeTriggerType.Software,
                TriggerChannel = 1,
                TriggerSlope = OscilloscopeTriggerSlope.Either,
                TriggerLevel = 0.25,
                TriggerPosition = 0.3,
                Stacked = true,
                Cursors = true,
            };
            scope.Channels.Add(new OscilloscopeChannel { Enabled = false, VoltsPerDivision = 0.5, Offset = 1 });

            var loaded = RoundTrip(scope);

            Assert.Equal(2e-4, loaded.TimePerDivision);
            Assert.Equal(OscilloscopeTriggerMode.Normal, loaded.TriggerMode);
            Assert.Equal(OscilloscopeTriggerType.Software, loaded.TriggerType);
            Assert.Equal(1, loaded.TriggerChannel);
            Assert.Equal(OscilloscopeTriggerSlope.Either, loaded.TriggerSlope);
            Assert.Equal(0.25, loaded.TriggerLevel);
            Assert.Equal(0.3, loaded.TriggerPosition);
            Assert.True(loaded.Stacked);
            Assert.True(loaded.Cursors);
            var channel = Assert.Single(loaded.Channels);
            Assert.False(channel.Enabled);
            Assert.Equal(0.5, channel.VoltsPerDivision);
            Assert.Equal(1, channel.Offset);
        }
#endif

        [Fact]
        public void DigitalOperators_RoundTripSettings()
        {
            Assert.Equal("SN:210321ABCDEF", RoundTrip(new DigitalOutput { SerialNumber = "SN:210321ABCDEF" }).SerialNumber);

            var input = RoundTrip(new DigitalInput
            {
                Mode = DigitalInputMode.Triggered,
                Frequency = 250000,
                BufferLength = 4096,
                TriggerSource = TriggerSource.DetectorDigitalIn,
                TriggerRising = 0x1,
                TriggerLow = 0x6,
                PreTriggerSamples = 100,
            });
            Assert.Equal(DigitalInputMode.Triggered, input.Mode);
            Assert.Equal(250000, input.Frequency);
            Assert.Equal(4096, input.BufferLength);
            Assert.Equal(TriggerSource.DetectorDigitalIn, input.TriggerSource);
            Assert.Equal(0x1u, input.TriggerRising);
            Assert.Equal(0x6u, input.TriggerLow);
            Assert.Equal(100, input.PreTriggerSamples);
        }

        [Fact]
        public void SerialNumberConverter_NeverThrows()
        {
            var property = TypeDescriptor.GetProperties(typeof(AnalogInput))[nameof(AnalogInput.SerialNumber)]!;
            Assert.IsType<SerialNumberConverter>(property.Converter);
            Assert.NotNull(property.Converter.GetStandardValues());
        }

        [Fact]
        public void MatFrameAllocator_ExposesEachRow()
        {
            var allocator = new MatFrameAllocator<double>(Depth.F64);
            using var mat = allocator.Allocate(3, 5);
            for (int row = 0; row < 3; row++)
            {
                var span = allocator.GetChannel(mat, row);
                Assert.Equal(5, span.Length);
                for (int i = 0; i < span.Length; i++) span[i] = row * 10 + i;
            }
            Assert.Equal(0.0, mat.GetReal(0, 0));
            Assert.Equal(14.0, mat.GetReal(1, 4));
            Assert.Equal(22.0, mat.GetReal(2, 2));
        }

        [Fact]
        public void DigitalOutput_DemultiplexesInteger()
        {
            Assert.Equal(0b1010UL, DigitalOutput.ToMask(0b1010));
            Assert.Equal(0xFFFFFFFFUL, DigitalOutput.ToMask(-1));
        }

        [Fact]
        public void DigitalOutput_ConvertsMatrixOfPins()
        {
            using var row = new Mat(1, 4, Depth.U8, 1);
            using var column = new Mat(4, 1, Depth.F64, 1);
            var pattern = new[] { 1, 0, 1, 1 };
            for (int i = 0; i < 4; i++)
            {
                row.SetReal(0, i, pattern[i]);
                column.SetReal(i, 0, pattern[i] * 0.5);
            }
            Assert.Equal(0b1101UL, DigitalOutput.ToMask(row, 4));
            Assert.Equal(0b1101UL, DigitalOutput.ToMask(column, 4));
        }

        [Fact]
        public void DigitalOutput_RejectsMatrixWithWrongPinCount()
        {
            using var mat = new Mat(1, 3, Depth.U8, 1);
            Assert.Throws<ArgumentException>(() => DigitalOutput.ToMask(mat, 16));
        }

        public static TheoryData<string> SampleWorkflows()
        {
            var data = new TheoryData<string>();
            foreach (var path in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "samples"), "*.bonsai"))
            {
#if !NETFRAMEWORK
                // The oscilloscope lives in BFC.WaveForms.Design, which only targets .NET Framework.
                if (File.ReadAllText(path).Contains("BFC.WaveForms.Design")) continue;
#endif
                data.Add(Path.GetFileName(path));
            }
            return data;
        }

        [Theory]
        [MemberData(nameof(SampleWorkflows))]
        public void SampleWorkflow_LoadsWithoutDevice(string fileName)
        {
            using var reader = XmlReader.Create(Path.Combine(AppContext.BaseDirectory, "samples", fileName));
            var workflow = (WorkflowBuilder)WorkflowBuilder.Serializer.Deserialize(reader)!;
            Assert.Contains(workflow.Workflow, node => ExpressionBuilder.GetWorkflowElement(node.Value)?.GetType().Namespace == "BFC.WaveForms");
        }
    }
}
