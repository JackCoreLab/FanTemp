using FanTemp;
using FanTemp.src.Core;
using FanTemp.src.SystemServices.InfoService;
using FanTemp.src.UI.Helpers;
using System.Diagnostics;

static partial class Program
{
    static void CheckTaskbarSizing()
    {
        long nextCheck = 0;
        int probes = 0;
        for (int i = 0; i < 100; i++)
            if (TaskbarBizHelper.ShellCheckDue(i * Stopwatch.Frequency / 10, ref nextCheck, false)) probes++;
        Check(probes == 2, "100 ms taskbar updates probe shell settings only twice in ten seconds");
        long now = Stopwatch.Frequency * 10L;
        Check(TaskbarBizHelper.ShellCheckDue(now - 1, ref nextCheck, true) &&
              !TaskbarBizHelper.ShellCheckDue(now, ref nextCheck, false) &&
              TaskbarBizHelper.ShellCheckDue(now * 2, ref nextCheck, false),
              "shell recovery or reload bypasses the interval and late ticks still refresh");
        Check(!TaskbarWinHelper.NeedsWidgetsWidth(true, false, 1) &&
              !TaskbarWinHelper.NeedsWidgetsWidth(true, true, 0) &&
              !TaskbarWinHelper.NeedsWidgetsWidth(false, true, null) &&
              TaskbarWinHelper.NeedsWidgetsWidth(true, true, 1) &&
              TaskbarWinHelper.NeedsWidgetsWidth(false, false, 1),
              "only probe an installed widget package if enabled and relevant to the chosen edge");

        static MetricItem Item(string key, string label, float value) => new()
        {
            Key = key, Value = value, BoundConfig = new MonitorItemConfig { Key = key, TaskbarLabel = label }
        };

        using var screen = Graphics.FromHwnd(IntPtr.Zero);
        var cfg = new Settings();
        var style = cfg.GetStyle();
        using var font = new Font(style.Font, style.Size, style.Bold ? FontStyle.Bold : FontStyle.Regular);
        int Width(string text) => TextRenderer.MeasureText(screen, text, font,
            new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width;
        int inner = (int)Math.Round(style.Inner * (screen.DpiX / 96f));
        int gap = (int)Math.Round(style.Gap * (screen.DpiX / 96f));
        var layout = new HorizontalLayout(new Theme(), 300, LayoutMode.Taskbar, cfg);
        var load = Item("CPU.Load", "CPU", 8);
        var temp = Item("CPU.Temp", "CPU", 50);
        var cpu = new Column { Top = load, Bottom = temp };
        var memory = Item("MEM.Load", "内存", 45);
        memory.TextValue = "14.4GB";
        memory.BoundConfig.UnitTaskbar = "";
        var gpu = new Column { Top = Item("GPU.Load", "GPU", 19), Bottom = memory };
        var upload = Item("NET.Up", "▲", 238 * 1024);
        var net = new Column { Top = upload, Bottom = Item("NET.Down", "▼", 65 * 1024) };
        List<Column> cols = [cpu, gpu, net];
        void BuildAndCheck()
        {
            layout.Build(cols, 40);
            int expected = Math.Max(Width(load.ShortLabel), Width(temp.ShortLabel)) + inner +
                Math.Max(Width(load.GetFormattedText(true)), Width(temp.GetFormattedText(true)));
            Check(cpu.BoundsTop.Width == expected && cpu.BoundsTop.Right == cpu.BoundsBottom.Right &&
                  gpu.Bounds.Left == cpu.Bounds.Right + gap && net.Bounds.Left == gpu.Bounds.Right + gap &&
                  layout.PanelWidth == net.Bounds.Right + cpu.Bounds.Left,
                "taskbar aligns both rows using the widest current label and formatted value");
        }

        TaskbarRenderer.ReloadStyle(cfg);
        TaskbarRenderer.ReloadStyle(cfg);
        BuildAndCheck();
        int compact = cpu.ColumnWidth;
        Check(compact == Width("CPU") + inner + Width("50°C"), "8% shares exactly the room needed by 50°C");
        using (var image = new Bitmap(layout.PanelWidth, 40))
        {
            using var g = Graphics.FromImage(image);
            g.Clear(Color.FromArgb(36, 36, 36));
            TaskbarRenderer.Render(g, cols, false);
            image.Save(Path.Combine(AppContext.BaseDirectory, "taskbar-sizing.png"));
        }
        var signature = layout.GetLayoutSignature(cols);
        Check(signature == layout.GetLayoutSignature(cols), "identical readings keep taskbar layout and paint state");
        var pluginItem = Item("DASH.TaskbarColorTest", "Plugin", 0);
        Check(pluginItem.DashboardKey == "TaskbarColorTest", "cache the plugin name separately from the color key");
        pluginItem.TextValue = "OK";
        List<Column> plugin = [new() { Top = pluginItem }];
        var before = layout.GetLayoutSignature(plugin);
        InfoService.Instance.InjectValue("TaskbarColorTest.Color", "2");
        Check(before != layout.GetLayoutSignature(plugin), "color-only plugin updates still repaint");
        InfoService.Instance.RemoveDataByPrefix("TaskbarColorTest.");
        Check(before == layout.GetLayoutSignature(plugin), "removing the plugin color restores its previous state");
        pluginItem.Key = "CPU.Temp";
        Check(pluginItem.DashboardKey == null, "changing to hardware removes the plugin name");
        load.Value = 100;
        BuildAndCheck();
        Check(cpu.ColumnWidth > compact && signature != layout.GetLayoutSignature(cols), "taskbar grows for 100%");
        load.Value = 8;
        BuildAndCheck();
        Check(cpu.ColumnWidth == compact, "taskbar shrinks when a value gets shorter");
        load.BoundConfig.TaskbarLabel = "Processor";
        Check(layout.GetLayoutSignature(cols) != signature, "label changes invalidate taskbar layout");
        BuildAndCheck();
        int steady = net.ColumnWidth;
        int panel = layout.PanelWidth;
        var download = net.Bottom!;
        Check(steady == Math.Max(Width(upload.ShortLabel), Width(download.ShortLabel)) + inner +
              Math.Max(Width("999MB"), Width(upload.GetFormattedText(true))), "three digits plus unit, no extra decimals");
        foreach (float? bytes in new float?[] { null, 0, 7 * 1024, 113 * 1024, 999 * 1024, 0 })
        {
            upload.Value = bytes;
            download.Value = 113 * 1024;
            BuildAndCheck();
            Check(net.ColumnWidth == steady && layout.PanelWidth == panel,
                "network fluctuations must not move the taskbar");
            Check(Width(upload.ShortLabel) + inner + Width(upload.GetFormattedText(true)) <= steady,
                "reserve enough space for the current upload rate");
        }
        download.Value = 1023.8f * 1024 * 1024;
        BuildAndCheck();
        int peak = net.ColumnWidth;
        Check(peak >= Width(download.ShortLabel) + inner + Width(download.GetFormattedText(true)),
            "a wider download rate still fits");
        download.Value = 0;
        BuildAndCheck();
        Check(net.ColumnWidth == peak, "keep the extra room when a network spike ends");

        upload.BoundConfig.UnitTaskbar = "{u}/s";
        var single = new Column { Top = upload };
        var reloaded = new HorizontalLayout(new Theme(), 300, LayoutMode.Taskbar, cfg);
        reloaded.Build([single], 40);
        int customWidth = single.ColumnWidth;
        upload.Value = 999 * 1024;
        reloaded.Build([single], 40);
        Check(customWidth == single.ColumnWidth && customWidth >= Width(upload.ShortLabel) + inner +
              Width(upload.GetFormattedText(true)), "network reservation respects custom units");
        var read = Item("DISK.Read", "IO", 0);
        var write = Item("DISK.Write", "IO", 0);
        var disk = new Column { Top = read, Bottom = write };
        layout.Build([disk], 40);
        int minimum = Width("IO") + inner + Width("999MB");
        Check(disk.ColumnWidth == minimum, "disk rates use the compact three-digit minimum independently");
        foreach (var rate in new[] { read, write })
        {
            rate.Value = 120 * 1024 * 1024;
            layout.Build([disk], 40);
            int expanded = disk.ColumnWidth;
            Check(expanded > minimum && expanded >= Width("IO") + inner + Width(rate.GetFormattedText(true)),
                "disk rates retain decimal precision at MB speeds");
            rate.Value = 7 * 1024;
            layout.Build([disk], 40);
            Check(disk.ColumnWidth == expanded, "disk read/write spikes do not jitter");
        }

        load.BoundConfig.TaskbarLabel = " ";
        load.TextValue = "192.168.100.100";
        load.BoundConfig.UnitTaskbar = "";
        cpu.Bottom = null;
        cfg.TaskbarSingleLine = true;
        upload.BoundConfig.TaskbarLabel = " ";
        upload.BoundConfig.UnitTaskbar = "";
        var hidden = new HorizontalLayout(new Theme(), 300, LayoutMode.Taskbar, cfg);
        hidden.Build([single], 40);
        int valueOnly = single.ColumnWidth;
        upload.Value = 7 * 1024;
        hidden.Build([single], 40);
        Check(single.ColumnWidth == valueOnly && valueOnly < customWidth,
            "single-line speed without label or unit stays steady and compact");
        layout.Build([cpu], 40);
        Check(cpu.ColumnWidth == Width(load.TextValue) && cpu.BoundsBottom.IsEmpty && cpu.Bounds.Height == 40,
            "a single hidden-label value uses the entire width without a title gap");
    }
}
