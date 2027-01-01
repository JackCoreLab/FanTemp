// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.CompilerServices;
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

internal sealed class ReferenceEqualityComparer : IEqualityComparer<object>
{
    internal static readonly ReferenceEqualityComparer Instance = new();
    public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);
    public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
}

internal static class CollectionExtensions
{
    internal static bool Contains(this string text, string value, StringComparison comparison) =>
        text.IndexOf(value, comparison) >= 0;

    internal static TValue? GetValueOrDefault<TKey, TValue>(this IReadOnlyDictionary<TKey, TValue> map,
        TKey key, TValue? fallback = default) => map.TryGetValue(key, out var value) ? value : fallback;

    internal static bool TryAdd<TKey, TValue>(this Dictionary<TKey, TValue> map, TKey key, TValue value)
    {
        if (map.ContainsKey(key)) return false;
        map.Add(key, value);
        return true;
    }

    internal static void Deconstruct<TKey, TValue>(this KeyValuePair<TKey, TValue> pair, out TKey key, out TValue value)
    {
        key = pair.Key;
        value = pair.Value;
    }
}
