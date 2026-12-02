using WaveForms.Net.Interop;

namespace WaveForms.Net
{
    /// <summary>
    /// The static digital IO instrument of a WaveForms device. Pin states are 64-bit masks where bit N is pin DIO N.
    /// </summary>
    public sealed class DigitalIO
    {
        DigitalIO(DwfDevice device, ulong outputEnableMask, ulong outputMask, ulong inputMask)
        {
            Device = device;
            OutputEnableMask = outputEnableMask;
            OutputMask = outputMask;
            InputMask = inputMask;
            var all = outputEnableMask | outputMask | inputMask;
            while (all != 0) { PinCount++; all >>= 1; }
        }

        internal static unsafe DigitalIO? TryCreate(DwfDevice device)
        {
            var h = device.Handle;
            ulong outputEnable = 0, output = 0, input = 0;
            var ok = NativeMethods.FDwfDigitalIOOutputEnableInfo64(h, &outputEnable) != 0;
            ok |= NativeMethods.FDwfDigitalIOOutputInfo64(h, &output) != 0;
            ok |= NativeMethods.FDwfDigitalIOInputInfo64(h, &input) != 0;
            if (!ok || (outputEnable | output | input) == 0) return null;
            return new DigitalIO(device, outputEnable, output, input);
        }

        /// <summary>Gets the device that owns this instrument.</summary>
        public DwfDevice Device { get; }

        int Handle => Device.Handle;

        object SyncRoot => Device.SyncRoot;

        /// <summary>Gets the number of pins, from DIO 0 to the highest pin reported by the device.</summary>
        public int PinCount { get; }

        /// <summary>Gets the mask of pins that can be enabled as outputs.</summary>
        public ulong OutputEnableMask { get; }

        /// <summary>Gets the mask of pins whose output value can be set.</summary>
        public ulong OutputMask { get; }

        /// <summary>Gets the mask of pins that can be read.</summary>
        public ulong InputMask { get; }

        /// <summary>Gets or sets the mask of pins driven as outputs; other pins are inputs.</summary>
        public unsafe ulong OutputEnable
        {
            get { ulong value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalIOOutputEnableGet64(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalIOOutputEnableSet64(Handle, value)); }
        }

        /// <summary>Gets or sets the output values of the pins.</summary>
        public unsafe ulong Output
        {
            get { ulong value; lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalIOOutputGet64(Handle, &value)); return value; }
            set { lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalIOOutputSet64(Handle, value)); }
        }

        /// <summary>Sets the output value of the pins in <paramref name="mask"/>, leaving the others unchanged.</summary>
        public void SetOutput(ulong mask, ulong value)
        {
            lock (SyncRoot) Output = (Output & ~mask) | (value & mask);
        }

        /// <summary>Enables or disables the pins in <paramref name="mask"/> as outputs, leaving the others unchanged.</summary>
        public void SetOutputEnable(ulong mask, bool enable)
        {
            lock (SyncRoot) OutputEnable = enable ? OutputEnable | mask : OutputEnable & ~mask;
        }

        /// <summary>Reads the current state of all pins from the device.</summary>
        public unsafe ulong ReadInputs()
        {
            ulong value;
            lock (SyncRoot)
            {
                DwfException.Check(NativeMethods.FDwfDigitalIOStatus(Handle));
                DwfException.Check(NativeMethods.FDwfDigitalIOInputStatus64(Handle, &value));
            }
            return value;
        }

        /// <summary>Applies the settings (only needed when <see cref="DwfDevice.AutoConfigure"/> is disabled).</summary>
        public void Configure()
        {
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalIOConfigure(Handle));
        }

        /// <summary>Resets the digital IO settings: all pins become inputs.</summary>
        public void Reset()
        {
            lock (SyncRoot) DwfException.Check(NativeMethods.FDwfDigitalIOReset(Handle));
        }
    }
}
