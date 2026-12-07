using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace CommandOrbit.Core;

public sealed class GlobalHotkey : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const int HotkeyId = 0x0B17;
    private const uint ModNoRepeat = 0x4000;

    private readonly HwndSource _source;
    private bool _registered;

    public event Action? Pressed;

    public GlobalHotkey()
    {
        var p = new HwndSourceParameters("CommandOrbitHotkey")
        {
            ParentWindow = new IntPtr(-3),
            Width = 0,
            Height = 0,
            WindowStyle = 0,
        };

        _source = new HwndSource(p);
        _source.AddHook(WndProc);
    }

    public bool Register(HotkeyGesture gesture)
    {
        Unregister();
        uint vk = (uint)KeyInterop.VirtualKeyFromKey(gesture.Key);
        _registered = RegisterHotKey(_source.Handle, HotkeyId, (uint)gesture.Modifiers | ModNoRepeat, vk);
        return _registered;
    }

    public void Unregister()
    {
        if(_registered) UnregisterHotKey(_source.Handle, HotkeyId);

        _registered = false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if(msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            Pressed?.Invoke();
            handled = true;
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Unregister();
        _source.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
