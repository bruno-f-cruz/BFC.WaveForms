using System;
using WaveForms.Net.Interop;

namespace WaveForms.Net
{
    /// <summary>
    /// The DigitalIn (logic analyzer) instrument of a WaveForms device.
    /// </summary>
    /// <remarks>
    /// Like <see cref="AnalogIn"/>: change settings, call <see cref="Configure"/> with <c>start</c> set, then poll
    /// <see cref="GetStatus"/> and read the data returned by the last status call. Hold
    /// <see cref="DwfDevice.SyncRoot"/> around status and read pairs when several threads use the device.
    /// </remarks>
    public sealed class DigitalIn
    {
        DigitalIn(DwfDevice device, int pinCount, double clockFrequency, uint maxDivider, int maxBufferSize)
        {
            Device = device;
            PinCount = pinCount;
            InternalClockFrequency = clockFrequency;
            MaxDivider = maxDivider;
            MaxBufferSize = maxBufferSize;
        }

        internal static unsafe DigitalIn? TryCreate(DwfDevice device)
        {
            int bits;
            if (NativeMethods.FDwfDigitalInBitsInfo(device.Handle, &bits) == 0 || bits <= 0) return null;
            double clock = 0;
            uint maxDivider = 1;
            int maxBuffer = 0;
            NativeMethods.FDwfDigitalInInternalClockInfo(device.Handle, &clock);
            NativeMethods.FDwfDigitalInDividerInfo(device.Handle, &maxDivider);
            NativeMethods.FDwfDigitalInBufferSizeInfo(device.Handle, &maxBuffer);
            return new DigitalIn(device, bits, clock, maxDivider, maxBuffer);
        }

        /// <summary>Gets the device that owns this instrument.</summary>
        public DwfDevice Device { get; }

        internal int Handle => Device.Handle;

        /// <summary>Gets the object used to serialize calls to the device (same as <see cref="DwfDevice.SyncRoot"/>).</summary>
        public object SyncRoot => Device.SyncRoot;

        /// <summary>Gets the number of digital pins the instrument can sample (bit N is DIO N).</summary>
        public int PinCount { get; }

        /// <summary>Gets the frequency in Hz of the internal clock; the sample frequency is this divided by an integer.</summary>
        public double InternalClockFrequency { get; }

        /// <summary>Gets the largest clock divider.</summary>
        public uint MaxDivider { get; }

        /// <summary>Gets the largest buffer size in samples.</summary>
        public int MaxBufferSize { get; }

