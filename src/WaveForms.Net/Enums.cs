using System;

namespace WaveForms.Net
{
    // Values mirror the constants in dwf.h. EnumDriftTests checks them against the generated bindings.

    /// <summary>Identifies the type of a WaveForms device (DEVID).</summary>
    public enum DeviceType
    {
        /// <summary>Unknown device type.</summary>
        Unknown = 0,
        /// <summary>Electronics Explorer.</summary>
        ElectronicsExplorer = 1,
        /// <summary>Analog Discovery.</summary>
        AnalogDiscovery = 2,
        /// <summary>Analog Discovery 2.</summary>
        AnalogDiscovery2 = 3,
        /// <summary>Digital Discovery.</summary>
        DigitalDiscovery = 4,
        /// <summary>Analog Discovery Pro 3X50.</summary>
        AnalogDiscoveryPro3X50 = 6,
        /// <summary>Eclypse Z7.</summary>
        Eclypse = 7,
        /// <summary>Analog Discovery Pro 5250.</summary>
        AnalogDiscoveryPro5250 = 8,
        /// <summary>DPS3340.</summary>
        Dps3340 = 9,
        /// <summary>Analog Discovery 3.</summary>
        AnalogDiscovery3 = 10,
        /// <summary>Analog Discovery Pro 5470.</summary>
        AnalogDiscoveryPro5470 = 11,
        /// <summary>Analog Discovery Pro 5490.</summary>
        AnalogDiscoveryPro5490 = 12,
        /// <summary>Analog Discovery Pro 2230.</summary>
        AnalogDiscoveryPro2230 = 14,
        /// <summary>ADS Max.</summary>
        AdsMax = 15,
        /// <summary>Analog Discovery Pro 2440.</summary>
        AnalogDiscoveryPro2440 = 16,
        /// <summary>Analog Discovery Pro 2450.</summary>
        AnalogDiscoveryPro2450 = 17,
    }

    /// <summary>Specifies which kinds of devices to enumerate (ENUMFILTER).</summary>
    [Flags]
    public enum EnumFilter
    {
        /// <summary>All devices.</summary>
        All = 0,
        /// <summary>USB devices.</summary>
        Usb = 0x0000001,
        /// <summary>Network devices.</summary>
        Network = 0x0000002,
        /// <summary>AXI devices (when running on an embedded device).</summary>
        Axi = 0x0000004,
        /// <summary>Remote devices.</summary>
        Remote = 0x1000000,
        /// <summary>Audio devices.</summary>
        Audio = 0x2000000,
        /// <summary>Demo (simulated) devices.</summary>
        Demo = 0x4000000,
    }

    /// <summary>Specifies the state of an instrument (DwfState).</summary>
    public enum InstrumentState : byte
    {
        /// <summary>The instrument is idle and ready.</summary>
        Ready = 0,
        /// <summary>The instrument is armed and waiting for a trigger.</summary>
        Armed = 1,
        /// <summary>The acquisition or generation is done.</summary>
        Done = 2,
        /// <summary>The instrument is triggered and running.</summary>
        Running = 3,
        /// <summary>The instrument is being configured.</summary>
        Config = 4,
        /// <summary>The instrument is filling the pre-trigger buffer.</summary>
        Prefill = 5,
        /// <summary>The instrument is not done.</summary>
        NotDone = 6,
        /// <summary>The instrument is waiting (trigger delay).</summary>
        Wait = 7,
    }

    /// <summary>Specifies a trigger source (TRIGSRC).</summary>
    public enum TriggerSource : byte
    {
        /// <summary>No trigger: start immediately.</summary>
        None = 0,
        /// <summary>Software trigger from the PC (<see cref="DwfDevice.TriggerPC"/>).</summary>
        PC = 1,
        /// <summary>The AnalogIn trigger detector.</summary>
        DetectorAnalogIn = 2,
        /// <summary>The DigitalIn trigger detector.</summary>
        DetectorDigitalIn = 3,
        /// <summary>The AnalogIn instrument start.</summary>
        AnalogIn = 4,
        /// <summary>The DigitalIn instrument start.</summary>
        DigitalIn = 5,
        /// <summary>The DigitalOut instrument start.</summary>
        DigitalOut = 6,
        /// <summary>AnalogOut channel 1 start.</summary>
        AnalogOut1 = 7,
        /// <summary>AnalogOut channel 2 start.</summary>
        AnalogOut2 = 8,
        /// <summary>AnalogOut channel 3 start.</summary>
        AnalogOut3 = 9,
        /// <summary>AnalogOut channel 4 start.</summary>
        AnalogOut4 = 10,
        /// <summary>External trigger input 1.</summary>
        External1 = 11,
        /// <summary>External trigger input 2.</summary>
        External2 = 12,
        /// <summary>External trigger input 3.</summary>
        External3 = 13,
        /// <summary>External trigger input 4.</summary>
        External4 = 14,
        /// <summary>Constant high.</summary>
        High = 15,
        /// <summary>Constant low.</summary>
        Low = 16,
        /// <summary>The device clock.</summary>
        Clock = 17,
    }

