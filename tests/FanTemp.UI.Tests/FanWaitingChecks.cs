// SPDX-License-Identifier: GPL-3.0-only
using FanTemp;
using FanTemp.FanControl;
using FanTemp.src.Core;
using FanTemp.src.Core.Actions;
using FanTemp.src.SystemServices;
using FanTemp.src.UI;
using FanTemp.src.UI.Controls;
using FanTemp.src.UI.SettingsPage;

static partial class Program
{
    static void CheckFanWaiting(string lang)
    {
        string T(string key) => LanguageManager.T("Fan." + key);
        var waiting = new FanFault("Fan.SampleStale", "cpu", "Mock board · Fan #1",
            "package", "Mock CPU · CPU Package", 33, DateTime.UtcNow.AddSeconds(-9));
        var cpu = new FanDevice("cpu", "Mock board · Fan #1", 20, 100, null, null) { Waiting = waiting };
        FanSnapshot snapshot = new([cpu],
            [new("package", "Mock CPU · CPU Package", null)], null) { Waiting = waiting };
        var draft = new Settings { Language = lang };
        draft.Fans.Enabled = true;
        draft.Fans.Profiles[0].Channels.Add(new() { Id = "cpu", Mode = FanMode.Fixed, FixedPercent = 50 });

        // Match the font inherited from SettingsForm instead of the system dialog font.
        using var font = UIFonts.Regular(9);
        using var host = new Panel { Size = new Size(638, 570), Font = font };
        using var page = new FanPage(() => snapshot, () =>
            [new(cpu.Name, 1200, "cpu", true, 62), new("Mock board · Fan #2", 0, "case", true, 70)]);
        host.Controls.Add(page);
        host.CreateControl();
        page.SetContext(draft, null!, null!);
        page.OnShow();

        var state = Walk(page).OfType<Label>().Single(label => label.Text == "●  " + T("WaitingTemp"));
        var reason = FanLabels.Waiting(snapshot);
        Check(!state.Text.Contains("Fan.WaitingTemp") && TextRenderer.MeasureText(state.Text, state.Font).Width <= state.Width,
              $"localized waiting status fits the settings header in {lang}");
        Check(Walk(page).OfType<LiteCheck>().Single(c => c.Text == T("Enable")).Checked &&
              Walk(page).Any(c => c.Text == reason && c.ForeColor == state.ForeColor) &&
              reason.Contains("CPU Package") && reason.Contains("Fan #1"), $"waiting preserves enabled state and identifies source in {lang}");

        var other = new FanDevice("case", "Mock board · Fan #2", 20, 100, 50, null) { FeedbackPercent = 0 };
        snapshot = snapshot with { Devices = [cpu, other], PartialWaiting = true };
        draft.Fans.Profiles[0].Channels.Add(new() { Id = "case", Mode = FanMode.Fixed, FixedPercent = 50 });
        page.OnShow();
        state = Walk(page).OfType<Label>().Single(label => label.Text == "●  " + T("PartialWaiting"));
        Check(!state.Text.Contains("Fan.PartialWaiting") && TextRenderer.MeasureText(state.Text, state.Font).Width <= state.Width &&
            Walk(page).Count(c => c.Text == T("WaitingTemp")) == 1 && !Walk(page).Any(c => c.Text == "62%"),
            $"only the affected channel waits and clears its duty in {lang}");
        var duty = Walk(page).OfType<Label>().Single(c => c.Text == "0%");
        Check(duty.Visible && duty.Parent!.Controls.Cast<Control>().Any(c => c.Text == "0 RPM") &&
              TextRenderer.MeasureText(duty.Text, duty.Font).Width <= duty.Width,
              $"reported zero duty appears beside zero RPM in {lang}");

        Button OpenFixed(string name)
        {
            Walk(page).OfType<Button>().Single(b => b.AccessibleName?.Contains(name) == true).PerformClick();
            Application.DoEvents();
            return Walk(page).OfType<Button>().Single(b => b.Text == T("Test") + " · 5 s");
        }
        Check(OpenFixed("Fan #2").Enabled && !Walk(page).Any(c => c.Text == reason) &&
              Walk(page).Any(c => c.Text == "0%" && c.Parent!.Controls.Cast<Control>().Any(s => s.Text == "0 RPM")) &&
              Walk(page).Any(c => c.Text == $"{T("Preview")}  50%"),
              $"editor separates the measured percentage from the preview in {lang}");
        Walk(page).OfType<Button>().Single(b => b.Text == "‹  " + T("Back")).PerformClick();
        Application.DoEvents();
        var test = OpenFixed("Fan #1");
        Check(!test.Enabled && Walk(page).Any(c => c.Text == reason), $"waiting disables temporary tests in {lang}");
        if (lang != "zh") return;
        var notice = new FanActions.WaitNotice();
        Check(!notice.Due(true, 0, 1000) && !notice.Due(false, 7000, 1000) &&
              !notice.Due(true, 9000, 1000) && notice.Due(true, 17000, 1000) &&
              !notice.Due(true, 27000, 1000), "short gaps stay quiet and a persistent wait notifies once");
        Check(!notice.Due(false, 28000, 1000) && !notice.Due(true, 30000, 1000) &&
              !notice.Due(true, 40000, 1000) && !notice.Due(false, 100000, 1000) &&
              !notice.Due(true, 101000, 1000) && notice.Due(true, 109000, 1000),
              "repeated waits share a notice until one minute of stable operation");
        snapshot = snapshot with { Waiting = null, PartialWaiting = false, Devices = [cpu with { Waiting = null }, other] };
        WaitFor(() => test.Enabled);
        Check(!test.IsDisposed && test.Enabled && draft.Fans.Enabled && !Walk(page).Any(c => c.Text == reason),
              "recovery clears the warning without closing the editor or changing the draft");
    }
}
