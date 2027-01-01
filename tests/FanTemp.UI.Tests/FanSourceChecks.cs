// SPDX-License-Identifier: GPL-3.0-only
using FanTemp;
using FanTemp.src.Core;
using FanTemp.src.SystemServices;
using FanTemp.src.UI;
using FanTemp.src.UI.SettingsPage;
using HardwareType = LibreHardwareMonitor.Hardware.HardwareType;

static partial class Program
{
    static void CheckFanSources(string lang)
    {
        var cpu = new FanTemperature("LHM/Temp/cpu/0/temperature/0", "CPU · CPU Package", 45)
            { Kind = HardwareType.Cpu, DeviceId = "/cpu/0", IsDefault = true };
        var core = cpu with { Id = "LHM/Temp/cpu/0/temperature/1", Name = "CPU · Core #1", IsDefault = false };
        FanTemperature Gpu(int i) => new($"LHM/Temp/gpu-amd/{i}/temperature/0", "Same GPU · GPU Core", 50)
            { Kind = HardwareType.GpuAmd, DeviceId = $"/gpu-amd/{i}", IsDefault = true };
        var gpu0 = Gpu(0);
        var gpu1 = Gpu(1);
        var fan = new FanDevice("gpuFan", "Same GPU · GPU Fan", 40, 90, null, null)
            { Kind = HardwareType.GpuAmd, DeviceId = gpu1.DeviceId };
        FanSnapshot snapshot = new([fan], [cpu, core, gpu0, gpu1], null);
        var draft = new Settings { Language = lang };
        using var host = new Panel { Size = new Size(638, 570) };
        using var page = new FanPage(() => snapshot);
        host.Controls.Add(page);
        host.CreateControl();
        page.SetContext(draft, null!, null!);
        page.OnShow();

        FanTemperature? Header(string name) => page.RecommendedSource(new FanDevice(name, "Board · " + name, 0, 100, null, null)
            { Kind = HardwareType.SuperIO, DeviceId = "/board/0" });
        Check(Header("CPU_FAN") == cpu && Header("CPU_PUMP") == cpu && Header("AIO_PUMP") == cpu, "explicit CPU cooling headers");
        Check(Header("SYS_FAN1") == null && Header("Fan #1") == null, "case and unknown headers require a choice");
        draft.PreferredCpuTemp = "/cpu/0/temperature/1";
        Check(Header("CPU_FAN") == core, "a single chosen CPU sensor can be bound directly");
        draft.PreferredCpuTemp = SensorTemperature.MaxCore;
        Check(Header("CPU_FAN") == null, "a moving core maximum cannot pin an arbitrary core");
        draft.PreferredCpuTemp = "";
        var otherCpu = cpu with { DeviceId = "/cpu/1", Id = "LHM/Temp/cpu/1/temperature/0", Value = null };
        snapshot = snapshot with { Temperatures = [cpu, core, otherCpu, gpu0, gpu1] };
        page.OnShow();
        Check(Header("CPU_FAN2") == null, "a silent second CPU cannot cause a cross-socket recommendation");
        Check(page.RecommendedSource(fan with { DeviceId = "/gpu-amd/2" }) == null, "no guess on another GPU");
        draft.PreferredGpuTemp = "/gpu-amd/1/temperature/99";
        Check(page.RecommendedSource(fan) == null, "a missing preference on this card requires a choice");
        draft.PreferredGpuTemp = "";
        snapshot = snapshot with { Temperatures = [cpu, core, gpu0, gpu1 with { Value = null }] };
        page.OnShow();
        Check(page.RecommendedSource(fan) == null, "missing GPU reading never selects another card");
        snapshot = snapshot with { Temperatures = [cpu, core, gpu0, gpu1] };
        page.OnShow();

        FanTemperature? selected = null;
        using var menu = page.TemperatureMenu(snapshot.Temperatures, t => selected = t);
        var items = menu.Items.OfType<ToolStripMenuItem>().ToList();
        var second = items.Single(i => i.ToolTipText == gpu1.Id);
        string model = FanLabels.DeviceGroup(fan, snapshot);
        Check(model == "Same GPU #2" && second.Text?.Contains(model) == true && Walk(page).Any(c => c.Text == model) &&
              FanLabels.Temperature(gpu1, snapshot).Contains(model),
              "fan list and source picker number identical GPUs consistently");
        second.PerformClick();
        Check(selected == gpu1 && items.Single(i => i.ToolTipText == gpu0.Id).Text != second.Text &&
              items.Any(i => i.ToolTipText == cpu.Id),
            $"quick selection preserves device identity in {lang}");
        items.Single(i => i.HasDropDownItems).DropDownItems.OfType<ToolStripMenuItem>()
            .SelectMany(group => group.DropDownItems.OfType<ToolStripMenuItem>()).Single(i => i.ToolTipText == core.Id).PerformClick();
        Check(selected == core, $"custom sensor remains selectable in {lang}");

        void Click(string key)
        {
            string text = LanguageManager.T("Fan." + key);
            Walk(page).OfType<Button>().First(b => b.Text.StartsWith(text, StringComparison.Ordinal)).PerformClick();
            Application.DoEvents();
        }
        draft.PreferredGpuTemp = "/gpu-amd/0/temperature/0";
        var channels = draft.Fans.Profiles[0].Channels;
        Click("Edit");
        Check(channels.Count == 0, "opening the editor never configures an output");
        Click("Curve");
        var rule = channels.Single().Rules.Single();
        Check(rule.SensorId == gpu1.Id && rule.Values.All(p => p is >= 40 and <= 90) && !draft.Fans.Enabled,
            "curve uses the matching GPU and safe range in the draft only");
        rule.SensorId = core.Id;
        draft.PreferredCpuTemp = "/cpu/0/temperature/0";
        Click("Fixed");
        Click("Curve");
        Check(channels.Single().Rules.Single().SensorId == core.Id, "switching modes preserves the user's chosen source");
    }
}
