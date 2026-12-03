using System;
using WaveForms.Net.Interop;

namespace WaveForms.Net
{
    /// <summary>SPI master of the digital IO pins. Transfers are full duplex, 8 bits per word, one data line each way.</summary>
    public sealed class SpiMaster
    {
        readonly DwfDevice device;
        readonly int select;

        /// <summary>Configures the SPI engine. Pass a negative <paramref name="miso"/> or <paramref name="mosi"/> to leave it unused.</summary>
        public unsafe SpiMaster(DwfDevice device, int clock, int mosi, int miso, int select, double frequency = 1e6, int mode = 0, bool msbFirst = true)
        {
            this.device = device;
            this.select = select;
            lock (device.SyncRoot)
            {
                var h = device.Handle;
                DwfException.Check(NativeMethods.FDwfDigitalSpiReset(h));
                DwfException.Check(NativeMethods.FDwfDigitalSpiFrequencySet(h, frequency));
                DwfException.Check(NativeMethods.FDwfDigitalSpiClockSet(h, clock));
                if (mosi >= 0) DwfException.Check(NativeMethods.FDwfDigitalSpiDataSet(h, 0, mosi));
                if (miso >= 0) DwfException.Check(NativeMethods.FDwfDigitalSpiDataSet(h, 1, miso));
                DwfException.Check(NativeMethods.FDwfDigitalSpiModeSet(h, mode));
                DwfException.Check(NativeMethods.FDwfDigitalSpiOrderSet(h, msbFirst ? 1 : 0));
                DwfException.Check(NativeMethods.FDwfDigitalSpiSelectSet(h, select, 1));
                DwfException.Check(NativeMethods.FDwfDigitalSpiSelect(h, select, 1));
            }
        }

        /// <summary>Writes <paramref name="tx"/> while reading the same number of bytes, with the select line asserted.</summary>
        public unsafe byte[] Transfer(byte[] tx)
        {
            if (tx == null || tx.Length == 0) return Array.Empty<byte>();
            var rx = new byte[tx.Length];
            lock (device.SyncRoot)
            {
                var h = device.Handle;
                DwfException.Check(NativeMethods.FDwfDigitalSpiSelect(h, select, 0));
                try
                {
                    fixed (byte* t = tx)
                    fixed (byte* r = rx)
                        DwfException.Check(NativeMethods.FDwfDigitalSpiWriteRead(h, 1, 8, t, tx.Length, r, rx.Length));
                }
                finally
                {
                    NativeMethods.FDwfDigitalSpiSelect(h, select, 1);
                }
            }
            return rx;
        }
    }

    /// <summary>I2C master of the digital IO pins.</summary>
    public sealed class I2cMaster
    {
        readonly DwfDevice device;

        /// <summary>Configures the I2C engine. The timeout is in seconds; 0 disables it.</summary>
        public unsafe I2cMaster(DwfDevice device, int scl, int sda, double rate = 100e3, double timeout = 1, bool stretch = true)
        {
            this.device = device;
            lock (device.SyncRoot)
            {
                var h = device.Handle;
                DwfException.Check(NativeMethods.FDwfDigitalI2cReset(h));
                DwfException.Check(NativeMethods.FDwfDigitalI2cStretchSet(h, stretch ? 1 : 0));
                DwfException.Check(NativeMethods.FDwfDigitalI2cRateSet(h, rate));
                DwfException.Check(NativeMethods.FDwfDigitalI2cSclSet(h, scl));
                DwfException.Check(NativeMethods.FDwfDigitalI2cSdaSet(h, sda));
                DwfException.Check(NativeMethods.FDwfDigitalI2cTimeoutSet(h, timeout));
                int free;
                DwfException.Check(NativeMethods.FDwfDigitalI2cClear(h, &free));
                if (free == 0) throw new InvalidOperationException("The I2C bus is not free: SCL or SDA is held low.");
            }
        }

        /// <summary>
        /// Writes <paramref name="tx"/> (may be empty) then reads <paramref name="rxCount"/> bytes from a 7-bit address.
        /// <paramref name="nack"/> is 0 on success; a positive value is the index of the byte that was not acknowledged and a
        /// negative value is a bus error or timeout reported by the device.
        /// </summary>
        public unsafe byte[] Transfer(byte address, byte[] tx, int rxCount, out int nack)
        {
            tx ??= Array.Empty<byte>();
            var rx = new byte[rxCount];
            int n = 0;
            lock (device.SyncRoot)
            {
                var h = device.Handle;
                fixed (byte* t = tx)
                fixed (byte* r = rx)
                    DwfException.Check(NativeMethods.FDwfDigitalI2cWriteRead(h, (byte)(address << 1), t, tx.Length, r, rxCount, &n));
            }
            nack = n;
            return rx;
        }
    }

    /// <summary>UART of the digital IO pins.</summary>
    public sealed class UartPort
    {
        readonly DwfDevice device;

