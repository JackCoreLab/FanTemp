// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FanTemp.src.SystemServices;

// Keep the Windows query open across samples. One collection updates every
// counter in a group, without building managed objects for every instance.
internal sealed class PdhQuery : SafeHandleZeroOrMinusOneIsInvalid
{
    private readonly nint[] _counters;

    internal PdhQuery(params string[] paths) : base(true)
    {
        _counters = new nint[paths.Length];
        try
        {
            if (PdhOpenQueryW(0, 0, out var query) != 0) return;
            SetHandle(query);
            for (int i = 0; i < paths.Length; i++)
                if (PdhAddEnglishCounterW(this, paths[i], 0, out var counter) == 0)
                    _counters[i] = counter;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { Dispose(); }
    }

    internal nint this[int index] => _counters[index];
    internal bool Collect() => !IsInvalid && !IsClosed && PdhCollectQueryData(this) == 0;

    // A successful collection can still contain missing or warming-up instances.
    // PDH_CSTATUS_VALID_DATA and PDH_CSTATUS_NEW_DATA are the only usable states.
    internal float? Value(int index)
    {
        const uint Format = 0x200 | 0x1000 | 0x8000; // DOUBLE | NOSCALE | NOCAP100
        if (IsClosed || _counters[index] == 0 ||
            PdhGetFormattedCounterValue(_counters[index], Format, 0, out var sample) != 0 ||
            sample.Status > 1 || !(sample.Value is >= 0 and <= float.MaxValue)) return null;
        return (float)sample.Value;
    }

    internal long? RawBytes(int index) =>
        !IsClosed && _counters[index] != 0 && PdhGetRawCounterValue(_counters[index], 0, out var sample) == 0 &&
        sample.Status <= 1 && sample.First >= 0 ? sample.First : null;

    protected override bool ReleaseHandle() => PdhCloseQuery(handle) == 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct FormattedValue
    {
        internal uint Status;
        internal double Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawValue
    {
        internal uint Status;
        internal System.Runtime.InteropServices.ComTypes.FILETIME Timestamp;
        internal long First, Second;
        internal uint Count;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhOpenQueryW(nint source, nuint user, out nint query);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(PdhQuery query, string path, nuint user, out nint counter);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCollectQueryData(PdhQuery query);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhGetFormattedCounterValue(nint counter, uint format, nint type, out FormattedValue value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhGetRawCounterValue(nint counter, nint type, out RawValue value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32), DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCloseQuery(nint query);
}
