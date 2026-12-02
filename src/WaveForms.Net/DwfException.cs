using System;
using WaveForms.Net.Interop;

namespace WaveForms.Net
{
    /// <summary>
    /// The exception thrown when a WaveForms SDK call fails.
    /// </summary>
    public class DwfException : Exception
    {
        /// <summary>Initializes a new instance of the <see cref="DwfException"/> class.</summary>
        public DwfException(int errorCode, string message)
            : base(message)
        {
            ErrorCode = errorCode;
        }

        /// <summary>Gets the SDK error code (DWFERC).</summary>
        public int ErrorCode { get; }

        /// <summary>Throws the last SDK error if the result of an SDK call indicates failure.</summary>
        internal static void Check(int result)
        {
            if (result == 0) throw FromLastError();
        }

        internal static unsafe DwfException FromLastError()
        {
            int code;
            NativeMethods.FDwfGetLastError(&code);
            sbyte* buffer = stackalloc sbyte[512];
            NativeMethods.FDwfGetLastErrorMsg(buffer);
            var message = NativeString.Read(buffer, 512).Trim();
            if (message.Length == 0) message = $"WaveForms SDK call failed (error {code}).";
            return new DwfException(code, message);
        }
    }
}
