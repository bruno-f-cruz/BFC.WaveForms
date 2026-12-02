using System;
using System.Diagnostics;

namespace WaveForms.Net.Interop
{
    /// <summary>
    /// Records the C type of a generated binding, as written in dwf.h. Informational only.
    /// </summary>
    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Enum | AttributeTargets.Property | AttributeTargets.Field |
        AttributeTargets.Parameter | AttributeTargets.ReturnValue, AllowMultiple = false, Inherited = true)]
    [Conditional("DEBUG")]
    internal sealed class NativeTypeNameAttribute : Attribute
    {
        public NativeTypeNameAttribute(string name) => Name = name;

        public string Name { get; }
    }
}
