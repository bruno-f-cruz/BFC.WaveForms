using System;
using System.Linq;
using System.Threading;
using WaveForms.Net.Interop;
using Xunit;
using Xunit.Abstractions;

namespace WaveForms.Net.Tests
{
    /// <summary>
    /// Tests that need a connected device (skipped otherwise). Assertions use the capabilities the device reports,
    /// so they apply to any device with the instruments under test.
    /// </summary>
    /// <remarks>
    /// Wiring for the loopback tests on an Analog Discovery 2/3: W1 to 1+, 1- to GND, and DIO 0 to DIO 1.
    /// Set the WAVEFORMS_LOOPBACK environment variable to 1 to run them.
    /// </remarks>
    [Trait("Category", "Hardware")]
    [Collection("Hardware")]
    public class HardwareTests
    {
        readonly ITestOutputHelper output;

        public HardwareTests(ITestOutputHelper output) => this.output = output;

        static DwfDevice OpenOrSkip()
        {
            Skip.IfNot(WaveFormsRuntime.IsAvailable, "WaveForms is not installed.");
            Skip.If(DeviceInfo.Enumerate().All(device => device.IsOpened), "No available WaveForms device.");
            return DwfDevice.Open();
        }

        static bool LoopbackWired => Environment.GetEnvironmentVariable("WAVEFORMS_LOOPBACK") == "1";

        [SkippableFact]
        public void Open_ReportsCapabilities()
        {
            using var device = OpenOrSkip();
            output.WriteLine(device.ToString());
            Skip.If(device.AnalogIn == null, "Device has no AnalogIn.");
            var caps = device.AnalogIn!.Capabilities;
            output.WriteLine($"channels {caps.ChannelCount}, {caps.AdcBits} bits, frequency {caps.Frequency}, buffer {caps.BufferSize}");
            output.WriteLine($"ranges [{string.Join(", ", caps.RangeSteps)}], filters [{string.Join(", ", caps.Filters)}], modes [{string.Join(", ", caps.AcquisitionModes)}]");
            Assert.True(caps.ChannelCount > 0);
            Assert.True(caps.Frequency.Maximum > 0);
            Assert.Contains(AcquisitionMode.Single, caps.AcquisitionModes);
        }

        [SkippableFact]
        public void Open_TwiceBySerialNumber_Fails()
        {
            using var device = OpenOrSkip();
            Assert.ThrowsAny<Exception>(() => DwfDevice.Open(device.Info.SerialNumber).Dispose());
        }

        [SkippableFact]
        public void AnalogIn_SingleAcquisition_ReturnsBuffer()
        {
            using var device = OpenOrSkip();
            var analogIn = device.AnalogIn;
            Skip.If(analogIn == null, "Device has no AnalogIn.");
            analogIn!.Frequency = 1e6;
            analogIn.BufferSize = 4096;
            analogIn.AcquisitionMode = AcquisitionMode.Single;
            analogIn.Trigger.Source = TriggerSource.None;
            var reader = new AnalogInReader<double[][], double>(analogIn, new[] { 0 }, 0, ArrayFrameAllocator.Instance);
            reader.Start();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            Assert.True(reader.TryRead(out var frame, out var info, timeout.Token));
            reader.Stop();
            output.WriteLine($"{info.SampleCount} samples, mean {frame[0].Average():F3} V");
            Assert.Equal(4096, info.SampleCount);
            Assert.All(frame[0], sample => Assert.True(Math.Abs(sample) <= analogIn.Capabilities.Range.Maximum));
        }

