// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;

namespace FanTemp.src.SystemServices;

// Processor Information names logical CPUs by "NUMA node,ordinal", whereas
// the Windows core and cache masks use processor-group-local bit numbers.
internal sealed class CpuClockTopology
{
    internal readonly Dictionary<(uint Node, int Ordinal), int> Instances = new() { [(0, -1)] = 0 };
    internal readonly Dictionary<string, int[]> Groups = new(StringComparer.Ordinal);

    internal string[] Available(WindowsCpuCounters.ClockPoint?[] first)
    {
        var found = Groups.Where(g => g.Value.Any(i => first[i] is { Value: > 0 })).Select(g => g.Key).ToArray();
        return found.Length >= 2 && found.Contains("P") ? found : [];
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetLogicalProcessorInformationEx(int relationship, [Out] byte[]? data, ref uint length);

    internal static CpuClockTopology Read(bool intel)
    {
        const int relationAll = 0xffff;
        uint size = 0;
        GetLogicalProcessorInformationEx(relationAll, null, ref size);
        if (size == 0 || size > 4 * 1024 * 1024 || !Environment.Is64BitProcess) return new();
        var data = new byte[size];
        if (!GetLogicalProcessorInformationEx(relationAll, data, ref size) || size > data.Length) return new();
        return Parse(data.AsSpan(0, (int)size), intel);
    }

    internal bool TrySlot(ReadOnlySpan<char> name, out int slot)
    {
        slot = 0;
        if (name.SequenceEqual("_Total".AsSpan())) return true;
        int comma = name.IndexOf(',');
        return comma > 0 && HardwareRules.TryIndex(name[..comma], out uint node) &&
            HardwareRules.TryIndex(name[(comma + 1)..], out uint ordinal) && ordinal <= int.MaxValue &&
            Instances.TryGetValue((node, (int)ordinal), out slot);
    }

    private static int FirstBit(ulong mask)
    {
        int bit = 0;
        while ((mask & 1) == 0) { mask >>= 1; bit++; }
        return bit;
    }

    internal static CpuClockTopology Parse(ReadOnlySpan<byte> data, bool intel)
    {
        const int core = 0, numa = 1, cache = 2, numaEx = 6;
        var cores = new List<(ushort Group, ulong Mask, byte Class)>();
        var nodes = new SortedDictionary<(uint Node, ushort Group), ulong>();
        var l3 = new Dictionary<ushort, ulong>();
        while (!data.IsEmpty)
        {
            if (data.Length < 8) return new();
            int relation = MemoryMarshal.Read<int>(data), length = MemoryMarshal.Read<int>(data[4..]);
            if (length < 8 || length > data.Length) return new();
            var row = data[..length];
            data = data[length..];
            if (relation is not (core or numa or numaEx or cache)) continue;
            // x64 SYSTEM_LOGICAL_PROCESSOR_INFORMATION_EX with GROUP_AFFINITY masks.
            int offset = relation == cache ? 40 : 32;
            if (length < offset + 16) return new();
            if (relation == cache && row[8] != 3) continue;
            int count = MemoryMarshal.Read<ushort>(row[(offset - 2)..]);
            if (count == 0 && relation != core) count = 1; // Legacy single-mask layout.
            if (count > (length - offset) / 16 || (relation == core && count != 1)) return new();
            for (int i = 0; i < count; i++, offset += 16)
            {
                ulong mask = MemoryMarshal.Read<ulong>(row[offset..]);
                ushort group = MemoryMarshal.Read<ushort>(row[(offset + 8)..]);
                if (relation == core)
                {
                    if (mask == 0) return new();
                    cores.Add((group, mask, row[9]));
                }
                else if (relation == cache) l3[group] = l3.GetValueOrDefault(group) | mask;
                else
                {
                    var key = (MemoryMarshal.Read<uint>(row[8..]), group);
                    nodes[key] = nodes.GetValueOrDefault(key) | mask;
                }
            }
        }

        if (cores.Count == 0) return new();
        byte top = cores.Max(c => c.Class);
        var result = new CpuClockTopology();
        if (cores.All(c => c.Class == top)) return result;
        // Intel LP E-cores can share the E efficiency class but sit outside the shared L3.
        bool splitLowPower = intel && cores.Any(c => c.Class == top && (c.Mask & l3.GetValueOrDefault(c.Group)) != 0);
        var types = new Dictionary<(ushort Group, int Bit), string>();
        foreach (var (group, mask, efficiency) in cores)
        {
            string kind = efficiency == top ? "P" : splitLowPower && (mask & l3.GetValueOrDefault(group)) == 0 ? "LP" : "E";
            for (ulong bits = mask; bits != 0; bits &= bits - 1)
                if (!types.TryAdd((group, FirstBit(bits)), kind)) return new();
        }
        var groups = new Dictionary<string, List<int>> { ["P"] = [], ["E"] = [], ["LP"] = [] };
        foreach (var node in nodes.GroupBy(n => n.Key.Node))
        {
            int ordinal = 0;
            foreach (var (key, mask) in node)
                for (ulong bits = mask; bits != 0; bits &= bits - 1)
                {
                    var coreKey = (key.Group, FirstBit(bits));
                    if (!types.TryGetValue(coreKey, out string kind)) return new();
                    types.Remove(coreKey);
                    int slot = result.Instances.Count;
                    groups[kind].Add(slot);
                    result.Instances.Add((node.Key, ordinal++), slot);
                }
        }
        if (types.Count != 0) return new();
        foreach (var (name, slots) in groups)
            if (slots.Count != 0) result.Groups.Add(name, slots.ToArray());
        return result;
    }
}
