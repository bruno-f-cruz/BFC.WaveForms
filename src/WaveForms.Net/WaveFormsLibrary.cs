using WaveForms.Net.Interop;

namespace WaveForms.Net
{
    /// <summary>
    /// Provides information about the installed WaveForms runtime.
    /// </summary>
    public static class WaveFormsLibrary
    {
        /// <summary>Gets the version of the installed dwf library, for instance "3.25.1".</summary>
        public static unsafe string GetVersion()
        {
            sbyte* buffer = stackalloc sbyte[32];
            DwfException.Check(NativeMethods.FDwfGetVersion(buffer));
            return NativeString.Read(buffer, 32);
        }
    }
}
