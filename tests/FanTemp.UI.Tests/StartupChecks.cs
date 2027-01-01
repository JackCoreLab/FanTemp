// SPDX-License-Identifier: GPL-3.0-only
using FanTemp;
using FanTemp.src.Core;
using FanTemp.src.SystemServices;
using LibreHardwareMonitor.Hardware;
using System.Text;
using System.Text.Json;
using static FanSpeedChecks;

internal static class StartupChecks
{
    internal static void Run(Action<bool, string> check)
    {
        CheckHistory(check);
        foreach (int configured in new[] { 100, 250, 1000, 5000 })
        {
            check(UIController.SampleInterval(configured, true) == Math.Min(configured, 250),
                "opening caps the delay without slowing a faster configured rate");
            check(UIController.SampleInterval(configured, false) == configured,
                "normal sampling returns to the selected interval");
        }

        var cfg = new Settings
        {
            PreferSystemCounters = false,
            PreferredCpuClock = "E",
            MonitorItems = [
                new() { Key = "CPU.Clock" },
                new() { Key = "GPU.Clock", VisibleInPanel = false, VisibleInTaskbar = true },
                new() { Key = "GPU.Load", VisibleInPanel = false, VisibleInTaskbar = false },
                new() { Key = "CPU.Fan" },
                new() { Key = "DATA.DayUp" },
                new() { Key = "DATA.DayDown" }
            ]
        };
        var clock = Stub<ISensor>(new()
        {
            ["get_Name"] = "GPU Core", ["get_SensorType"] = SensorType.Clock, ["get_Value"] = 210f
        });
        var gpu = Stub<IHardware>(new()
        {
            ["get_Name"] = "Test GPU", ["get_HardwareType"] = HardwareType.GpuNvidia,
            ["get_Identifier"] = new Identifier(["gpu-nvidia", "0"]), ["get_Sensors"] = new[] { clock }
        });
        var map = new SensorMap();
        map.SetGpu(gpu);
        using var counters = new PerformanceCounterManager();
        using var provider = new HardwareValueProvider(new Computer(), cfg, map, null!, null!, null!, counters, new());
        var early = provider.CaptureProcessorPreview();
        check(early.Count == 1 && early["GPU.Clock"] == 210, "preview contains only available requested hardware metrics");
        provider.CaptureStartup(early);
        check(early["DATA.DayUp"] >= 0 && early["DATA.DayDown"] >= 0 &&
            early["CPU.Clock"] == null && !early.ContainsKey("CPU.Fan") && !early.ContainsKey("FPS"),
            "early totals do not require PDH, and discovery does not invent readings");
        check(cfg.PreferredCpuClock == "E" && !counters.CpuReady && !counters.IsCpuClockSourceUnsupported("E"),
            "startup preserves the preference until the CPU groups have been discovered");

        var telemetry = map.GpuReadings;
        map.SetGpu(gpu);
        check(ReferenceEquals(telemetry, map.GpuReadings), "mapping the same adapter retains the initial engine baseline");
        ((ReadOnlyProxy)clock).Values["get_Value"] = 1560f;
        provider.OnUpdateTickStarted();
        check(early["GPU.Clock"] == 210 && provider.GetValue("GPU.Clock") == 1560,
            "a new hardware sample cannot mutate the startup snapshot");
        map.SetGpu(null);
        check(!ReferenceEquals(telemetry, map.GpuReadings) && map.GpuReadings.Clock == null,
            "removing the adapter drops its measurements");
    }

    private static void CheckHistory(Action<bool, string> check)
    {
        const string json = """{"Points":[{"Values":{"温度":{"Avg":42}}}]}""";
        foreach (var encoding in new Encoding[] { new UTF8Encoding(false), Encoding.UTF8,
                     Encoding.Unicode, Encoding.BigEndianUnicode, Encoding.UTF32 })
        {
            using var input = new MemoryStream([.. encoding.GetPreamble(), .. encoding.GetBytes(json)]);
            var data = HardwareHistoryLogger.ReadHistory(input);
            check(data?.Points.Single().Values["温度"].Avg == 42,
                $"history preserves measurements in {encoding.WebName} with or without its preamble");
        }

        foreach (string broken in new[] { "", "{", "null", """{"Points":[null]}""" })
        {
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(broken));
            HardwareHistoryData? data = null;
            try { data = HardwareHistoryLogger.ReadHistory(input); }
            catch (JsonException) { }
            check(data == null, "empty or corrupt history cannot replace the backup");
        }
    }
}
