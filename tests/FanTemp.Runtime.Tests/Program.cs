// SPDX-License-Identifier: GPL-3.0-only
// Tests use only fake output channels and a caller-supplied monotonic clock.
using LibreHardwareMonitor.Hardware;
using FanTemp.FanControl;
using FanTemp.src.SystemServices;

static void Check(bool ok, string description)
{
    if (!ok) throw new InvalidOperationException(description);
    Console.WriteLine($"PASS  {description}");
}

Check(FanRuntime.IsFanController("fanctrl.EXE") && FanRuntime.IsFanController("FanControl.exe") &&
      FanRuntime.IsFanController("FANCONTROL"), "both controller names block control regardless of case");
Check(!FanRuntime.IsFanController("FanTemp.exe") && !FanRuntime.IsFanController("FanControlHelper.exe") &&
      !FanRuntime.IsFanController("FanCtrl.exe.bak"), "only complete controller names conflict");
using (var self = System.Diagnostics.Process.GetCurrentProcess())
{
    var current = ProcessSnapshot.Read().Single(entry => entry.Pid == self.Id);
    Check(current.Name.Equals(self.ProcessName + ".exe", StringComparison.OrdinalIgnoreCase),
          "one complete process snapshot includes the test executable");
}

const string id = "LHM/Control/lpc/fake/0/control/1";
const string id2 = "LHM/Control/lpc/fake/0/control/2";
var controls = new FanOutputs();
var first = new FakeControl();
var second = new FakeControl();
FanDecision auto = new(null, null, 0, false);
FanDecision duty = new(55, "GPU", 0, false);
FanDecision delayed = new(75, "CPU", 350, false);

controls.Apply(id, first, auto, 0);
controls.Apply(id, first, delayed, 10);
Check(first.Log.Count == 0 && controls.NextDeadline == 360, "discovery and delayed first demand do not write");
controls.Apply(id, first, auto, 20);
Check(first.Log.Count == 0 && controls.NextDeadline is null, "cancel pending before ownership");
controls.Apply(id, first, duty, 100);
controls.Apply(id, first, duty, 101);
Check(first.Log.SequenceEqual([55]), "no repetitive writes");
controls.Apply(id, first, delayed, 110);
var pending = controls.Apply(id, first, delayed, 459);
Check(first.Log.Count == 1 && pending?.Percent == 55 && pending.SourceId == "GPU", "keep old result while waiting");
var applied = controls.Apply(id, first, delayed, 460);
Check(first.Log.SequenceEqual([55, 75]) && applied?.SourceId == "CPU", "apply exactly at deadline");
controls.Apply(id, first, duty with { Percent = 5 }, 500);
controls.Apply(id, first, duty with { Percent = 99 }, 510);
Check(first.Log.SequenceEqual([55, 75, 21, 94]), "respect fractional device limits");
foreach (float invalidMax in new[] { 20.75f, 10f, float.NaN })
{
    var changing = new FakeControl();
    var active = new FanOutputs();
    active.Apply(id, changing, duty, 1);
    changing.MaxSoftwareValue = invalidMax;
    bool blocked = false;
    try { active.Apply(id, changing, duty with { Percent = 60 }, 2); }
    catch (ArgumentException) { blocked = true; }
    Check(blocked && active.ReleaseAll() && changing.Log.SequenceEqual([55, -1]),
        $"no write when device limits become invalid or contain no whole percent ({invalidMax})");
}
controls.Apply(id, first, delayed, 520);
controls.Apply(id, first, duty with { MissingInput = true }, 530);
Check(first.Log.Last() == -1 && controls.NextDeadline is null, "invalid source immediately relinquishes control");
controls.Apply(id, first, auto, 531);
Check(first.Log.Count(v => v == -1) == 1, "never restore untouched channels");
controls.Apply(id, first, duty, 540);
controls.Apply(id, first, delayed, 550);
controls.Apply(id, first, delayed with { Percent = 85 }, 600);
Check(controls.NextDeadline == 950, "changing target replaces timer");
controls.Apply(id, first, duty, 610);
Check(controls.NextDeadline is null && first.Log.Last() == 55, "returning to previous output cancels timer");
controls.Apply(id, second, duty, 650);
Check(first.Log.Last() == -1 && second.Log.SequenceEqual([55]), "release replaced device handle before takeover");
controls.Apply(id2, first, duty, 660);
second.FailRestore = true;
Check(!controls.ReleaseAll() && first.Log.Last() == -1, "restore other channels even after a release fails");
second.FailRestore = false;
Check(!controls.ReleaseAll(), "a later no-op cannot mask a failed restore");

