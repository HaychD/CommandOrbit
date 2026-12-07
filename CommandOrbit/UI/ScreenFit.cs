using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace CommandOrbit.UI;

// Works in physical pixels: WPF's Left/Top use the DPI of the monitor the window is on now,
// which is wrong when it opens on a monitor with a different scale.
internal static class ScreenFit
{
    public readonly record struct Monitor(Rect WorkPixels, double Scale)
    {
        public Size WorkDips => new(WorkPixels.Width / Scale, WorkPixels.Height / Scale);
    }

    public static Monitor UnderCursor()
    {
        GetCursorPos(out var p);
        return Describe(MonitorFromPoint(p, MonitorDefaultToNearest));
    }

    public static Monitor Of(Window window) =>
        Describe(MonitorFromWindow(new WindowInteropHelper(window).EnsureHandle(), MonitorDefaultToNearest));

    private static Monitor Describe(IntPtr monitor)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };

        if(monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
        {
            var wa = SystemParameters.WorkArea;
            return new Monitor(new Rect(wa.X, wa.Y, wa.Width, wa.Height), 1.0);
        }

        double scale = GetDpiForMonitor(monitor, 0, out uint dpiX, out _) == 0 && dpiX > 0 ? dpiX / 96.0 : 1.0;
        var w = info.Work;
        return new Monitor(new Rect(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top), scale);
    }

    public static void FitOnOpen(Window window, double margin = 24)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;

        window.SourceInitialized += (_, _) =>
        {
            var monitor = window.Owner is { } owner ? Of(owner) : UnderCursor();
            var room = monitor.WorkDips;
            double maxW = Math.Max(200, room.Width - margin * 2), maxH = Math.Max(200, room.Height - margin * 2);
            window.MinWidth = Math.Min(window.MinWidth, maxW);
            window.MinHeight = Math.Min(window.MinHeight, maxH);

            if(!double.IsNaN(window.Width)) window.Width = Math.Min(window.Width, maxW);

            if(!double.IsNaN(window.Height)) window.Height = Math.Min(window.Height, maxH);

            Rect? over = window.Owner is { } o && GetWindowRect(new WindowInteropHelper(o).Handle, out var or)
                ? new Rect(or.Left, or.Top, or.Right - or.Left, or.Bottom - or.Top)
                : null;

            Center(window, monitor, over);
        };
    }

    public static void Center(Window window, Monitor monitor, Rect? over = null, double topFraction = 0.5)
    {
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        double w = (double.IsNaN(window.Width) ? window.ActualWidth : window.Width) * monitor.Scale;
        double h = (double.IsNaN(window.Height) ? window.ActualHeight : window.Height) * monitor.Scale;
        Place(hwnd, monitor, over, topFraction, w, h);

        if(GetWindowRect(hwnd, out var r) && (Math.Abs(r.Right - r.Left - w) > 2 || Math.Abs(r.Bottom - r.Top - h) > 2))
            Place(hwnd, monitor, over, topFraction, r.Right - r.Left, r.Bottom - r.Top);
    }

    private static void Place(IntPtr hwnd, Monitor monitor, Rect? over, double topFraction, double w, double h)
    {
        var area = monitor.WorkPixels;
        var target = over ?? area;
        double x = target.Left + (target.Width - w) / 2;
        double y = target.Top + (target.Height - h) * topFraction;
        x = Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - w));
        y = Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - h));
        MoveTo(hwnd, x, y);
    }

    public static void MoveTo(Window window, double x, double y) =>
        MoveTo(new WindowInteropHelper(window).EnsureHandle(), x, y);

    private static void MoveTo(IntPtr hwnd, double x, double y) =>
        SetWindowPos(hwnd, IntPtr.Zero, (int)Math.Round(x), (int)Math.Round(y), 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);

    public static Size PixelSize(Window window) =>
        GetWindowRect(new WindowInteropHelper(window).EnsureHandle(), out var r) ? new Size(r.Right - r.Left, r.Bottom - r.Top) : Size.Empty;

    private const uint MonitorDefaultToNearest = 2;
    private const uint SwpNoSize = 0x0001, SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32 { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32 { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect32 Monitor;
        public Rect32 Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point32 point);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(Point32 point, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect32 rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
