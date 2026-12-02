using Xunit;
using Xunit.Abstractions;

namespace WaveForms.Net.Tests
{
    /// <summary>
    /// Checks the generated bindings against the installed WaveForms runtime (skipped when it is not installed).
    /// </summary>
    [Trait("Category", "Runtime")]
    public class SmokeTests
    {
        readonly ITestOutputHelper output;

        public SmokeTests(ITestOutputHelper output) => this.output = output;

        [SkippableFact]
        public void Version_IsSupported()
        {
            Skip.IfNot(WaveFormsRuntime.IsAvailable, "WaveForms is not installed.");
            output.WriteLine($"dwf version: {WaveFormsRuntime.Version}");
            Assert.StartsWith($"{WaveFormsRuntime.SupportedMajorVersion}.", WaveFormsRuntime.Version);
        }

        [SkippableFact]
        public void Enumerate_ListsDevices()
        {
            Skip.IfNot(WaveFormsRuntime.IsAvailable, "WaveForms is not installed.");
            var devices = DeviceInfo.Enumerate();
            output.WriteLine($"{devices.Count} device(s)");
            foreach (var device in devices) output.WriteLine(device.ToString());
            Assert.All(devices, device => Assert.False(string.IsNullOrEmpty(device.DeviceName)));
        }
    }
}