var broken = new FakeControl { FailWrite = true };
var outputs = new FanOutputs();
bool failed = false;
try { outputs.Apply(id, broken, duty, 700); }
catch (IOException) { failed = true; }
Check(failed && outputs.ReleaseAll() && broken.Log.SequenceEqual([55, -1]), "partial hardware write still requires a release");

var defaults = new FanRuntimeSettings();
Check(defaults.GetValue(id + "/control/value", "0") == "100" &&
      defaults.GetValue(id + "/control/mode", "0") == "0",
      "initialization does not enable software mode or prime the first write with zero");
FanRuntime.SensorStatus Sample(int observedAt, int elapsed, int interval = 1000)
{
    var watch = new FanRuntime.SampleWatch(0);
    if (observedAt >= 0) watch.Observe(observedAt, 33, SensorType.Temperature);
    return watch.Status(elapsed, interval);
}
Check(Sample(-1, 1000) == FanRuntime.SensorStatus.Priming, "new session starts without a usable sample");
Check(Sample(-1, 8000) == FanRuntime.SensorStatus.Stale, "absent sample expires");
Check(Sample(3500, 4000) == FanRuntime.SensorStatus.Fresh, "fresh sample permits evaluation");
Check(Sample(1000, 9000) == FanRuntime.SensorStatus.Fresh && Sample(1000, 9001) == FanRuntime.SensorStatus.Stale,
      "a one-second interval tolerates exactly eight seconds of sample age");
Check(Sample(3500, 12000) == FanRuntime.SensorStatus.Stale, "frozen sensor times out");
Check(Sample(100, 21000, 5000) == FanRuntime.SensorStatus.Fresh, "slow polling uses its configured interval");
Check(Sample(100, 30101, 5000) == FanRuntime.SensorStatus.Stale, "slow polling also expires");
var reading = new FanRuntime.SampleWatch(0);
reading.Observe(1000, 33, SensorType.Temperature);
reading.Observe(9510, 33, SensorType.Temperature);
Check(reading.Status(9510, 1000) == FanRuntime.SensorStatus.Fresh,
      "equal temperatures from separate updates are fresh");
foreach (float? invalid in new float?[] { null, float.NaN, float.PositiveInfinity, 0, -1, 255 })
{
    reading.Observe(20547, invalid, SensorType.Temperature);
    Check(reading.Status(20547, 1000) == FanRuntime.SensorStatus.Stale, $"invalid temperature {invalid} cannot renew a sample");
}
var ignoredWrite = new FakeControl { IgnoreWrite = true };
var rejected = new FanOutputs();
bool refused = false;
try { rejected.Apply(id, ignoredWrite, duty, 1); }
catch (InvalidOperationException) { refused = true; }
Check(refused && rejected.ReleaseAll(), "a controller refusing software mode is not reported as applied");
var ignoredRelease = new FakeControl { IgnoreRestore = true };
var stuck = new FanOutputs();
stuck.Apply(id, ignoredRelease, duty, 1);
Check(!stuck.ReleaseAll(), "a controller remaining in software mode cannot report a successful release");
FanFaultChecks.Run(Check);

sealed class FakeControl(ISensor? sensor = null, float initialValue = 0) : IControl
{
    public readonly List<int> Log = [];
    public bool FailRestore { get; set; }
    public bool FailWrite { get; set; }
    public bool IgnoreWrite { get; set; }
    public bool IgnoreRestore { get; set; }
    public Action? OnRestore { get; set; }
    public ControlMode ControlMode { get; private set; }
    public float SoftwareValue { get; private set; } = initialValue;
    public float MinSoftwareValue => 20.25f;
    public float MaxSoftwareValue { get; set; } = 94.75f;
    public Identifier Identifier => throw new NotSupportedException();
    public ISensor Sensor => sensor ?? throw new NotSupportedException();
    public void SetSoftware(float value)
    {
        if (IgnoreWrite) return;
        ControlMode = ControlMode.Software;
        SoftwareValue = value;
        Log.Add((int)value);
        if (FailWrite) throw new IOException("Synthetic write failure");
    }
    public void SetDefault()
    {
        OnRestore?.Invoke();
        if (IgnoreRestore) return;
        Log.Add(-1);
        if (FailRestore) throw new IOException("Synthetic restore failure");
        ControlMode = ControlMode.Default;
    }
}
