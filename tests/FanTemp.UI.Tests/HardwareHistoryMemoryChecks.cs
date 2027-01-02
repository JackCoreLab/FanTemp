using System.Text;
using System.Text.Json;
using FanTemp.src.Core;

internal static class HardwareHistoryMemoryChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var original = new HardwareHistoryData();
        var start = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        foreach (int minute in new[] { 0, 1 })
        {
            var point = new HardwareHistoryPoint { Time = start.AddMinutes(minute) };
            foreach (string key in HardwareHistoryLogger.SupportedKeys)
                point.Values[key] = new() { Avg = 42.125f + minute, Max = 51.5f, Min = 30.25f, Count = 6 };
            point.Values["温度"] = new() { Avg = -3.5f, Count = 1 };
            original.Points.Add(point);
        }

        string json = JsonSerializer.Serialize(original);
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(json.Replace("CPU.Temp", @"CPU\u002ETemp")));
        var loaded = HardwareHistoryLogger.ReadHistory(input)!;
        check(JsonSerializer.Serialize(loaded) == json, "history preserves timestamps, values and unknown names");
        var first = loaded.Points[0].Values;
        var second = loaded.Points[1].Values;
        check(HardwareHistoryLogger.SupportedKeys.All(key => ReferenceEquals(
            first.Keys.Single(k => k == key), second.Keys.Single(k => k == key))),
            "reloaded minutes share built-in metric names, including escaped names");
        first["CPU.Temp"].Avg = 99;
        check(second["CPU.Temp"].Avg == 43.125f, "measurements stay independent between minutes");

        using var mixed = new MemoryStream("""{"Points":[{"Values":{"cpu.temp":{"Avg":41},"Custom":{"Avg":22}}}]}"""u8.ToArray());
        var values = HardwareHistoryLogger.ReadHistory(mixed)!.Points[0].Values;
        check(values.Keys.SequenceEqual(new[] { "cpu.temp", "Custom" }), "history preserves nonstandard key spellings");

        using var sparse = new MemoryStream("""{"Points":[{},{"Values":null}]}"""u8.ToArray());
        var points = HardwareHistoryLogger.ReadHistory(sparse)!.Points;
        check(points.All(p => p.Values.Count == 0) && !ReferenceEquals(points[0].Values, points[1].Values),
            "missing and null collections remain independent, writable dictionaries");
    }
}
