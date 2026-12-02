using System.Text;

namespace WaveForms.Net
{
    static class NativeString
    {
        /// <summary>Reads a null-terminated string from a fixed-size char buffer.</summary>
        public static unsafe string Read(sbyte* buffer, int capacity)
        {
            var length = 0;
            while (length < capacity && buffer[length] != 0) length++;
            return Encoding.UTF8.GetString((byte*)buffer, length);
        }
    }
}
