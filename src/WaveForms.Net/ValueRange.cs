using System;
using System.Collections.Generic;

namespace WaveForms.Net
{
    /// <summary>
    /// Represents the range of values supported by a setting, as reported by the device.
    /// </summary>
    /// <param name="Minimum">The minimum value.</param>
    /// <param name="Maximum">The maximum value.</param>
    /// <param name="Steps">The number of steps between minimum and maximum, or 0 if not reported.</param>
    public readonly record struct ValueRange(double Minimum, double Maximum, double Steps = 0)
    {
        /// <summary>Returns whether the value is within the range.</summary>
        public bool Contains(double value) => value >= Minimum && value <= Maximum;

        /// <summary>Clamps the value to the range.</summary>
        public double Clamp(double value) => Math.Min(Math.Max(value, Minimum), Maximum);

        /// <inheritdoc/>
        public override string ToString() => $"[{Minimum}, {Maximum}]";
    }

    static class BitSet
    {
        // Equivalent of the IsBitSet macro in dwf.h.
        public static bool IsSet(int mask, int bit) => (mask & (1 << bit)) != 0;

        public static IReadOnlyList<TEnum> Decode<TEnum>(int mask) where TEnum : struct, Enum
        {
            var result = new List<TEnum>();
            foreach (TEnum value in Enum.GetValues(typeof(TEnum)))
            {
                var bit = Convert.ToInt32(value);
                if (bit >= 0 && bit < 32 && IsSet(mask, bit)) result.Add(value);
            }
            return result;
        }
    }
}