    /// <summary>Specifies the AnalogIn acquisition mode (ACQMODE).</summary>
    public enum AcquisitionMode
    {
        /// <summary>Acquire one buffer per start, optionally on a trigger.</summary>
        Single = 0,
        /// <summary>Continuously shift samples into the buffer (no trigger).</summary>
        ScanShift = 1,
        /// <summary>Continuously overwrite the buffer, like a scope's roll mode (no trigger).</summary>
        ScanScreen = 2,
        /// <summary>Stream samples to the PC continuously.</summary>
        Record = 3,
        /// <summary>Overscan mode.</summary>
        Overs = 4,
        /// <summary>Single acquisition without re-arming.</summary>
        Single1 = 5,
    }

    /// <summary>Specifies the AnalogIn channel sample filter (FILTER).</summary>
    public enum AnalogInFilter
    {
        /// <summary>Keep every Nth ADC conversion.</summary>
        Decimate = 0,
        /// <summary>Average the ADC conversions in each sample period.</summary>
        Average = 1,
        /// <summary>Keep the minimum and maximum of each sample period.</summary>
        MinMax = 2,
        /// <summary>Average with fitting.</summary>
        AverageFit = 3,
    }

    /// <summary>Specifies the AnalogIn trigger type (TRIGTYPE).</summary>
    public enum TriggerType
    {
        /// <summary>Trigger on a level crossing.</summary>
        Edge = 0,
        /// <summary>Trigger on a pulse length.</summary>
        Pulse = 1,
        /// <summary>Trigger on a transition time.</summary>
        Transition = 2,
        /// <summary>Trigger when entering or leaving a window.</summary>
        Window = 3,
    }

    /// <summary>Specifies a trigger slope or condition (DwfTriggerSlope).</summary>
    public enum TriggerSlope
    {
        /// <summary>Rising edge or positive pulse.</summary>
        Rise = 0,
        /// <summary>Falling edge or negative pulse.</summary>
        Fall = 1,
        /// <summary>Either edge.</summary>
        Either = 2,
    }

    /// <summary>Specifies the pulse length condition for pulse and transition triggers (TRIGLEN).</summary>
    public enum TriggerLengthCondition
    {
        /// <summary>Shorter than the trigger length.</summary>
        Less = 0,
        /// <summary>A timeout.</summary>
        Timeout = 1,
        /// <summary>Longer than the trigger length.</summary>
        More = 2,
    }

    /// <summary>Specifies the AnalogIn channel coupling (DwfAnalogCoupling).</summary>
    public enum AnalogCoupling
    {
        /// <summary>DC coupling.</summary>
        DC = 0,
        /// <summary>AC coupling.</summary>
        AC = 1,
    }

    /// <summary>Specifies a device parameter (DwfParam).</summary>
    public enum DeviceParameter
    {
        /// <summary>Keep the USB power on when the device is powered from the auxiliary supply.</summary>
        UsbPower = 2,
        /// <summary>LED brightness, 0 to 100%.</summary>
        LedBrightness = 3,
        /// <summary>Behavior on close: 0 continue, 1 stop, 2 shut down.</summary>
        OnClose = 4,
        /// <summary>Audio output enable.</summary>
        AudioOut = 5,
        /// <summary>USB current limit.</summary>
        UsbLimit = 6,
        /// <summary>AnalogOut enable.</summary>
        AnalogOut = 7,
        /// <summary>System frequency in Hz.</summary>
        Frequency = 8,
        /// <summary>External clock frequency in Hz.</summary>
        ExtFreq = 9,
        /// <summary>Clock mode.</summary>
        ClockMode = 10,
        /// <summary>Temperature limit.</summary>
        TempLimit = 11,
        /// <summary>Frequency phase.</summary>
        FreqPhase = 12,
        /// <summary>Digital IO voltage in mV.</summary>
        DigitalVoltage = 13,
        /// <summary>Frequency phase steps.</summary>
        FreqPhaseSteps = 14,
        /// <summary>Digital input threshold.</summary>
        DigitalThreshold = 15,
        /// <summary>Fan temperature.</summary>
        FanTemp = 16,
        /// <summary>Fan minimum.</summary>
        FanMin = 17,
        /// <summary>Fan maximum.</summary>
        FanMax = 18,
        /// <summary>Digital frequency.</summary>
        DigFrequency = 19,
        /// <summary>Fan duty.</summary>
        FanDuty = 20,
        /// <summary>Comparator frequency.</summary>
        CompFreq = 21,
        /// <summary>Comparator duty.</summary>
        CompDuty = 22,
        /// <summary>Fan control.</summary>
        FanCtrl = 23,
        /// <summary>Sleep.</summary>
        Sleep = 24,
        /// <summary>DAC frequency.</summary>
        DacFrequency = 25,
    }

    /// <summary>Specifies an SDK error code (DWFERC).</summary>
    public enum DwfErrorCode
    {
        /// <summary>No error.</summary>
        None = 0,
        /// <summary>Unknown error.</summary>
        Unknown = 1,
        /// <summary>The API lock timed out.</summary>
        ApiLockTimeout = 2,
        /// <summary>The device is already opened.</summary>
        AlreadyOpened = 3,
        /// <summary>The operation is not supported by the device.</summary>
        NotSupported = 4,
        /// <summary>Parameter 0 is invalid.</summary>
        InvalidParameter0 = 0x10,
        /// <summary>Parameter 1 is invalid.</summary>
        InvalidParameter1 = 0x11,
        /// <summary>Parameter 2 is invalid.</summary>
        InvalidParameter2 = 0x12,
        /// <summary>Parameter 3 is invalid.</summary>
        InvalidParameter3 = 0x13,
        /// <summary>Parameter 4 is invalid.</summary>
        InvalidParameter4 = 0x14,
    }
}