        /// <summary>Configures the UART engine. Parity: 0 none, 1 odd, 2 even, 3 mark, 4 space. Pass a negative pin to leave it unused.</summary>
        public unsafe UartPort(DwfDevice device, int tx, int rx, double baud = 9600, int bits = 8, int parity = 0, double stopBits = 1)
        {
            this.device = device;
            lock (device.SyncRoot)
            {
                var h = device.Handle;
                DwfException.Check(NativeMethods.FDwfDigitalUartReset(h));
                DwfException.Check(NativeMethods.FDwfDigitalUartRateSet(h, baud));
                DwfException.Check(NativeMethods.FDwfDigitalUartBitsSet(h, bits));
                DwfException.Check(NativeMethods.FDwfDigitalUartParitySet(h, parity));
                DwfException.Check(NativeMethods.FDwfDigitalUartStopSet(h, stopBits));
                if (tx >= 0) DwfException.Check(NativeMethods.FDwfDigitalUartTxSet(h, tx));
                if (rx >= 0)
                {
                    DwfException.Check(NativeMethods.FDwfDigitalUartRxSet(h, rx));
                    // The first call initializes the receiver.
                    int count, par;
                    sbyte dummy;
                    DwfException.Check(NativeMethods.FDwfDigitalUartRx(h, &dummy, 0, &count, &par));
                }
            }
        }

        /// <summary>Transmits the bytes.</summary>
        public unsafe void Send(byte[] data)
        {
            if (data == null || data.Length == 0) return;
            lock (device.SyncRoot)
                fixed (byte* d = data)
                    DwfException.Check(NativeMethods.FDwfDigitalUartTx(device.Handle, (sbyte*)d, data.Length));
        }

        /// <summary>Returns the bytes received since the last call, up to <paramref name="max"/>. Empty when nothing arrived.</summary>
        public unsafe byte[] Receive(int max = 4096)
        {
            var buffer = new byte[max];
            int count, parity;
            lock (device.SyncRoot)
                fixed (byte* b = buffer)
                    DwfException.Check(NativeMethods.FDwfDigitalUartRx(device.Handle, (sbyte*)b, max, &count, &parity));
            if (count <= 0) return Array.Empty<byte>();
            Array.Resize(ref buffer, count);
            return buffer;
        }
    }

    /// <summary>A CAN frame.</summary>
    public struct CanMessage
    {
        /// <summary>The identifier.</summary>
        public int Id;
        /// <summary>Whether the identifier is 29 bits.</summary>
        public bool Extended;
        /// <summary>Whether this is a remote transmission request.</summary>
        public bool Remote;
        /// <summary>The data length code.</summary>
        public int Dlc;
        /// <summary>The data bytes.</summary>
        public byte[] Data;
        /// <summary>The device reception status; 0 means a valid frame.</summary>
        public int Status;
    }

    /// <summary>CAN bus of the digital IO pins.</summary>
    public sealed class CanBus
    {
        readonly DwfDevice device;

        /// <summary>Configures the CAN engine.</summary>
        public unsafe CanBus(DwfDevice device, int tx, int rx, double rate = 1e6, bool polarityHigh = false)
        {
            this.device = device;
            lock (device.SyncRoot)
            {
                var h = device.Handle;
                DwfException.Check(NativeMethods.FDwfDigitalCanReset(h));
                DwfException.Check(NativeMethods.FDwfDigitalCanRateSet(h, rate));
                DwfException.Check(NativeMethods.FDwfDigitalCanPolaritySet(h, polarityHigh ? 1 : 0));
                if (tx >= 0) DwfException.Check(NativeMethods.FDwfDigitalCanTxSet(h, tx));
                if (rx >= 0)
                {
                    DwfException.Check(NativeMethods.FDwfDigitalCanRxSet(h, rx));
                    int id, ext, rem, dlc, status;
                    byte dummy;
                    DwfException.Check(NativeMethods.FDwfDigitalCanRx(h, &id, &ext, &rem, &dlc, &dummy, 0, &status));
                }
            }
        }

        /// <summary>Transmits a frame.</summary>
        public unsafe void Send(CanMessage message)
        {
            var data = message.Data ?? new byte[8];
            lock (device.SyncRoot)
                fixed (byte* d = data)
                    DwfException.Check(NativeMethods.FDwfDigitalCanTx(device.Handle, message.Id, message.Extended ? 1 : 0, message.Remote ? 1 : 0, message.Dlc, d));
        }

        /// <summary>Tries to read a received frame.</summary>
        public unsafe bool TryReceive(out CanMessage message)
        {
            var data = new byte[8];
            int id, ext, rem, dlc, status;
            lock (device.SyncRoot)
                fixed (byte* d = data)
                    DwfException.Check(NativeMethods.FDwfDigitalCanRx(device.Handle, &id, &ext, &rem, &dlc, d, data.Length, &status));
            if (status == 0)
            {
                message = default;
                return false;
            }
            message = new CanMessage { Id = id, Extended = ext != 0, Remote = rem != 0, Dlc = dlc, Data = data, Status = status };
            return true;
        }
    }
}
