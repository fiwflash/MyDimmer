using System.Runtime.InteropServices;
using MyDimmer.Core;

namespace MyDimmer.App;

public sealed class TrayIconService : IDisposable
{
    private const uint NIM_ADD = 0;
    private const uint NIM_MODIFY = 1;
    private const uint NIM_DELETE = 2;
    private const uint NIM_SETVERSION = 4;
    private const uint NIF_MESSAGE = 0x01;
    private const uint NIF_ICON = 0x02;
    private const uint NIF_TIP = 0x04;
    private const uint NIF_INFO = 0x10;
    private const uint NIF_GUID = 0x20;
    private const uint NIF_SHOWTIP = 0x80;
    private const uint NOTIFYICON_VERSION_4 = 4;
    private const uint CALLBACK_MESSAGE = 0x8000 + 0x221;
    private const uint WHEEL_MESSAGE = 0x8000 + 0x222;
    private const uint NIN_SELECT = 0x0400;
    private const uint NIN_KEYSELECT = 0x0401;
    private const uint NIN_BALLOONUSERCLICK = 0x0405;
    private const uint WM_CONTEXTMENU = 0x007B;
    private const int WH_MOUSE_LL = 14;
    private const int WM_MOUSEWHEEL = 0x020A;
    private const uint NIIF_INFO = 0x1;
    private static readonly Guid TrayGuid = new("6f0d0e7a-2c8e-4a47-9d0e-7a2c5d3b9e11");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NOTIFYICONIDENTIFIER
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public Guid guidItem;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public UIntPtr dwExtraInfo;
    }

    private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    [DllImport("shell32.dll")]
    private static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER identifier, out NativeMethods.RECT iconLocation);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private sealed class TrayWindow : NativeWindow
    {
        public Action<uint>? Notification;
        public Action<int>? Wheel;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == (int)CALLBACK_MESSAGE)
            {
                long lp = m.LParam.ToInt64();
                Notification?.Invoke((uint)(lp & 0xFFFF));
                return;
            }
            if (m.Msg == (int)WHEEL_MESSAGE)
            {
                Wheel?.Invoke(m.WParam.ToInt32());
                return;
            }
            base.WndProc(ref m);
        }
    }

    private readonly TrayWindow _window = new();
    private readonly Icon _icon;
    private readonly LowLevelMouseProc _hookProc;
    private IntPtr _hook = IntPtr.Zero;
    private bool _visible;
    private bool _disposed;

    public event Action? Clicked;
    public event Action? ContextMenuRequested;
    public event Action<int>? WheelScrolled;

    public TrayIconService(Icon icon)
    {
        _icon = icon;
        _window.CreateHandle(new CreateParams { Caption = "MyDimmerTrayWindow" });
        _window.Notification = OnNotification;
        _window.Wheel = delta =>
        {
            int steps = delta / 120;
            if (steps == 0) steps = delta > 0 ? 1 : -1;
            WheelScrolled?.Invoke(steps);
        };
        _hookProc = HookCallback;
    }

    public void SetVisible(bool visible)
    {
        if (_disposed) return;
        if (visible == _visible) return;
        if (visible)
        {
            AddIcon();
        }
        else
        {
            RemoveIcon();
        }
    }

    private NOTIFYICONDATAW CreateData()
    {
        return new NOTIFYICONDATAW
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _window.Handle,
            uID = 1,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_GUID | NIF_SHOWTIP,
            uCallbackMessage = CALLBACK_MESSAGE,
            hIcon = _icon.Handle,
            szTip = "MyDimmer",
            szInfo = "",
            szInfoTitle = "",
            guidItem = TrayGuid
        };
    }

    private void AddIcon()
    {
        var old = CreateData();
        Shell_NotifyIconW(NIM_DELETE, ref old);
        var data = CreateData();
        if (!Shell_NotifyIconW(NIM_ADD, ref data)) return;
        var version = CreateData();
        version.uVersion = NOTIFYICON_VERSION_4;
        Shell_NotifyIconW(NIM_SETVERSION, ref version);
        _visible = true;
        if (_hook == IntPtr.Zero)
        {
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _hookProc, GetModuleHandle(null), 0);
        }
    }

    private void RemoveIcon()
    {
        var data = CreateData();
        Shell_NotifyIconW(NIM_DELETE, ref data);
        _visible = false;
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }

    public void ShowBalloon(string title, string text)
    {
        if (_disposed || !_visible) return;
        var data = CreateData();
        data.uFlags = NIF_INFO | NIF_GUID | NIF_SHOWTIP;
        data.szInfoTitle = Truncate(title, 63);
        data.szInfo = Truncate(text, 255);
        data.dwInfoFlags = NIIF_INFO;
        Shell_NotifyIconW(NIM_MODIFY, ref data);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private void OnNotification(uint code)
    {
        if (code is NIN_SELECT or NIN_KEYSELECT or NIN_BALLOONUSERCLICK)
        {
            Clicked?.Invoke();
        }
        else if (code == WM_CONTEXTMENU)
        {
            ContextMenuRequested?.Invoke();
        }
    }

    private bool IsPointOverIcon(int x, int y)
    {
        if (!_visible) return false;
        try
        {
            var id = new NOTIFYICONIDENTIFIER
            {
                cbSize = Marshal.SizeOf<NOTIFYICONIDENTIFIER>(),
                hWnd = IntPtr.Zero,
                uID = 0,
                guidItem = TrayGuid
            };
            int hr = Shell_NotifyIconGetRect(ref id, out var rect);
            if (hr < 0) return false;
            return x >= rect.Left && x < rect.Right && y >= rect.Top && y < rect.Bottom;
        }
        catch
        {
            return false;
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && wParam.ToInt64() == WM_MOUSEWHEEL)
        {
            try
            {
                var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                int delta = (short)((info.mouseData >> 16) & 0xFFFF);
                if (IsPointOverIcon(info.pt.X, info.pt.Y))
                {
                    PostMessage(_window.Handle, WHEEL_MESSAGE, new IntPtr(delta), IntPtr.Zero);
                    return (IntPtr)1;
                }
            }
            catch
            {
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        RemoveIcon();
        if (_window.Handle != IntPtr.Zero) _window.DestroyHandle();
    }
}