        [SkippableFact]
        public void AnalogIn_Record_StreamsContiguousFrames()
        {
            using var device = OpenOrSkip();
            var analogIn = device.AnalogIn;
            Skip.If(analogIn == null, "Device has no AnalogIn.");
            analogIn!.Frequency = 100e3;
            analogIn.AcquisitionMode = AcquisitionMode.Record;
            analogIn.RecordLength = 0;
            analogIn.Trigger.Source = TriggerSource.None;
            var channels = Enumerable.Range(0, analogIn.Channels.Count).ToArray();
            var reader = new AnalogInReader<double[][], double>(analogIn, channels, 1000, ArrayFrameAllocator.Instance);
            reader.Start();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            long expectedIndex = 0;
            for (int i = 0; i < 20; i++)
            {
                Assert.True(reader.TryRead(out var frame, out var info, timeout.Token));
                Assert.Equal(channels.Length, frame.Length);
                Assert.Equal(1000, info.SampleCount);
                Assert.Equal(expectedIndex + info.Lost, info.SampleIndex);
                expectedIndex = info.SampleIndex + info.SampleCount;
                if (info.Lost > 0 || info.Corrupted > 0) output.WriteLine($"frame {i}: lost {info.Lost}, corrupted {info.Corrupted}");
            }
            reader.Stop();
        }

        [SkippableFact]
        public void DigitalIO_ReportsPins()
        {
            using var device = OpenOrSkip();
            var dio = device.DigitalIO;
            Skip.If(dio == null, "Device has no DigitalIO.");
            output.WriteLine($"{dio!.PinCount} pins, output enable mask 0x{dio.OutputEnableMask:X}, input mask 0x{dio.InputMask:X}");
            Assert.True(dio.PinCount > 0);
            dio.ReadInputs();
        }

        [SkippableFact]
        public void DigitalIO_Loopback_ReadsWrittenValue()
        {
            Skip.IfNot(LoopbackWired, "Set WAVEFORMS_LOOPBACK=1 with DIO 0 wired to DIO 1.");
            using var device = OpenOrSkip();
            var dio = device.DigitalIO;
            Skip.If(dio == null, "Device has no DigitalIO.");
            dio!.Reset();
            dio.SetOutputEnable(1, true);
            foreach (var level in new[] { true, false, true })
            {
                dio.SetOutput(1, level ? 1UL : 0UL);
                Thread.Sleep(10);
                Assert.Equal(level, (dio.ReadInputs() & 2) != 0);
            }
            dio.Reset();
        }

        [SkippableFact]
        public unsafe void AnalogIn_Loopback_MeasuresWavegenLevel()
        {
            Skip.IfNot(LoopbackWired, "Set WAVEFORMS_LOOPBACK=1 with W1 wired to 1+ and 1- to GND.");
            using var device = OpenOrSkip();
            var analogIn = device.AnalogIn;
            Skip.If(analogIn == null, "Device has no AnalogIn.");

            // Drive W1 with a DC level through the raw bindings (AnalogOut has no managed API yet).
            var h = device.Handle;
            const int carrier = NativeMethods.AnalogOutNodeCarrier;
            NativeMethods.FDwfAnalogOutNodeEnableSet(h, 0, carrier, 1);
            NativeMethods.FDwfAnalogOutNodeFunctionSet(h, 0, carrier, NativeMethods.funcDC);
            NativeMethods.FDwfAnalogOutNodeOffsetSet(h, 0, carrier, 1.5);
            NativeMethods.FDwfAnalogOutConfigure(h, 0, 1);
            Thread.Sleep(100);
            try
            {
                analogIn!.Frequency = 1e6;
                analogIn.BufferSize = 1000;
                analogIn.Channels[0].Range = 5;
                analogIn.AcquisitionMode = AcquisitionMode.Single;
                var reader = new AnalogInReader<double[][], double>(analogIn, new[] { 0 }, 0, ArrayFrameAllocator.Instance);
                reader.Start();
                Assert.True(reader.TryRead(out var frame, out _, new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token));
                reader.Stop();
                Assert.InRange(frame[0].Average(), 1.4, 1.6);
            }
            finally
            {
                NativeMethods.FDwfAnalogOutReset(h, -1);
            }
        }
    }
}
