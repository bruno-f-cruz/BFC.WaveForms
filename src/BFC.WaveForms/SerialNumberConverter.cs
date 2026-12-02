using System;
using System.ComponentModel;
using System.Linq;
using WaveForms.Net;

namespace BFC.WaveForms
{
    /// <summary>
    /// Lists the serial numbers of connected devices in the property grid. Shows an empty list, instead of failing,
    /// when WaveForms is not installed, so workflows can be edited on any machine.
    /// </summary>
    public class SerialNumberConverter : StringConverter
    {
        /// <inheritdoc/>
        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;

        /// <inheritdoc/>
        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        {
            try
            {
                if (!WaveFormsRuntime.IsAvailable) return new StandardValuesCollection(Array.Empty<string>());
                return new StandardValuesCollection(DeviceInfo.Enumerate().Select(device => device.SerialNumber).ToArray());
            }
            catch (Exception)
            {
                return new StandardValuesCollection(Array.Empty<string>());
            }
        }
    }
}
