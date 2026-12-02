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

        [Fact]
        public void DigitalOperators_RoundTripSettings()
        {
            Assert.Equal(5, RoundTrip(new DigitalOutput { Pin = 5 }).Pin);
            Assert.Equal(0xF0UL, RoundTrip(new DigitalPortOutput { Mask = 0xF0 }).Mask);
            Assert.Equal(250, RoundTrip(new DigitalInput { Frequency = 250 }).Frequency);
            Assert.Equal(8, RoundTrip(new DigitalOutputPanel { PinCount = 8 }).PinCount);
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
        public void DigitalState_DecodesPins()
        {
            var state = new DigitalState(0b1010, 4);
            Assert.Equal(new[] { false, true, false, true }, state.Pins);
        }

        [Fact]
        public void DigitalOutputPanel_EmitsSetValues()
        {
            var panel = new DigitalOutputPanel { InitialValue = 1 };
            var values = new System.Collections.Generic.List<ulong>();
            using (panel.Generate().Subscribe(values.Add))
            {
                panel.SetValue(3);
            }
            Assert.Equal(new ulong[] { 1, 3 }, values);
        }

        public static TheoryData<string> SampleWorkflows()
        {
            var data = new TheoryData<string>();
            foreach (var path in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "samples"), "*.bonsai"))
            {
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
