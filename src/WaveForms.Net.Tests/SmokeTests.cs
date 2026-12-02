using Xunit;
using Xunit.Abstractions;

namespace WaveForms.Net.Tests
{
    /// <summary>
    /// Checks the generated bindings against the installed WaveForms runtime.
    /// These need WaveForms installed; the enumeration test also reports connected devices.
    /// </summary>
    [Trait("Category", "Hardware")]
    public class SmokeTests
    {
        readonly ITestOutputHelper output;

        public SmokeTests(ITestOutputHelper output) => this.output = output;

        [Fact]
        public void GetVersion_ReturnsVersionString()
        {
            var version = WaveFormsLibrary.GetVersion();
            output.WriteLine($"dwf version: {version}");
            Assert.Matches(@"^\d+\.\d+", version);
        }

        [Fact]
        public void Enumerate_ListsDevices()
        {
            var devices = DeviceInfo.Enumerate();
            foreach (var device in devices) output.WriteLine(device.ToString());
            Assert.All(devices, device => Assert.False(string.IsNullOrEmpty(device.DeviceName)));
        }
    }
}
