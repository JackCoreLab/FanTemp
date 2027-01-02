// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;

namespace FanTemp;

internal static class SystemClock
{
    // Monotonic time including sleep. The 32-bit Environment.TickCount wraps.
    [DllImport("kernel32.dll")]
    internal static extern long GetTickCount64();
}

internal static class Numeric
{
    // A device can report an empty range between discovery and a write.
    // Preserve Math.Clamp's failure on inverted bounds, including after rounding.
    internal static int Clamp(int value, int min, int max)
    {
        if (min > max) throw new ArgumentException("Minimum exceeds maximum.");
        return value < min ? min : value > max ? max : value;
    }

    internal static long Clamp(long value, long min, long max)
    {
        if (min > max) throw new ArgumentException("Minimum exceeds maximum.");
        return value < min ? min : value > max ? max : value;
    }

    internal static double Clamp(double value, double min, double max)
    {
        if (min > max) throw new ArgumentException("Minimum exceeds maximum.");
        return value < min ? min : value > max ? max : value;
    }
    internal static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
