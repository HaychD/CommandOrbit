using System.Diagnostics;
using CommandOrbit.Core;
using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace CommandOrbit;

public partial class App
{
    private void CreateTrayIcon()
    {
        var menu = new WF.ContextMenuStrip
        {
            Renderer = new WF.ToolStripProfessionalRenderer(new DarkMenuColors()),
            ShowImageMargin = false,
            BackColor = SD.Color.FromArgb(0x16, 0x18, 0x1D),
            ForeColor = SD.Color.FromArgb(0xE4, 0xE6, 0xEB),
            Font = new SD.Font("Segoe UI", 9.5f),
            Padding = new WF.Padding(2, 4, 2, 4),
        };

        menu.Items.Add("Open CommandOrbit", null, (_, _) => ShowLauncher());
        menu.Items.Add("New feature…", null, (_, _) => OpenEditor(null, null));
        menu.Items.Add("Settings…", null, (_, _) => OpenSettings());

        menu.Items.Add("Open features folder", null, (_, _) =>
            Process.Start(new ProcessStartInfo(AppPaths.Features) { UseShellExecute = true })?.Dispose());

        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Shutdown());

        _tray = new WF.NotifyIcon
        {
            Icon = LoadTrayIcon(),
            Text = $"CommandOrbit ({_gesture})",
            ContextMenuStrip = menu,
            Visible = true,
        };

        _tray.MouseClick += (_, e) =>
        {
            if(e.Button == WF.MouseButtons.Left) ShowLauncher();
        };
    }

    private static SD.Icon LoadTrayIcon()
    {
        var info = GetResourceStream(new Uri("pack://application:,,,/Assets/CommandOrbit.ico"))
                   ?? throw new InvalidOperationException("Tray icon resource is missing.");

        using var stream = info.Stream;
        return new SD.Icon(stream, WF.SystemInformation.SmallIconSize);
    }

    public void Balloon(string message, bool warning = false) =>
        _tray?.ShowBalloonTip(4000, "CommandOrbit", message, warning ? WF.ToolTipIcon.Warning : WF.ToolTipIcon.None);

    private sealed class DarkMenuColors : WF.ProfessionalColorTable
    {
        private static readonly SD.Color Back = SD.Color.FromArgb(0x16, 0x18, 0x1D);
        private static readonly SD.Color Hover = SD.Color.FromArgb(0x24, 0x27, 0x2E);
        private static readonly SD.Color Line = SD.Color.FromArgb(0x2C, 0x30, 0x38);

        public override SD.Color ToolStripDropDownBackground => Back;
        public override SD.Color MenuBorder => Line;
        public override SD.Color MenuItemBorder => Hover;
        public override SD.Color MenuItemSelected => Hover;
        public override SD.Color MenuItemSelectedGradientBegin => Hover;
        public override SD.Color MenuItemSelectedGradientEnd => Hover;
        public override SD.Color SeparatorDark => Line;
        public override SD.Color SeparatorLight => Back;
        public override SD.Color ImageMarginGradientBegin => Back;
        public override SD.Color ImageMarginGradientMiddle => Back;
        public override SD.Color ImageMarginGradientEnd => Back;
    }
}