        /// <summary>
        /// Gets or sets the sample frequency in Hz. The device uses the internal clock divided by an integer, so the
        /// value read back is the nearest frequency the device can produce.
        /// </summary>
        public unsafe double Frequency
        {
            get
            {
                uint divider;
                lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInDividerGet(Handle, &divider));
                return InternalClockFrequency / Math.Max(1u, divider);
            }
            set
            {
                if (value <= 0) throw new ArgumentOutOfRangeException(nameof(value), "The frequency must be positive.");
                var divider = Math.Round(InternalClockFrequency / value);
                var clamped = (uint)Math.Max(1, Math.Min(MaxDivider, divider));
                lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInDividerSet(Handle, clamped));
            }
        }

        /// <summary>Gets or sets the number of bits stored per sample: 8, 16 or 32.</summary>
        public unsafe int SampleBits
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInSampleFormatGet(Handle, &value)); return value; }
            set
            {
                if (value != 8 && value != 16 && value != 32) throw new ArgumentOutOfRangeException(nameof(value), "Samples are 8, 16 or 32 bits.");
                lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInSampleFormatSet(Handle, value));
            }
        }

        /// <summary>Gets the number of bytes stored per sample.</summary>
        public int BytesPerSample => SampleBits / 8;

        /// <summary>Gets the narrowest sample width, in bits, that holds <paramref name="pinCount"/> pins.</summary>
        public static int SampleBitsFor(int pinCount) => pinCount <= 8 ? 8 : pinCount <= 16 ? 16 : 32;

        /// <summary>Gets or sets the buffer size in samples, used by the single mode.</summary>
        public unsafe int BufferSize
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInBufferSizeGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInBufferSizeSet(Handle, value)); }
        }

        /// <summary>Gets or sets the acquisition mode.</summary>
        public unsafe AcquisitionMode AcquisitionMode
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInAcquisitionModeGet(Handle, &value)); return (AcquisitionMode)value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInAcquisitionModeSet(Handle, (int)value)); }
        }

        /// <summary>Gets or sets the trigger source.</summary>
        public unsafe TriggerSource TriggerSource
        {
            get { byte value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInTriggerSourceGet(Handle, &value)); return (TriggerSource)value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInTriggerSourceSet(Handle, (byte)value)); }
        }

        /// <summary>
        /// Sets the pin pattern watched by the trigger detector (<see cref="TriggerSource.DetectorDigitalIn"/>). Each
        /// mask has bit N for pin DIO N, and the detector fires when all selected conditions are met.
        /// </summary>
        /// <param name="low">Pins that must be low.</param>
        /// <param name="high">Pins that must be high.</param>
        /// <param name="rising">Pins that must have a rising edge.</param>
        /// <param name="falling">Pins that must have a falling edge.</param>
        public void SetTriggerPattern(uint low, uint high, uint rising, uint falling)
        {
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInTriggerSet(Handle, low, high, rising, falling));
        }

        /// <summary>Gets or sets the number of samples to keep after the trigger (single mode).</summary>
        public unsafe uint TriggerPosition
        {
            get { uint value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInTriggerPositionGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInTriggerPositionSet(Handle, value)); }
        }

        /// <summary>Gets or sets the number of samples to keep before the trigger.</summary>
        public unsafe uint TriggerPrefill
        {
            get { uint value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInTriggerPrefillGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInTriggerPrefillSet(Handle, value)); }
        }

        /// <summary>Gets or sets the auto trigger timeout in seconds; 0 waits indefinitely.</summary>
        public unsafe double TriggerAutoTimeout
        {
            get { double value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInTriggerAutoTimeoutGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInTriggerAutoTimeoutSet(Handle, value)); }
        }

        /// <summary>Resets all DigitalIn settings to their defaults.</summary>
        public void Reset()
        {
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInReset(Handle));
        }

        /// <summary>Applies the settings and optionally starts or stops the acquisition.</summary>
        public void Configure(bool reconfigure, bool start)
        {
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInConfigure(Handle, reconfigure ? 1 : 0, start ? 1 : 0));
        }

        /// <summary>Applies the settings and starts the acquisition.</summary>
        public void Start() => Configure(reconfigure: true, start: true);

        /// <summary>Stops the acquisition.</summary>
        public void Stop() => Configure(reconfigure: false, start: false);

        /// <summary>
        /// Reads the instrument state from the device. The other status and read members return information
        /// from the last call to this method.
        /// </summary>
        /// <param name="readData">Whether to also read the acquired data.</param>
        public unsafe InstrumentState GetStatus(bool readData)
        {
            byte state;
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInStatus(Handle, readData ? 1 : 0, &state));
            return (InstrumentState)state;
        }

        /// <summary>Gets the number of valid samples from the last status.</summary>
        public unsafe int SamplesValid
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInStatusSamplesValid(Handle, &value)); return value; }
        }

        /// <summary>Gets the record progress from the last status (record mode).</summary>
        public unsafe RecordStatus GetRecordStatus()
        {
            int available, lost, corrupted;
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInStatusRecord(Handle, &available, &lost, &corrupted));
            return new RecordStatus(available, lost, corrupted);
        }

        /// <summary>
        /// Gets the trigger time of the last acquisition. Newer devices return a device counter; other devices return
        /// host time.
        /// </summary>
        public unsafe bool TryGetTriggerTime(out TriggerTime time)
        {
            uint seconds, ticks, ticksPerSecond;
            int result;
            lock (SyncRoot) result = NativeMethods.FDwfDigitalInStatusTime(Handle, &seconds, &ticks, &ticksPerSecond);
            time = new TriggerTime(seconds, ticks, ticksPerSecond);
            return result != 0;
        }

        /// <summary>
        /// Copies raw sample bytes from the last status into <paramref name="destination"/>: <see cref="BytesPerSample"/>
        /// little-endian bytes per sample, with bit N holding pin DIO N.
        /// </summary>
        /// <param name="destination">The buffer to fill; its length is a whole number of samples in bytes.</param>
        /// <param name="sampleIndex">The index of the first sample to copy from the status buffer.</param>
        public unsafe void ReadData(Span<byte> destination, int sampleIndex = 0)
        {
            if (destination.IsEmpty) return;
            fixed (byte* data = destination)
            {
                lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalInStatusData2(Handle, data, sampleIndex, destination.Length));
            }
        }
    }
}
