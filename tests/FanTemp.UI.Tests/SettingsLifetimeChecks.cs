using FanTemp;
using FanTemp.src.Core.Actions;
using FanTemp.src.UI;
using FanTemp.src.UI.Controls;
using FanTemp.src.UI.SettingsPage;

static partial class Program
{
    private static void CheckSettingsLifetime()
    {
        var live = new Settings { Language = "zh", RefreshMs = 200, TaskbarFontFamily = "Custom font" };
        live.InitDefaultItems();
        using var host = new Panel { Size = new(960, 720) };
        using var dialog = new SettingsForm(live, null!, null!) { TopLevel = false };
        host.Controls.Add(dialog);
        host.CreateControl();
        dialog.Visible = true;
        dialog.RefreshSources(new());
        dialog.RefreshFanSpeeds();
        var main = dialog.LoadedPage("MainPanel")!;
        Check(main is MainPanelPage && Walk(dialog).OfType<LiteNavBtn>().Count() == 7 &&
            new[] { "System", "Fans", "Monitor", "Threshold", "Plugins", "Taskbar" }
                .All(key => dialog.LoadedPage(key) == null), "opening settings and receiving a sample only create the active page");

        var toggle = Walk(main).OfType<LiteCheck>().First();
        bool edited = !toggle.Checked;
        toggle.Checked = edited;
        dialog.SwitchPage("System");
        var system = dialog.LoadedPage("System")!;
        dialog.SwitchPage("MainPanel");
        Check(ReferenceEquals(main, dialog.LoadedPage("MainPanel")) && toggle.Checked == edited,
            "returning to a settings page retains the draft");
        dialog.SwitchPage("Taskbar");
        var taskbar = dialog.LoadedPage("Taskbar")!;
        dialog.Dispose();
        Application.DoEvents();
        Check(main.IsDisposed && system.IsDisposed && taskbar.IsDisposed, "direct disposal releases detached and active pages");
        Check(live.RefreshMs == 200 && live.TaskbarFontFamily == "Custom font" && !live.HideMainForm,
            "closing a settings draft leaves live settings alone");

        using var direct = new SettingsForm(live, null!, null!, "Fans");
        Check(direct.LoadedPage("Fans") is FanPage && direct.LoadedPage("MainPanel") == null &&
            direct.LoadedPage("Taskbar") == null, "a fan menu shortcut does not instantiate unrelated pages");

        using var monitor = new MonitorPage();
        var linked = live.DeepClone();
        linked.HorizontalFollowsTaskbar = true;
        monitor.SetContext(linked, null!, null!);
        monitor.OnShow();
        monitor.Save();
        Check(linked.HorizontalFollowsTaskbar, "unvisited taskbar tab preserves the shared horizontal sort setting");

        var original = new MonitorItemConfig { Key = "CPU.Load", DynamicLabel = "live", DynamicTaskbarLabel = "cpu" };
        var target = new Settings { MonitorItems = [original, new() { Key = "GPU.Load" }] };
        var draft = new Settings();
        SettingsChanger.RebaseDraftMonitorItems(target, draft);
        Check(!ReferenceEquals(original, draft.MonitorItems[0]) && draft.MonitorItems[0].DynamicTaskbarLabel == "cpu",
            "rebasing monitor items copies editable state and dynamic labels");
        draft.MonitorItems[0].UserLabel = "edited";
        original.DynamicLabel = "updated";
        SettingsChanger.UpdateMonitorList(target, [draft.MonitorItems[0], new() { Key = "removed" }], true);
        draft.MonitorItems[0].UserLabel = "later edit";
        Check(original.UserLabel == "" && target.MonitorItems[0].UserLabel == "edited" &&
            target.MonitorItems[0].DynamicLabel == "updated" && target.HorizontalFollowsTaskbar &&
            target.MonitorItems.Select(item => item.Key).SequenceEqual(["CPU.Load", "GPU.Load"]),
            "merge keeps new live items, skips removed items and owns its edits");
    }
}
