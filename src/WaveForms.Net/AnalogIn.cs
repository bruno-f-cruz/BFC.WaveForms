using System;
using System.Collections.Generic;
using WaveForms.Net.Interop;

namespace WaveForms.Net
{
    /// <summary>
    /// The AnalogIn (oscilloscope) instrument of a WaveForms device.
    /// </summary>
    /// <remarks>
    /// The usual sequence is: change settings, call <see cref="Configure"/> with <c>start</c> set, then poll
    /// <see cref="GetStatus"/> and read the data returned by the last status call. Status and read calls are
    /// not atomic as a pair; hold <see cref="DwfDevice.SyncRoot"/> around them when several threads use the device.
    /// </remarks>
    public sealed class AnalogIn
    {
        readonly AnalogInChannel[] channels;

        AnalogIn(DwfDevice device, int channelCount)
        {
            Device = device;
            channels = new AnalogInChannel[channelCount];
            for (int i = 0; i < channels.Length; i++) channels[i] = new AnalogInChannel(this, i);
            Trigger = new AnalogInTrigger(this);
            Capabilities = AnalogInCapabilities.Read(device, channelCount);
        }

        internal static unsafe AnalogIn? TryCreate(DwfDevice device)
        {
            int count;
            if (NativeMethods.FDwfAnalogInChannelCount(device.Handle, &count) == 0 || count <= 0) return null;
            return new AnalogIn(device, count);
        }

        /// <summary>Gets the device that owns this instrument.</summary>
        public DwfDevice Device { get; }

        internal int Handle => Device.Handle;

        /// <summary>Gets the object used to serialize calls to the device (same as <see cref="DwfDevice.SyncRoot"/>).</summary>
        public object SyncRoot => Device.SyncRoot;

        /// <summary>Gets the capabilities reported by the device.</summary>
        public AnalogInCapabilities Capabilities { get; }

        /// <summary>Gets the input channels.</summary>
        public IReadOnlyList<AnalogInChannel> Channels => channels;

        /// <summary>Gets the trigger settings.</summary>
        public AnalogInTrigger Trigger { get; }

        /// <summary>Gets or sets the sample frequency in Hz.</summary>
        public unsafe double Frequency
        {
            get { double value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInFrequencyGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInFrequencySet(Handle, value)); }
        }

