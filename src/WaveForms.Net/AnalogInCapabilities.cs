using System;
using System.Collections.Generic;
using WaveForms.Net.Interop;

namespace WaveForms.Net
{
    /// <summary>
    /// The limits and options of an AnalogIn instrument, as reported by the device. Queries the device does not
    /// support leave the corresponding member empty.
    /// </summary>
    public sealed class AnalogInCapabilities
    {
        /// <summary>Gets the number of input channels.</summary>
        public int ChannelCount { get; private set; }

        /// <summary>Gets the ADC resolution in bits.</summary>
        public int AdcBits { get; private set; }

        /// <summary>Gets the supported sample frequency range in Hz.</summary>
        public ValueRange Frequency { get; private set; }

        /// <summary>Gets the supported buffer size range in samples.</summary>
        public ValueRange BufferSize { get; private set; }

        /// <summary>Gets the supported input range in volts.</summary>
        public ValueRange Range { get; private set; }

        /// <summary>Gets the discrete input ranges in volts.</summary>
        public IReadOnlyList<double> RangeSteps { get; private set; } = Array.Empty<double>();

        /// <summary>Gets the supported input offset in volts.</summary>
        public ValueRange Offset { get; private set; }

        /// <summary>Gets the supported sample filters.</summary>
        public IReadOnlyList<AnalogInFilter> Filters { get; private set; } = Array.Empty<AnalogInFilter>();

        /// <summary>Gets the supported acquisition modes.</summary>
        public IReadOnlyList<AcquisitionMode> AcquisitionModes { get; private set; } = Array.Empty<AcquisitionMode>();

        /// <summary>Gets the supported channel couplings.</summary>
        public IReadOnlyList<AnalogCoupling> Couplings { get; private set; } = Array.Empty<AnalogCoupling>();

        /// <summary>Gets the supported trigger sources.</summary>
        public IReadOnlyList<TriggerSource> TriggerSources { get; private set; } = Array.Empty<TriggerSource>();

        /// <summary>Gets the supported trigger types.</summary>
        public IReadOnlyList<TriggerType> TriggerTypes { get; private set; } = Array.Empty<TriggerType>();

        /// <summary>Gets the supported trigger conditions.</summary>
        public IReadOnlyList<TriggerSlope> TriggerConditions { get; private set; } = Array.Empty<TriggerSlope>();

        /// <summary>Gets the supported trigger level range in volts.</summary>
        public ValueRange TriggerLevel { get; private set; }

        /// <summary>Gets the supported trigger position range in seconds.</summary>
        public ValueRange TriggerPosition { get; private set; }

        /// <summary>Gets the supported auto trigger timeout range in seconds.</summary>
        public ValueRange TriggerAutoTimeout { get; private set; }

        internal static unsafe AnalogInCapabilities Read(DwfDevice device, int channelCount)
        {
            var h = device.Handle;
            var caps = new AnalogInCapabilities { ChannelCount = channelCount };
            int i0, i1;
            double d0, d1, d2;

            if (NativeMethods.FDwfAnalogInBitsInfo(h, &i0) != 0) caps.AdcBits = i0;
            if (NativeMethods.FDwfAnalogInFrequencyInfo(h, &d0, &d1) != 0) caps.Frequency = new ValueRange(d0, d1);
            if (NativeMethods.FDwfAnalogInBufferSizeInfo(h, &i0, &i1) != 0) caps.BufferSize = new ValueRange(i0, i1);
            if (NativeMethods.FDwfAnalogInChannelRangeInfo(h, &d0, &d1, &d2) != 0) caps.Range = new ValueRange(d0, d1, d2);
            if (NativeMethods.FDwfAnalogInChannelOffsetInfo(h, &d0, &d1, &d2) != 0) caps.Offset = new ValueRange(d0, d1, d2);
            if (NativeMethods.FDwfAnalogInTriggerLevelInfo(h, &d0, &d1, &d2) != 0) caps.TriggerLevel = new ValueRange(d0, d1, d2);
            if (NativeMethods.FDwfAnalogInTriggerPositionInfo(h, &d0, &d1, &d2) != 0) caps.TriggerPosition = new ValueRange(d0, d1, d2);
            if (NativeMethods.FDwfAnalogInTriggerAutoTimeoutInfo(h, &d0, &d1, &d2) != 0) caps.TriggerAutoTimeout = new ValueRange(d0, d1, d2);

            var steps = stackalloc double[32];
            if (NativeMethods.FDwfAnalogInChannelRangeSteps(h, steps, &i0) != 0)
            {
                var list = new double[Math.Min(Math.Max(i0, 0), 32)];
                for (int i = 0; i < list.Length; i++) list[i] = steps[i];
                caps.RangeSteps = list;
            }

            if (NativeMethods.FDwfAnalogInChannelFilterInfo(h, &i0) != 0) caps.Filters = BitSet.Decode<AnalogInFilter>(i0);
            if (NativeMethods.FDwfAnalogInAcquisitionModeInfo(h, &i0) != 0) caps.AcquisitionModes = BitSet.Decode<AcquisitionMode>(i0);
            if (NativeMethods.FDwfAnalogInChannelCouplingInfo(h, &i0) != 0) caps.Couplings = BitSet.Decode<AnalogCoupling>(i0);
            if (NativeMethods.FDwfDeviceTriggerInfo(h, &i0) != 0) caps.TriggerSources = BitSet.Decode<TriggerSource>(i0);
            if (NativeMethods.FDwfAnalogInTriggerTypeInfo(h, &i0) != 0) caps.TriggerTypes = BitSet.Decode<TriggerType>(i0);
            if (NativeMethods.FDwfAnalogInTriggerConditionInfo(h, &i0) != 0) caps.TriggerConditions = BitSet.Decode<TriggerSlope>(i0);
            return caps;
        }
    }
}
