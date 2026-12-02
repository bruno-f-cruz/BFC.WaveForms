using System;
using System.IO;
using System.Runtime.InteropServices;
using WaveForms.Net.Interop;

namespace WaveForms.Net
{
    /// <summary>
    /// Locates and loads the native WaveForms runtime (dwf) installed on this machine.
    /// </summary>
    /// <remarks>
    /// Nothing is loaded until the first device operation, so code referencing this library compiles, loads and
    /// can be inspected (for example in the Bonsai editor) on machines without WaveForms installed.
    /// </remarks>
    public static class WaveFormsRuntime
    {
        /// <summary>The WaveForms major version these bindings were generated for.</summary>
        public const int SupportedMajorVersion = 3;

        /// <summary>The WaveForms version the bindings were generated and tested with.</summary>
        public const string TestedVersion = "3.25.1";

        const string LibraryName = "dwf";
        static readonly object syncRoot = new();
        static string? version;
        static Exception? loadError;

        /// <summary>Gets whether the WaveForms runtime can be loaded on this machine.</summary>
        public static bool IsAvailable
        {
            get
            {
                try { EnsureLoaded(); return true; }
                catch (WaveFormsNotInstalledException) { return false; }
            }
        }

        /// <summary>Gets the version of the loaded runtime, for instance "3.25.1".</summary>
        public static string Version
        {
            get { EnsureLoaded(); return version!; }
        }

        /// <summary>
        /// Loads the native runtime if needed and checks that its version is supported.
        /// </summary>
        /// <exception cref="WaveFormsNotInstalledException">The runtime is missing or not supported.</exception>
        public static void EnsureLoaded()
        {
            if (version != null) return;
            lock (syncRoot)
            {
                if (version != null) return;
                if (loadError != null) throw loadError;
                try
                {
                    Preload();
                    var loaded = ReadVersion();
                    if (!int.TryParse(loaded.Split('.')[0], out var major) || major != SupportedMajorVersion)
                    {
                        throw new WaveFormsNotInstalledException(
                            $"The installed WaveForms runtime ({loaded}) is not supported. This library requires WaveForms " +
                            $"{SupportedMajorVersion}.x (tested with {TestedVersion}).");
                    }
                    version = loaded;
                }
                catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is BadImageFormatException)
                {
                    loadError = new WaveFormsNotInstalledException(
                        "The WaveForms runtime (dwf) could not be loaded. Install Digilent WaveForms " +
                        $"{SupportedMajorVersion}.x (tested with {TestedVersion}), which provides the runtime and the USB " +
                        $"drivers, and make sure its bitness matches this process ({(Environment.Is64BitProcess ? "64" : "32")}-bit).",
                        ex);
                    throw loadError;
                }
                catch (WaveFormsNotInstalledException ex)
                {
                    loadError = ex;
                    throw;
                }
            }
        }

        static unsafe string ReadVersion()
        {
            sbyte* buffer = stackalloc sbyte[32];
            if (NativeMethods.FDwfGetVersion(buffer) == 0) throw DwfException.FromLastError();
            return NativeString.Read(buffer, 32);
        }

        // DllImport("dwf") resolves through the default search path (System32 on Windows, the loader path on
        // Linux). If that fails, load the library from the WaveForms install folder first: once a module named
        // dwf is loaded in the process, later DllImport lookups bind to it.
        static void Preload()
        {
            foreach (var candidate in GetCandidatePaths())
            {
                if (TryLoad(candidate)) return;
            }
        }

        static string[] GetCandidatePaths()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var installDir = ReadWindowsInstallDirectory();
                return installDir == null
                    ? new[] { "dwf.dll" }
                    : new[] { "dwf.dll", Path.Combine(installDir, "dwf.dll") };
            }
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                return new[] { "/Library/Frameworks/dwf.framework/dwf", "libdwf.dylib" };
            }
            return new[] { "libdwf.so", "/usr/lib/libdwf.so", "/usr/local/lib/libdwf.so" };
        }

#pragma warning disable CA1416 // only called on Windows
        static string? ReadWindowsInstallDirectory()
        {
            try
            {
                // The installer is 32-bit, so its keys live under WOW6432Node on 64-bit Windows.
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Digilent\WaveForms3")
                    ?? Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Digilent\WaveForms3");
                var directory = key?.GetValue("InstallDir") as string;
                return string.IsNullOrEmpty(directory) ? null : directory;
            }
            catch
            {
                return null;
            }
        }

#pragma warning restore CA1416

        static bool TryLoad(string path)
        {
#if NET8_0_OR_GREATER
            if (!NativeLibrary.TryLoad(path, out var handle)) return false;
            NativeLibrary.SetDllImportResolver(typeof(WaveFormsRuntime).Assembly,
                (name, _, _) => name == LibraryName ? handle : IntPtr.Zero);
            return true;
#else
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return LoadLibrary(path) != IntPtr.Zero;
            }
            // Mono resolves DllImport("dwf") to libdwf.so through its own probing.
            return true;
#endif
        }

#if !NET8_0_OR_GREATER
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibrary(string fileName);
#endif
    }

    /// <summary>
    /// The exception thrown when the WaveForms runtime is missing or not supported.
    /// </summary>
    public class WaveFormsNotInstalledException : Exception
    {
        /// <summary>Initializes a new instance of the <see cref="WaveFormsNotInstalledException"/> class.</summary>
        public WaveFormsNotInstalledException(string message, Exception? innerException = null)
            : base(message, innerException)
        {
        }
    }
}