        /// <summary>Gets or sets the buffer size in samples, used by the single and scan modes.</summary>
        public unsafe int BufferSize
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInBufferSizeGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInBufferSizeSet(Handle, value)); }
        }

        /// <summary>Gets or sets the acquisition mode.</summary>
        public unsafe AcquisitionMode AcquisitionMode
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInAcquisitionModeGet(Handle, &value)); return (AcquisitionMode)value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInAcquisitionModeSet(Handle, (int)value)); }
        }

        /// <summary>Gets or sets the record length in seconds for <see cref="AcquisitionMode.Record"/>; 0 (or -1) records indefinitely.</summary>
        public unsafe double RecordLength
        {
            get { double value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInRecordLengthGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInRecordLengthSet(Handle, value)); }
        }

        /// <summary>Resets all AnalogIn settings to their defaults.</summary>
        public void Reset()
        {
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInReset(Handle));
        }

        /// <summary>Applies the settings and optionally starts or stops the acquisition.</summary>
        /// <param name="reconfigure">Whether to send the settings to the device (also resets the auto trigger timeout).</param>
        /// <param name="start">Whether to start the acquisition; <see langword="false"/> stops it.</param>
        public void Configure(bool reconfigure, bool start)
        {
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInConfigure(Handle, reconfigure ? 1 : 0, start ? 1 : 0));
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
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInStatus(Handle, readData ? 1 : 0, &state));
            return (InstrumentState)state;
        }

        /// <summary>Gets the number of valid samples from the last status.</summary>
        public unsafe int SamplesValid
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInStatusSamplesValid(Handle, &value)); return value; }
        }

        /// <summary>Gets the number of samples left to acquire, from the last status.</summary>
        public unsafe int SamplesLeft
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInStatusSamplesLeft(Handle, &value)); return value; }
        }

        /// <summary>Gets the buffer write position from the last status (scan screen mode).</summary>
        public unsafe int IndexWrite
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInStatusIndexWrite(Handle, &value)); return value; }
        }

        /// <summary>Gets whether the last acquisition was auto triggered.</summary>
        public unsafe bool AutoTriggered
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInStatusAutoTriggered(Handle, &value)); return value != 0; }
        }

        /// <summary>Gets the record progress from the last status (record mode).</summary>
        public unsafe RecordStatus GetRecordStatus()
        {
            int available, lost, corrupted;
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInStatusRecord(Handle, &available, &lost, &corrupted));
            return new RecordStatus(available, lost, corrupted);
        }

        /// <summary>
        /// Gets the trigger time of the last acquisition. Newer devices (Analog Discovery 3, ADP3000, Digital
        /// Discovery) return a device counter; other devices, including the Analog Discovery 2, return host time.
        /// </summary>
        public unsafe bool TryGetTriggerTime(out TriggerTime time)
        {
            uint seconds, ticks, ticksPerSecond;
            int result;
            lock (SyncRoot) result = NativeMethods.FDwfAnalogInStatusTime(Handle, &seconds, &ticks, &ticksPerSecond);
            time = new TriggerTime(seconds, ticks, ticksPerSecond);
            return result != 0;
        }

        /// <summary>Copies samples in volts from the last status into <paramref name="destination"/>.</summary>
        /// <param name="channel">The channel index.</param>
        /// <param name="destination">The buffer to fill; its length is the number of samples copied.</param>
        /// <param name="sourceIndex">The index of the first sample to copy from the status buffer.</param>
        public unsafe void ReadSamples(int channel, Span<double> destination, int sourceIndex = 0)
        {
            if (destination.IsEmpty) return;
            fixed (double* data = destination)
            {
                lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInStatusData2(Handle, channel, data, sourceIndex, destination.Length));
            }
        }

        /// <summary>
        /// Copies raw 16-bit samples from the last status into <paramref name="destination"/>. Convert to volts
        /// with <c>raw * Range / 65536 + Offset</c>.
        /// </summary>
        /// <param name="channel">The channel index.</param>
        /// <param name="destination">The buffer to fill; its length is the number of samples copied.</param>
        /// <param name="sourceIndex">The index of the first sample to copy from the status buffer.</param>
        public unsafe void ReadSamples(int channel, Span<short> destination, int sourceIndex = 0)
        {
            if (destination.IsEmpty) return;
            fixed (short* data = destination)
            {
                lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInStatusData16(Handle, channel, data, sourceIndex, destination.Length));
            }
        }

        /// <summary>Copies the valid samples of a channel from the last status into a new array.</summary>
        public double[] ReadSamples(int channel)
        {
            lock (SyncRoot)
            {
                var data = new double[SamplesValid];
                ReadSamples(channel, data.AsSpan());
                return data;
            }
        }

        /// <summary>Gets the latest ADC conversion of a channel in volts, from the last status.</summary>
        public unsafe double ReadSample(int channel)
        {
            double value;
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInStatusSample(Handle, channel, &value));
            return value;
        }
    }

    /// <summary>Record mode progress returned by <see cref="AnalogIn.GetRecordStatus"/>.</summary>
    /// <param name="Available">The number of new samples available to read.</param>
    /// <param name="Lost">The number of samples lost since the last check (device buffer overflow).</param>
    /// <param name="Corrupted">The number of samples that may be corrupted (overwritten during the read).</param>
    public readonly record struct RecordStatus(int Available, int Lost, int Corrupted);

    /// <summary>A trigger time returned by the device.</summary>
    /// <param name="Seconds">The seconds part of the time.</param>
    /// <param name="Ticks">The ticks elapsed since <paramref name="Seconds"/>.</param>
    /// <param name="TicksPerSecond">The tick rate.</param>
    public readonly record struct TriggerTime(uint Seconds, uint Ticks, uint TicksPerSecond)
    {
        /// <summary>Gets the time in seconds.</summary>
        public double TotalSeconds => Seconds + (TicksPerSecond == 0 ? 0 : (double)Ticks / TicksPerSecond);
    }

    /// <summary>An AnalogIn input channel.</summary>
    public sealed class AnalogInChannel
    {
        readonly AnalogIn owner;

        internal AnalogInChannel(AnalogIn owner, int index)
        {
            this.owner = owner;
            Index = index;
        }

        /// <summary>Gets the channel index.</summary>
        public int Index { get; }

        int Handle => owner.Handle;

        object SyncRoot => owner.SyncRoot;

        /// <summary>Gets or sets whether the channel is acquired.</summary>
        public unsafe bool Enabled
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInChannelEnableGet(Handle, Index, &value)); return value != 0; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInChannelEnableSet(Handle, Index, value ? 1 : 0)); }
        }

        /// <summary>Gets or sets the input range (peak to peak) in volts. The device picks the nearest supported range.</summary>
        public unsafe double Range
        {
            get { double value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInChannelRangeGet(Handle, Index, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInChannelRangeSet(Handle, Index, value)); }
        }

        /// <summary>Gets or sets the input offset in volts.</summary>
        public unsafe double Offset
        {
            get { double value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInChannelOffsetGet(Handle, Index, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInChannelOffsetSet(Handle, Index, value)); }
        }

        /// <summary>Gets or sets the sample filter.</summary>
        public unsafe AnalogInFilter Filter
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInChannelFilterGet(Handle, Index, &value)); return (AnalogInFilter)value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInChannelFilterSet(Handle, Index, (int)value)); }
        }

        /// <summary>Gets or sets the coupling, on devices that support it.</summary>
        public unsafe AnalogCoupling Coupling
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInChannelCouplingGet(Handle, Index, &value)); return (AnalogCoupling)value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInChannelCouplingSet(Handle, Index, (int)value)); }
        }

        /// <summary>Gets or sets the probe attenuation factor (for instance 10 for a 10x probe).</summary>
        public unsafe double Attenuation
        {
            get { double value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInChannelAttenuationGet(Handle, Index, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInChannelAttenuationSet(Handle, Index, value)); }
        }

        /// <inheritdoc/>
        public override string ToString() => $"Channel {Index + 1}";
    }

    /// <summary>The trigger settings of the AnalogIn instrument.</summary>
    public sealed class AnalogInTrigger
    {
        readonly AnalogIn owner;

        internal AnalogInTrigger(AnalogIn owner) => this.owner = owner;

        int Handle => owner.Handle;

        object SyncRoot => owner.SyncRoot;

        /// <summary>Gets or sets the trigger source. Use <see cref="TriggerSource.DetectorAnalogIn"/> to trigger on the input signal.</summary>
        public unsafe TriggerSource Source
        {
            get { byte value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerSourceGet(Handle, &value)); return (TriggerSource)value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerSourceSet(Handle, (byte)value)); }
        }

        /// <summary>Gets or sets the trigger detector type.</summary>
        public unsafe TriggerType Type
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerTypeGet(Handle, &value)); return (TriggerType)value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerTypeSet(Handle, (int)value)); }
        }

        /// <summary>Gets or sets the channel watched by the trigger detector.</summary>
        public unsafe int Channel
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerChannelGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerChannelSet(Handle, value)); }
        }

        /// <summary>Gets or sets the trigger level in volts.</summary>
        public unsafe double Level
        {
            get { double value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerLevelGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerLevelSet(Handle, value)); }
        }

        /// <summary>Gets or sets the trigger hysteresis in volts.</summary>
        public unsafe double Hysteresis
        {
            get { double value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerHysteresisGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerHysteresisSet(Handle, value)); }
        }

        /// <summary>Gets or sets the trigger condition (slope).</summary>
        public unsafe TriggerSlope Condition
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerConditionGet(Handle, &value)); return (TriggerSlope)value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerConditionSet(Handle, (int)value)); }
        }

        /// <summary>Gets or sets the trigger position in seconds, relative to the center of the buffer.</summary>
        public unsafe double Position
        {
            get { double value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerPositionGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerPositionSet(Handle, value)); }
        }

        /// <summary>Gets or sets the auto trigger timeout in seconds; 0 waits for a trigger indefinitely.</summary>
        public unsafe double AutoTimeout
        {
            get { double value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerAutoTimeoutGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerAutoTimeoutSet(Handle, value)); }
        }

        /// <summary>Gets or sets the trigger hold-off in seconds.</summary>
        public unsafe double HoldOff
        {
            get { double value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerHoldOffGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerHoldOffSet(Handle, value)); }
        }

        /// <summary>Gets or sets the pulse or transition length in seconds.</summary>
        public unsafe double Length
        {
            get { double value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerLengthGet(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerLengthSet(Handle, value)); }
        }

        /// <summary>Gets or sets the pulse or transition length condition.</summary>
        public unsafe TriggerLengthCondition LengthCondition
        {
            get { int value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerLengthConditionGet(Handle, &value)); return (TriggerLengthCondition)value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerLengthConditionSet(Handle, (int)value)); }
        }

        /// <summary>Forces a trigger now.</summary>
        public void Force()
        {
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfAnalogInTriggerForce(Handle));
        }
    }
}
