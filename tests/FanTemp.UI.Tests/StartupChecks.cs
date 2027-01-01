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
        CheckSensorHistory(check);
        CheckCounterStartup(check);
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

    // Use the library's real sensor activation event on an in-memory device.
    private sealed class TestDevice(params IHardware[] children)
        : Hardware("test", new Identifier("test"), new FanRuntimeSettings())
    {
        public override HardwareType HardwareType => HardwareType.SuperIO;
        public override IHardware[] SubHardware => children;
        public override void Update() { }

        internal ISensor AddTemperature(int index)
        {
            var type = typeof(ISensor).Assembly.GetType("LibreHardwareMonitor.Hardware.Sensor", true)!;
            var sensor = (ISensor)Activator.CreateInstance(type, "temperature", index, SensorType.Temperature,
                this, new FanRuntimeSettings())!;
            type.GetProperty("Value")!.SetValue(sensor, 42f);
            ActivateSensor(sensor);
            return sensor;
        }
    }

    private static void CheckSensorHistory(Action<bool, string> check)
    {
        var child = new TestDevice();
        var root = new TestDevice(child);
        var existing = root.AddTemperature(0);
        var nested = child.AddTemperature(1);
        HardwareMonitor.DisableHardwareHistory(root);
        var late = child.AddTemperature(2);
        foreach (var sensor in new[] { existing, nested, late })
            check(sensor.ValuesTimeWindow == TimeSpan.Zero && sensor.Value == 42 && sensor.Min == 42 && sensor.Max == 42,
                "existing, nested and late sensors keep live readings and extrema without duplicate history");
    }

    private static void CheckCounterStartup(Action<bool, string> check)
    {
        using var counters = new PerformanceCounterManager();
        counters.InitializeAsync(new Settings { MonitorItems = [], WebServerEnabled = false });
        check(SpinWait.SpinUntil(() => counters.IsInitialized, 5000), "empty counter configuration completes startup");
        var queries = typeof(PerformanceCounterManager)
            .GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .Where(field => field.FieldType == typeof(PdhQuery)).ToArray();
        check(queries.Length > 0 && queries.All(field => field.GetValue(counters) == null),
            "hidden counters do not create native queries during warmup");
        counters.PrimeSmb();
        var smb = queries.Select(field => field.GetValue(counters)).OfType<PdhQuery>().Single();
        counters.PrimeSmb();
        check(queries.Count(field => ReferenceEquals(field.GetValue(counters), smb)) == 1,
            "starting network monitoring later creates and reuses a single SMB baseline query");
        using var missing = new PdhQuery(@"\FanTempNonexistentCategory(_Total)\NoSuchCounter");
        check(!missing.Collect() && missing.Value(0) == null && missing.RawBytes(0) == null,
            "a missing counter never fabricates a zero reading");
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

        string path = PortablePaths.HardwareHistory;
        check(path == Path.Combine(AppContext.BaseDirectory, "test-profile", "Local", "FanTemp", "HardwareHistory.json"),
            "history writes stay in the isolated UI test profile");
        var now = DateTime.Now;
        HardwareHistoryPoint Point(int minutes, float avg) => new()
        {
            Time = now.AddMinutes(-minutes),
            Values = { ["CPU.Temp"] = new() { Avg = avg, Min = avg, Max = avg, Count = 1 } }
        };
        var initial = JsonSerializer.Serialize(new HardwareHistoryData { Points = [Point(2, 42), Point(3, 41)] });
        File.WriteAllText(path, initial);
        HardwareHistoryLogger.Load();
        var copy = HardwareHistoryLogger.GetPoints(DateTime.MinValue);
        check(copy.Select(p => p.Values["cpu.temp"].Avg).SequenceEqual(new[] { 41f, 42f }),
            "trend reads preserve time order and case-insensitive sensor names");
        copy[0].Values["CPU.Temp"].Avg = 99;

        var cfg = new Settings { MonitorItems = [new() { Key = "CPU.Temp", VisibleInPanel = true }] };
        HardwareHistoryLogger.RecordSnapshot(cfg, _ => 43f);
        check(SpinWait.SpinUntil(() => new FileInfo(path).Length > Encoding.UTF8.GetByteCount(initial), 5000),
            "the first background save commits the pending minute");
        check(File.ReadAllText(path + ".bak") == initial && !File.Exists(path + ".tmp"),
            "history commit preserves the previous file and closes the temporary stream");
        HardwareHistoryLogger.Save();
        HardwareHistoryLogger.Load();
        var saved = HardwareHistoryLogger.GetPoints(DateTime.MinValue);
        check(saved.Select(p => p.Values["CPU.Temp"].Avg).SequenceEqual(new[] { 41f, 42f, 43f }),
            "trend edits cannot affect saved points and the final flush retains the pending minute exactly once");
        using var backup = File.OpenRead(path + ".bak");
        check(HardwareHistoryLogger.ReadHistory(backup)?.Points.Count == 3,
            "the previous background snapshot remains readable after the final save");
    }
}
