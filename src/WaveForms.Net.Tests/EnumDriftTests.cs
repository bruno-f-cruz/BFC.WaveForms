using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using WaveForms.Net.Interop;
using Xunit;

namespace WaveForms.Net.Tests
{
    /// <summary>
    /// Checks that the hand-written enums match the constants generated from dwf.h, so a regenerated header
    /// that changes or removes a value fails here.
    /// </summary>
    public class EnumDriftTests
    {
        public static IEnumerable<object[]> Mappings() => new[]
        {
            Expand<DeviceType>("devid", ("Unknown", null), ("ElectronicsExplorer", "EExplorer"), ("AnalogDiscovery", "Discovery"),
                ("AnalogDiscovery2", "Discovery2"), ("DigitalDiscovery", "DDiscovery"), ("AnalogDiscoveryPro3X50", "ADP3X50"),
                ("AnalogDiscoveryPro5250", "ADP5250"), ("Dps3340", "DPS3340"), ("AnalogDiscovery3", "Discovery3"),
                ("AnalogDiscoveryPro5470", "ADP5470"), ("AnalogDiscoveryPro5490", "ADP5490"), ("AnalogDiscoveryPro2230", "ADP2230"),
                ("AdsMax", "ADSMax"), ("AnalogDiscoveryPro2440", "ADP2440"), ("AnalogDiscoveryPro2450", "ADP2450")),
            Expand<EnumFilter>("enumfilter", ("Usb", "USB"), ("Axi", "AXI")),
            Expand<InstrumentState>("DwfState"),
            Expand<TriggerSource>("trigsrc"),
            Expand<AcquisitionMode>("acqmode"),
            Expand<AnalogInFilter>("filter"),
            Expand<TriggerType>("trigtype"),
            Expand<TriggerSlope>("DwfTriggerSlope"),
            Expand<TriggerLengthCondition>("triglen"),
            Expand<AnalogCoupling>("DwfAnalogCoupling"),
            Expand<DeviceParameter>("DwfParam", ("DacFrequency", "DACFrequency")),
            Expand<DwfErrorCode>("dwferc", ("None", "NoErc"), ("Unknown", "UnknownError")),
        }.SelectMany(cases => cases);

        [Theory]
        [MemberData(nameof(Mappings))]
        public void EnumValue_MatchesGeneratedConstant(string member, string constant, long value)
        {
            var field = typeof(NativeMethods).GetField(constant, BindingFlags.Public | BindingFlags.Static);
            Assert.True(field != null, $"{member}: constant {constant} no longer exists in dwf.h.");
            Assert.Equal(Convert.ToInt64(field!.GetValue(null)), value);
        }

        // One case per enum member. The constant name is prefix + member name, except for the listed renames;
        // a rename to null skips a member that has no C constant.
        static IEnumerable<object[]> Expand<TEnum>(string prefix, params (string Member, string? Constant)[] renames)
            where TEnum : struct, Enum
        {
            var map = renames.ToDictionary(rename => rename.Member, rename => rename.Constant);
            foreach (TEnum value in Enum.GetValues(typeof(TEnum)))
            {
                var name = value.ToString();
                var suffix = map.TryGetValue(name, out var renamed) ? renamed : name;
                if (suffix == null) continue;
                yield return new object[] { $"{typeof(TEnum).Name}.{name}", prefix + suffix, Convert.ToInt64(value) };
            }
        }
    }
}
