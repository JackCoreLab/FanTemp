// SPDX-License-Identifier: GPL-3.0-only
using System.Reflection;
using LibreHardwareMonitor.Hardware;
using FanTemp.FanControl;
using FanTemp.src.SystemServices;

public static class FanFaultChecks
{
    public class Probe : DispatchProxy
    {
        public readonly Dictionary<string, object?> Values = new();
        public int SensorReads;
        public Action? OnUpdate;
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name == "Update")
            {
                var update = OnUpdate;
                OnUpdate = null;
                update?.Invoke();
                return null;
            }
            if (method.Name == "ResetMin") { Values["get_Min"] = null; return null; }
            if (method.Name == "get_Sensors") SensorReads++;
            return Values[method.Name];
        }
    }

    static T Stub<T>(out Dictionary<string, object?> values) where T : class
    {
        var stub = DispatchProxy.Create<T, Probe>();
        values = ((Probe)(object)stub).Values;
        return stub;
    }

    public static void Run(Action<bool, string> check)
    {
        foreach (string error in new[] { "Fan.ReadingInvalid", "Fan.SampleStale", "Fan.SourceMissing",
                                         "Fan.ChannelChanged", "Fan.RestoreFailed", "removed during recovery",
                                         "range changed", "feedback", "poll reuse", "slow handoff" })
        {
            var computer = Stub<IComputer>(out var machine);
            var gpu = Stub<IHardware>(out var device);
            var board = Stub<IHardware>(out var headers);
            var cpu = Stub<IHardware>(out var processor);
            var gpuType = error == "feedback" ? HardwareType.GpuNvidia : HardwareType.GpuAmd;
            string gpuKey = gpuType == HardwareType.GpuAmd ? "gpu-amd" : "gpu-nvidia";
            ISensor Sensor(IHardware owner, string key, SensorType type, string name, string index, float? value)
            {
                var sensor = Stub<ISensor>(out var port);
                port["get_Hardware"] = owner;
                port["get_Name"] = name;
                port["get_SensorType"] = type;
                port["get_Value"] = value;
                port["get_Min"] = null;
                port["get_Identifier"] = new Identifier(new[] { key, "0", type.ToString().ToLowerInvariant(), index });
                return sensor;
            }
            ISensor Output(IHardware owner, string index, out FakeControl driver)
            {
                var sensor = Sensor(owner, owner == gpu ? gpuKey : "board", SensorType.Control, "Fan " + index, index, null);
                ((Probe)sensor).Values["get_Control"] = driver = new FakeControl(sensor, 50);
                return sensor;
            }
            var input = Sensor(gpu, gpuKey, SensorType.Temperature, "GPU Core", "0", 28f);
            var limit = Sensor(gpu, gpuKey, SensorType.Temperature, "GPU Critical Limit", "1", 100f);
            var source = ((Probe)input).Values;
            var cpuInput = Sensor(cpu, "cpu", SensorType.Temperature, "CPU Core", "0", 30f);
            var output = Output(gpu, "0", out var control);
            var fixedOutput = Output(gpu, "1", out var fixedControl);
            var cpuOutput = Output(board, "2", out var cpuControl);
            var mixedOutput = Output(board, "3", out var mixedControl);
            machine["get_Hardware"] = new List<IHardware> { gpu, board, cpu };
            device["get_Name"] = "Mock GPU";
            device["get_Identifier"] = new Identifier(gpuKey, "0");
            device["get_HardwareType"] = gpuType;
            device["get_SubHardware"] = Array.Empty<IHardware>();
            device["get_Sensors"] = new[] { output, fixedOutput, input, limit };
            headers["get_Name"] = "Mock board";
            headers["get_Identifier"] = new Identifier("board", "0");
            headers["get_HardwareType"] = HardwareType.SuperIO;
            headers["get_Parent"] = null;
            headers["get_SubHardware"] = Array.Empty<IHardware>();
            headers["get_Sensors"] = new[] { cpuOutput, mixedOutput };
            processor["get_Name"] = "Mock CPU";
            processor["get_Identifier"] = new Identifier("cpu", "0");
            processor["get_HardwareType"] = HardwareType.Cpu;
            processor["get_SubHardware"] = Array.Empty<IHardware>();
            processor["get_Sensors"] = new[] { cpuInput };

            // Never call Opened. Only the synchronous sample below can touch these mock objects.
            long ticks = 1000;
            using var runtime = new FanRuntime(computer, new object(), () => { }) { Milliseconds = () => ticks };
            var method = typeof(FanRuntime).GetMethod("ReadAndControl", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var sample = (Func<List<FanChannel>, bool>)method.CreateDelegate(typeof(Func<List<FanChannel>, bool>), runtime);
            sample([]);
            FanDevice Device(ISensor port) => runtime.Snapshot.Devices.Single(d => d.Id == "LHM/Control" + port.Identifier);
            var fan = Device(output);
            var other = Device(fixedOutput);
            var temperature = runtime.Snapshot.Temperatures.Single(t => t.Id == "LHM/Temp" + input.Identifier);
            if (error == "poll reuse")
                check(temperature.IsDefault && temperature.DeviceId == fan.DeviceId && temperature.Kind == gpuType &&
                      runtime.Snapshot.Temperatures.Count == 2, "only real measurements offered, GPU default belongs to its controller");
            var cpuRule = new FanRule { SensorId = "LHM/Temp" + cpuInput.Identifier };
            cpuRule.SetPoint(8, 70);
            var plan = new FanSettings { Enabled = true };
            var channels = plan.Profiles[0].Channels;
            channels.Add(new() { Id = fan.Id, Mode = FanMode.Curve, Rules = [new() { SensorId = temperature.Id }] });
            channels.Add(new() { Id = other.Id, Mode = FanMode.Fixed, FixedPercent = 65 });
            channels.Add(new() { Id = Device(cpuOutput).Id, Mode = FanMode.Curve, Rules = [cpuRule] });
            channels.Add(new() { Id = Device(mixedOutput).Id, Mode = FanMode.Curve,
                Rules = [new() { SensorId = temperature.Id }, cpuRule.DeepClone()] });
            runtime.Apply(plan);
            ticks += 1000;
            check(sample(channels) && control.Log.Count == 0, $"{error}: wait for an actual reading before control");
            // Assign once inside the next hardware update, after ResetMin.
            static void Report(ISensor sensor, float? value)
            {
                ((Probe)sensor.Hardware).OnUpdate += () =>
                {
                    var data = ((Probe)sensor).Values;
                    data["get_Value"] = data["get_Min"] = value;
                };
            }
            void Publish()
            {
                ticks += 1000;
                Report(input, (float)source["get_Value"]!);
                Report(cpuInput, 30f);
            }
            Publish();
            ((Probe)gpu).SensorReads = 0;
            sample(channels);
            check(runtime.IsRunning && control.Log.SequenceEqual([50]) && fixedControl.Log.SequenceEqual([65]) &&
                  cpuControl.Log.SequenceEqual([50]) && mixedControl.Log.SequenceEqual([50]),
                  $"{error}: healthy baseline");

            if (error == "poll reuse")
            {
                check(((Probe)gpu).SensorReads == 2, "one discovery and one post-update sensor list for all GPU channels");
                var map = new Dictionary<string, ISensor> { ["GPU.Temp"] = input };
                check(SensorTemperature.Gpu(map, read: runtime.ReadTemperature) == 28 &&
                      SensorTemperature.Selected([input], runtime.ReadTemperature) == 28,
                      "auto and manually selected display temperatures use the same fresh reading");
                int updates = 0;
                ((Probe)gpu).OnUpdate = () => updates++;
                ticks += 499;
                runtime.UpdateHardware(gpu, 1000);
                sample(channels);
                check(updates == 0, "display and control reuse an update younger than half the interval");
                ticks++;
                runtime.UpdateHardware(gpu, 1000);
                check(updates == 1, "a one-second poll reads hardware again at 500 ms");
                ticks += 7501;
                Report(cpuInput, 30);
                sample(channels);
                check(Device(output).Waiting?.SampleAgeMs == 8001 && control.Log.SequenceEqual([50, -1]),
                      "neither reuse nor an update without assignment renews a sample");
                check(SensorTemperature.Gpu(map, read: runtime.ReadTemperature) == null &&
                      SensorTemperature.Selected([input], runtime.ReadTemperature) == null &&
                      runtime.Snapshot.Temperatures.Single(t => t.Id == temperature.Id).Value == null,
                      "expired sensor values disappear from both display and control");
                Publish();
                sample(channels);
                check(SensorTemperature.Gpu(map, read: runtime.ReadTemperature) == 28 &&
                      Device(output).Waiting == null && control.Log.SequenceEqual([50, -1, 50]),
                      "the same temperature reported again restores display and curve together");
                ticks += 8500;
                Report(cpuInput, 30);
                sample(channels);
                ticks += 1000;
                Report(input, 255);
                sample(channels);
                check(runtime.Snapshot.Fault is { Code: "Fan.ReadingInvalid", Value: 255 } && !runtime.IsRunning,
                      "invalid data during a timeout stops control instead of resuming a stale curve");
                continue;
            }

            if (error == "slow handoff")
            {
                ticks += 8510;
                Report(cpuInput, 42);
                control.OnRestore = () => ticks += 8501;
                sample(channels);
                check(Device(cpuOutput).Waiting?.SampleAgeMs == 8501 && cpuControl.Log.SequenceEqual([50, -1]) &&
                      fixedControl.Log.SequenceEqual([65]) && runtime.IsRunning,
                      "a blocking GPU handoff expires the later CPU demand before the write");
                ticks += 1000;
                Report(cpuInput, 42);
                sample(channels);
                check(cpuControl.Log.SequenceEqual([50, -1, 70]) && Device(cpuOutput).Waiting == null &&
                      Device(mixedOutput).Waiting != null && control.Log.SequenceEqual([50, -1]),
                      "fresh CPU data resumes only the independent curve after a slow handoff");
                continue;
            }

            if (error == "feedback")
            {
                check(Device(output) is { Percent: 50, FeedbackPercent: null }, "a request does not prove the applied duty");
                ticks += 1000;
                Report(output, 0);
                Report(fixedOutput, 65);
                sample(channels);
                check(Device(output) is { Percent: 50, FeedbackPercent: 0 } &&
                      Device(fixedOutput) is { Percent: 65, FeedbackPercent: 65 } && runtime.IsRunning,
                      "zero and matching hardware feedback remain distinct from software targets");
                ticks += 1000;
                Report(output, 47);
                sample(channels);
                check(Device(output).FeedbackPercent == 47 && control.Log.SequenceEqual([50]),
                      "readback changes do not trigger blind rewrites");
                continue;
            }

            if (error is "Fan.SampleStale" or "Fan.ChannelChanged" or "Fan.SourceMissing" or "removed during recovery" or "range changed")
            {
                ticks += 8510;
                Report(cpuInput, 42);
                sample(channels);
                var waiting = runtime.Snapshot.Waiting;
                check(runtime.IsRunning && runtime.Snapshot is { Fault: null, Error: null } &&
                      waiting is { Code: "Fan.SampleStale", Value: 28, SampleUtc: { Kind: DateTimeKind.Utc } } &&
                      waiting.ChannelId == fan.Id && waiting.SensorId == temperature.Id && waiting.SampleAgeMs == 8510 &&
                      Device(output) is { Waiting: not null, Percent: null, SourceId: null } &&
                      Device(mixedOutput) is { Waiting: not null, Percent: null, SourceId: null } &&
                      Device(cpuOutput) is { Waiting: null, Percent: 70 } && Device(fixedOutput) is { Waiting: null, Percent: 65 } &&
                      control.Log.SequenceEqual([50, -1]) && mixedControl.Log.SequenceEqual([50, -1]) &&
                      cpuControl.Log.SequenceEqual([50, 70]) && fixedControl.Log.SequenceEqual([65]),
                      $"{error}: only curves dependent on the stale GPU source are released");
                if (error is "removed during recovery" or "range changed")
                {
                    ((Probe)gpu).OnUpdate = () =>
                    {
                        if (error == "removed during recovery") device["get_Sensors"] = new[] { output, input };
                        else
                        {
                            var replacement = Stub<IControl>(out var limits);
                            limits["get_Sensor"] = fixedOutput;
                            limits["get_SoftwareValue"] = 65f;
                            limits["get_MinSoftwareValue"] = 30f;
                            limits["get_MaxSoftwareValue"] = 90f;
                            ((Probe)fixedOutput).Values["get_Control"] = replacement;
                        }
                    };
                    Publish();
                    sample(channels);
                    check(!runtime.IsRunning && runtime.Snapshot.Fault?.ChannelId == other.Id &&
                          runtime.Snapshot.Error == "Fan.ChannelChanged" && runtime.Snapshot.Waiting == null &&
                          control.Log.SequenceEqual([50, -1]) && fixedControl.Log.SequenceEqual([65, -1]) &&
                          cpuControl.Log.SequenceEqual([50, 70, -1]) && mixedControl.Log.SequenceEqual([50, -1]),
                          $"{error}: validate all outputs before any curve resumes");
                    continue;
                }
                if (error == "Fan.SampleStale")
                {
                    ticks += 60_000;
                    Report(cpuInput, 42);
                    sample(channels);
                    check(ReferenceEquals(runtime.Snapshot.Waiting, waiting) && runtime.IsRunning &&
                          control.Log.Count == 2 && mixedControl.Log.Count == 2 && fixedControl.Log.Count == 1,
                          "cached readings cannot resume control, duplicate a warning or repeat a release");
                    Publish();
                    sample(channels);
                    check(runtime.Snapshot.Waiting == null && runtime.IsRunning &&
                          control.Log.SequenceEqual([50, -1, 50]) && mixedControl.Log.SequenceEqual([50, -1, 50]) &&
                          cpuControl.Log.SequenceEqual([50, 70, 50]) && fixedControl.Log.SequenceEqual([65]),
                          "new assignments resume affected channels even at unchanged temperature");
                    ticks += 8510;
                    Report(input, 28);
                    Report(cpuInput, 30);
                    sample(channels);
                    check(runtime.Snapshot.Waiting == null && control.Log.Count == 3,
                          "a fresh equal-temperature assignment renews the sample");
                    ticks += 11037;
                    sample(channels);
                    check(runtime.Snapshot.Waiting is { } again && !ReferenceEquals(again, waiting) &&
                          Device(cpuOutput).Waiting != null && Device(output).Waiting != null,
                          "a second timeout starts a separate incident for both sources");
                    ticks += 1000;
                    ((Probe)gpu).OnUpdate = () => source["get_Value"] = 33f;
                    sample(channels);
                    check(Device(output).Waiting != null && control.Log.Count == 4,
                          "a changed cached value without a new minimum is not a fresh measurement");
                    ticks += 1000;
                    Report(input, 33);
                    sample(channels);
                    check(Device(output) is { Waiting: null, Percent: 50 } && Device(cpuOutput).Waiting != null &&
                          Device(mixedOutput).Waiting != null && mixedControl.Log.SequenceEqual([50, -1, 50, -1]),
                          "a new GPU assignment resumes only the single-source curve until all inputs recover");
                    runtime.Stop();
                    Publish();
                    runtime.Refresh();
                    sample([]);
                    check(!runtime.IsRunning && runtime.Snapshot.Waiting == null &&
                          control.Log.SequenceEqual([50, -1, 50, -1, 50, -1]) && fixedControl.Log.SequenceEqual([65, -1]) &&
                          mixedControl.Log.SequenceEqual([50, -1, 50, -1]),
                          "user stop during a pause prevents automatic restart");
                    runtime.Apply(plan);
                    ticks += 1000;
                    check(sample(channels) && control.Log.Count == 6, "a new session ignores the previous reading");
                    Publish();
                    sample(channels);
                    check(runtime.IsRunning && control.Log.Last() == 50 && fixedControl.Log.Last() == 65,
                          "an explicit new approval can control again");
                    continue;
                }
            }

            switch (error)
            {
                case "Fan.ChannelChanged": ((Probe)output).Values["get_Name"] = "Other fan"; break;
                case "Fan.SourceMissing": device["get_Sensors"] = new[] { output, fixedOutput }; break;
                case "Fan.RestoreFailed":
                    control.FailRestore = true;
                    break;
                default:
                    Report(input, null);
                    break;
            }
            ticks += error == "Fan.RestoreFailed" ? 8510 : 1000;
            sample(channels);
            var fault = runtime.Snapshot.Fault ?? throw new InvalidOperationException($"Missing fault for {error}");
            check(!runtime.IsRunning && runtime.Snapshot.Waiting == null && runtime.Snapshot.Error == error && fault.Code == error,
                  $"{error}: stop with the specific failure");
            if (error == "Fan.RestoreFailed")
            {
                runtime.Stop();
                check(runtime.Snapshot.Error == error && fixedControl.Log.SequenceEqual([65, -1]),
                      "failed release prevents restart and still releases the other channel");
                continue;
            }
            check(control.Log.SequenceEqual([50, -1]) && fixedControl.Log.SequenceEqual([65, -1]) &&
                  fault.ChannelId == fan.Id && fault.ChannelName == fan.Name,
                  $"{error}: release once and retain the approved channel");
            if (error != "Fan.ChannelChanged")
                check(fault.SensorId == temperature.Id && fault.SensorName == temperature.Name,
                      $"{error}: retain the approved temperature source");
            if (error == "Fan.ReadingInvalid")
                check(fault.SampleUtc is { Kind: DateTimeKind.Utc } && fault.Value == null,
                      $"{error}: capture the sample time and actual reading");

            source["get_Value"] = 33f;
            runtime.Refresh();
            ticks += 1000;
            sample([]);
            check(runtime.Snapshot.Fault == fault && runtime.Snapshot.Error == error && !runtime.IsRunning,
                  $"{error}: preview cannot erase the fault or restart control");
            runtime.Stop();
            check(runtime.Snapshot.Fault == null && runtime.Snapshot.Error == null, $"{error}: explicit reset");
        }
    }
}
