using System.Collections.Generic;
using WaveForms.Net.Interop;

namespace WaveForms.Net
{
    /// <summary>
    /// Describes a WaveForms device found during enumeration.
    /// </summary>
    /// <param name="Index">The enumeration index, valid until the next enumeration.</param>
    /// <param name="DeviceName">The device name, for instance "Analog Discovery 2".</param>
    /// <param name="UserName">The user-assigned name.</param>
    /// <param name="SerialNumber">The device serial number.</param>
    /// <param name="DeviceType">The device type.</param>
    /// <param name="DeviceRevision">The device revision (DEVVER).</param>
    /// <param name="IsOpened">Whether the device is already opened, by this or another process.</param>
    public sealed record DeviceInfo(
        int Index,
        string DeviceName,
        string UserName,
        string SerialNumber,
        DeviceType DeviceType,
        int DeviceRevision,
        bool IsOpened)
    {
        /// <summary>Enumerates the connected WaveForms devices.</summary>
        /// <param name="filter">The kinds of devices to enumerate.</param>
        public static IReadOnlyList<DeviceInfo> Enumerate(EnumFilter filter = EnumFilter.All)
        {
            WaveFormsRuntime.EnsureLoaded();
            lock (DwfDevice.EnumerationLock)
            {
                return EnumerateCore(filter);
            }
        }

        internal static unsafe IReadOnlyList<DeviceInfo> EnumerateCore(EnumFilter filter)
        {
            int count;
            DwfException.Check(NativeMethods.FDwfEnum((int)filter, &count));
            var devices = new List<DeviceInfo>(count);
            sbyte* buffer = stackalloc sbyte[32];
            for (int i = 0; i < count; i++)
            {
                int id, revision, opened;
                DwfException.Check(NativeMethods.FDwfEnumDeviceType(i, &id, &revision));
                DwfException.Check(NativeMethods.FDwfEnumDeviceIsOpened(i, &opened));
                DwfException.Check(NativeMethods.FDwfEnumDeviceName(i, buffer));
                var deviceName = NativeString.Read(buffer, 32);
                DwfException.Check(NativeMethods.FDwfEnumUserName(i, buffer));
                var userName = NativeString.Read(buffer, 32);
                DwfException.Check(NativeMethods.FDwfEnumSN(i, buffer));
                var serialNumber = NativeString.Read(buffer, 32);
                devices.Add(new DeviceInfo(i, deviceName, userName, serialNumber, (DeviceType)id, revision, opened != 0));
            }
            return devices;
        }

        /// <inheritdoc/>
        public override string ToString() => $"{DeviceName} ({SerialNumber})";
    }
}
