// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FanTemp.src.SystemServices;

// The worker reads a single Windows interface table. IP addresses are display metadata only.
internal sealed class NetworkRates
{
    [DllImport("iphlpapi.dll")]
    private static extern uint GetIfTable2(out nint table);
    [DllImport("iphlpapi.dll")]
    private static extern void FreeMibTable(nint table);

    // netioapi.h, MIB_IF_TABLE2 / MIB_IF_ROW2 on Windows x64.
    // PtrToStructure boxes a full 1,352-byte row even though we only use these fields.
    internal struct Row
    {
        internal const int NativeSize = 1352;
        internal ulong Luid;
        internal Guid Id;
        internal uint Type;
        internal byte Flags;
        internal uint Status;
        internal ulong Received;
        internal ulong Sent;

        internal static Row ReadNative(nint address)
        {
            Span<long> guid = stackalloc long[] { Marshal.ReadInt64(address, 12), Marshal.ReadInt64(address, 20) };
            return new Row
            {
                Luid = unchecked((ulong)Marshal.ReadInt64(address, 0)),
                Id = MemoryMarshal.Read<Guid>(MemoryMarshal.AsBytes(guid)),
                Type = unchecked((uint)Marshal.ReadInt32(address, 1128)),
                Flags = Marshal.ReadByte(address, 1152),
                Status = unchecked((uint)Marshal.ReadInt32(address, 1156)),
                Received = unchecked((ulong)Marshal.ReadInt64(address, 1208)),
                Sent = unchecked((ulong)Marshal.ReadInt64(address, 1280))
            };
        }

        internal readonly bool Include(Guid? selected)
        {
            const int Hardware = 1, Filter = 2, Loopback = 24, Up = 1;
            if (Status != Up || Type == Loopback || (Flags & Filter) != 0) return false;
            return selected.HasValue ? Id == selected.Value : (Flags & Hardware) != 0;
        }
    }

    internal readonly record struct Sample(long Sent, long Received, double Seconds)
    {
        internal float Upload => (float)(Sent / Seconds);
        internal float Download => (float)(Received / Seconds);
    }

    private Dictionary<ulong, (Guid Id, ulong Sent, ulong Received)> _previous = new(), _current = new();
    private long _last;

    internal void Clear()
    {
        _previous.Clear();
        _current.Clear();
        _last = 0;
    }

    internal Sample? Read(Guid? selected)
    {
        if (GetIfTable2(out var table) != 0 || table == 0) return null;
        try
        {
            int count = Marshal.ReadInt32(table);
            // The count is followed by padding to an eight-byte boundary.
            nint cursor = table + 8;
            for (int i = 0; i < count; i++, cursor += Row.NativeSize)
                Add(Row.ReadNative(cursor), selected);
            return Complete(Stopwatch.GetTimestamp());
        }
        finally { FreeMibTable(table); }
    }

    internal void Add(in Row row, Guid? selected)
    {
        if (row.Include(selected))
            _current[row.Luid] = (row.Id, row.Sent, row.Received);
    }

    internal Sample? Complete(long now)
    {
        // Match both identity and interval before subtraction. A newly connected
        // device contributes no historic traffic. An inaccessible table never advances time.
        double seconds = (now - _last) / (double)Stopwatch.Frequency;
        long up = 0, down = 0;
        bool comparable = false;
        if (seconds is > 0 and <= 35)
        {
            foreach (var (luid, next) in _current)
            {
                if (!_previous.TryGetValue(luid, out var old) || next.Id != old.Id) continue;
                comparable = true;
                if (next.Sent >= old.Sent) up += (long)(next.Sent - old.Sent);
                if (next.Received >= old.Received) down += (long)(next.Received - old.Received);
            }
        }
        (_previous, _current) = (_current, _previous);
        _current.Clear();
        _last = now;
        return comparable ? new Sample(up, down, seconds) : null;
    }
}
