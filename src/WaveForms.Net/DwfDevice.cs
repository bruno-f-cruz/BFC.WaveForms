using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using WaveForms.Net.Interop;

namespace WaveForms.Net
{
    /// <summary>
    /// Represents an opened WaveForms device and its instruments.
    /// </summary>
    /// <remarks>
    /// All members are thread-safe: calls on one device are serialized through <see cref="SyncRoot"/>. Several
    /// devices can be opened at the same time, each with its own <see cref="DwfDevice"/>. Instruments that the
    /// device does not have are <see langword="null"/>.
    /// </remarks>
    public sealed class DwfDevice : IDisposable
    {
        internal static readonly object EnumerationLock = new();
        readonly DeviceHandle handle;

        DwfDevice(DeviceHandle handle, DeviceInfo info)
        {
            this.handle = handle;
            Info = info;
            AnalogIn = AnalogIn.TryCreate(this);
            DigitalIO = DigitalIO.TryCreate(this);
            DigitalIn = DigitalIn.TryCreate(this);
            AnalogOut = AnalogOut.TryCreate(this);
            DigitalOut = DigitalOut.TryCreate(this);
        }

        /// <summary>Gets the object used to serialize calls to this device.</summary>
        public object SyncRoot { get; } = new();

        /// <summary>Gets the enumeration information of the device.</summary>
        public DeviceInfo Info { get; }

        /// <summary>Gets the AnalogIn (oscilloscope) instrument, or <see langword="null"/> if the device has none.</summary>
        public AnalogIn? AnalogIn { get; }

        /// <summary>Gets the static digital IO instrument, or <see langword="null"/> if the device has none.</summary>
        public DigitalIO? DigitalIO { get; }

        /// <summary>Gets the DigitalIn (logic analyzer) instrument, or <see langword="null"/> if the device has none.</summary>
        public DigitalIn? DigitalIn { get; }

        /// <summary>Gets the AnalogOut (function generator) instrument, or <see langword="null"/> if the device has none.</summary>
        public AnalogOut? AnalogOut { get; }

        /// <summary>Gets the DigitalOut (pattern generator) instrument, or <see langword="null"/> if the device has none.</summary>
        public DigitalOut? DigitalOut { get; }

        /// <summary>Gets whether the device has been closed.</summary>
        public bool IsClosed => handle.IsClosed;

        internal int Handle
        {
            get
            {
                if (handle.IsClosed) throw new ObjectDisposedException(nameof(DwfDevice));
                return (int)handle.DangerousGetHandle();
            }
        }

        /// <summary>Opens the device with the specified serial number.</summary>
        /// <param name="serialNumber">The serial number, or <see langword="null"/> or empty for the first available device.</param>
        /// <param name="configuration">The device configuration index, or <see langword="null"/> for the default.</param>
        /// <exception cref="InvalidOperationException">No matching device is connected or available.</exception>
        public static DwfDevice Open(string? serialNumber = null, int? configuration = null)
        {
            WaveFormsRuntime.EnsureLoaded();
            lock (EnumerationLock)
            {
                var devices = DeviceInfo.EnumerateCore(EnumFilter.All);
                DeviceInfo? info;
                if (string.IsNullOrEmpty(serialNumber))
                {
                    info = devices.FirstOrDefault(device => !device.IsOpened)
                        ?? throw new InvalidOperationException(devices.Count == 0
                            ? "No WaveForms device is connected."
                            : "All connected WaveForms devices are already in use.");
                }
                else
                {
                    info = devices.FirstOrDefault(device => string.Equals(device.SerialNumber, serialNumber, StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidOperationException($"No WaveForms device with serial number '{serialNumber}' is connected.");
                }
                return OpenCore(info, configuration);
            }
        }

        /// <summary>Opens the device at the specified index of the last enumeration.</summary>
        /// <param name="deviceIndex">The device index.</param>
        /// <param name="configuration">The device configuration index, or <see langword="null"/> for the default.</param>
        public static DwfDevice OpenByIndex(int deviceIndex, int? configuration = null)
        {
            WaveFormsRuntime.EnsureLoaded();
            lock (EnumerationLock)
            {
                var devices = DeviceInfo.EnumerateCore(EnumFilter.All);
                if (deviceIndex < 0 || deviceIndex >= devices.Count)
                    throw new ArgumentOutOfRangeException(nameof(deviceIndex), $"Only {devices.Count} WaveForms device(s) are connected.");
                return OpenCore(devices[deviceIndex], configuration);
            }
        }

        static unsafe DwfDevice OpenCore(DeviceInfo info, int? configuration)
        {
            int hdwf;
            DwfException.Check(configuration.HasValue
                ? NativeMethods.FDwfDeviceConfigOpen(info.Index, configuration.Value, &hdwf)
                : NativeMethods.FDwfDeviceOpen(info.Index, &hdwf));
            var deviceHandle = new DeviceHandle(hdwf);
            try { return new DwfDevice(deviceHandle, info with { IsOpened = true }); }
            catch { deviceHandle.Dispose(); throw; }
        }

        /// <summary>
        /// Gets or sets whether settings are sent to the device as soon as they change. When disabled, call the
        /// instrument's Configure method to apply them.
        /// </summary>
        public unsafe bool AutoConfigure
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDeviceAutoConfigureGet(Handle, &value)); return value != 0; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDeviceAutoConfigureSet(Handle, value ? 1 : 0)); }
        }

        /// <summary>Resets all instruments to their default settings.</summary>
        public void Reset()
        {
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDeviceReset(Handle));
        }

        /// <summary>Gets the sources that can drive the external trigger pins.</summary>
        public unsafe IReadOnlyList<TriggerSource> TriggerSources
        {
            get
            {
                int mask;
                lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDeviceTriggerInfo(Handle, &mask));
                return BitSet.Decode<TriggerSource>(mask);
            }
        }

        /// <summary>Sets the source driving an external trigger pin.</summary>
        public void SetTrigger(int pin, TriggerSource source)
        {
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDeviceTriggerSet(Handle, pin, (byte)source));
        }

        /// <summary>Gets the source driving an external trigger pin.</summary>
        public unsafe TriggerSource GetTrigger(int pin)
        {
            byte source;
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDeviceTriggerGet(Handle, pin, &source));
            return (TriggerSource)source;
        }

        /// <summary>Generates a software trigger, for instruments using <see cref="TriggerSource.PC"/>.</summary>
        public void TriggerPC()
        {
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDeviceTriggerPC(Handle));
        }

        /// <summary>Gets a device parameter.</summary>
        public unsafe int GetParameter(DeviceParameter parameter)
        {
            int value;
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDeviceParamGet(Handle, (int)parameter, &value));
            return value;
        }

        /// <summary>Sets a device parameter.</summary>
        public void SetParameter(DeviceParameter parameter, int value)
        {
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDeviceParamSet(Handle, (int)parameter, value));
        }

        /// <summary>Closes the device.</summary>
        public void Dispose()
        {
            lock (SyncRoot) handle.Dispose();
        }

        /// <inheritdoc/>
        public override string ToString() => Info.ToString();

        sealed class DeviceHandle : SafeHandle
        {
            public DeviceHandle(int hdwf)
                : base(IntPtr.Zero, ownsHandle: true)
            {
                SetHandle((IntPtr)hdwf);
            }

            public override bool IsInvalid => handle == IntPtr.Zero;

            protected override bool ReleaseHandle() => NativeMethods.FDwfDeviceClose((int)handle) != 0;
        }
    }
}
