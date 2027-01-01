using System.Diagnostics;
using System.Reflection;
using FanTemp.src.Core;
using FanTemp.src.UI.Controls;

namespace FanTemp;

public sealed class AboutForm : Form
{
    public AboutForm()
    {
        Text = LanguageManager.T("Fan.About");
        Icon = Properties.Resources.AppIcon;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(420, 324);
        BackColor = UIColors.CardBg;
        Font = UIFonts.Regular(10);
        var items = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22, 18, 20, 15), FlowDirection = FlowDirection.TopDown, WrapContents = false };
        Controls.Add(items);
        var version = typeof(AboutForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        items.Controls.Add(new Label { Text = $"FanTemp {version}", Font = UIFonts.Bold(17), AutoSize = true });
        items.Controls.Add(new Label { Text = LanguageManager.T("Fan.Description"), AutoSize = true, MaximumSize = new Size(370, 0) });
        items.Controls.Add(new Label { Text = LanguageManager.T("Fan.Project"), Margin = new Padding(3, 12, 0, 4), ForeColor = UIColors.TextSub, AutoSize = true });
        foreach (string repo in new[] { "Diorser/LiteMonitor", "lich426/FanCtrl", "LibreHardwareMonitor/LibreHardwareMonitor" })
        {
            var link = new LinkLabel { Text = repo, AutoSize = true, Margin = new Padding(3, 3, 0, 2) };
            link.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo("https://github.com/" + repo) { UseShellExecute = true });
            items.Controls.Add(link);
        }
        var actions = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false,
            Margin = new Padding(3, 12, 0, 3)
        };
        var guide = new LinkLabel { Text = LanguageManager.T("Fan.UserGuide"), AutoSize = true, Margin = new Padding(0, 0, 16, 0) };
        guide.LinkClicked += (_, _) => ShowDocument(guide.Text, "PORTABLE.md");
        var folder = new LinkLabel { Text = LanguageManager.T("Fan.OpenDataFolder"), AutoSize = true, Margin = Padding.Empty };
        folder.LinkClicked += (_, _) => OpenDataFolder();
        actions.Controls.Add(guide);
        actions.Controls.Add(folder);
        items.Controls.Add(actions);
        var licenses = new LinkLabel { Text = "GPL-3.0   ·   THIRD-PARTY-NOTICES.md", AutoSize = true };
        licenses.LinkClicked += (_, _) => ShowDocument(licenses.Text, "LICENSE", "THIRD-PARTY-NOTICES.md",
            "PresentMon.LICENSE.txt", "PresentMon.THIRD_PARTY.txt");
        items.Controls.Add(licenses);
        var ok = new LiteButton(LanguageManager.T("Menu.OK"), true)
        {
            DialogResult = DialogResult.OK, Location = new Point(316, 272), Size = new Size(80, 32)
        };
        Controls.Add(ok);
        ok.BringToFront();
        AcceptButton = CancelButton = ok;
    }

    private void OpenDataFolder()
    {
        try
        {
            string directory = Directory.CreateDirectory(PortablePaths.DataDirectory).FullName;
            Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, ex.Message, LanguageManager.T("Fan.Error"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ShowDocument(string title, params string[] files)
    {
        using var viewer = new Form
        {
            Text = title, Icon = Icon, StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(760, 540), Font = Font, MinimizeBox = false
        };
        viewer.Controls.Add(new TextBox
        {
            Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical,
            MaxLength = 0, HideSelection = true,
            BackColor = UIColors.CardBg, ForeColor = ForeColor, BorderStyle = BorderStyle.None,
            Text = string.Join("\n\n", files.Select(file => BuiltInResources.ReadText("docs", file)))
                .Replace("\r\n", "\n").Replace("\n", "\r\n")
        });
        viewer.ShowDialog(this);
    }
}
