using System;
using System.Collections.Generic;
using System.Linq;
using WaveForms.Net;

namespace BFC.WaveForms
{
    /// <summary>
    /// Shares opened devices between operators. Operators with the same serial number use the same
    /// <see cref="DwfDevice"/>; the device is closed when the last operator releases it.
    /// </summary>
    public static class DeviceManager
    {
        static readonly object syncRoot = new();
        static readonly Dictionary<string, Entry> devices = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Reserves a device. An empty serial number selects a device already opened by another operator, or else
        /// the first available device.
        /// </summary>
        public static DeviceReservation Reserve(string? serialNumber)
        {
            lock (syncRoot)
            {
                Entry? entry;
                if (string.IsNullOrEmpty(serialNumber))
                {
                    entry = devices.Values.FirstOrDefault();
                }
                else
                {
                    devices.TryGetValue(serialNumber!, out entry);
                }

                if (entry == null)
                {
                    var device = DwfDevice.Open(serialNumber);
                    entry = new Entry(device);
                    devices.Add(device.Info.SerialNumber, entry);
                }

                entry.References++;
                return new DeviceReservation(entry.Device, () => Release(entry));
            }
        }

        static void Release(Entry entry)
        {
            lock (syncRoot)
            {
                if (--entry.References > 0) return;
                devices.Remove(entry.Device.Info.SerialNumber);
                entry.Device.Dispose();
            }
        }

        sealed class Entry
        {
            public Entry(DwfDevice device) => Device = device;

            public DwfDevice Device { get; }

            public int References { get; set; }
        }
    }

    /// <summary>A reservation of a shared device. Dispose it to release the device.</summary>
    public sealed class DeviceReservation : IDisposable
    {
        Action? release;

        internal DeviceReservation(DwfDevice device, Action release)
        {
            Device = device;
            this.release = release;
        }

        /// <summary>Gets the reserved device.</summary>
        public DwfDevice Device { get; }

        /// <summary>Releases the device.</summary>
        public void Dispose()
        {
            var action = release;
            release = null;
            action?.Invoke();
        }
    }
}
