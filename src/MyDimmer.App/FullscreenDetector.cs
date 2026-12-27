using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using MyDimmer.Core;

namespace MyDimmer.App;

public static class FullscreenDetector
{
    public static string? DetectFullscreenExecutable()
    {
        string? found = null;
        uint ownPid = (uint)Environment.ProcessId;
        NativeMethods.EnumWindowsProc callback = (IntPtr hwnd, IntPtr lParam) =>
        {
            try
            {
                if (!NativeMethods.IsWindowVisible(hwnd)) return true;
                if (hwnd == NativeMethods.GetDesktopWindow() || hwnd == NativeMethods.GetShellWindow()) return true;
                NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == ownPid || pid == 0) return true;
                var classBuilder = new StringBuilder(256);
                NativeMethods.GetClassName(hwnd, classBuilder, classBuilder.Capacity);
                string cls = classBuilder.ToString();
                if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return true;
                if (!NativeMethods.GetWindowRect(hwnd, out var rect) || rect.Width <= 0 || rect.Height <= 0) return true;
                IntPtr monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
                if (monitor == IntPtr.Zero) return true;
                var info = new NativeMethods.MONITORINFOEX { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>() };
                if (!NativeMethods.GetMonitorInfo(monitor, ref info)) return true;
                var screen = info.rcMonitor;
                bool fullscreen = rect.Left <= screen.Left + 2 && rect.Top <= screen.Top + 2 && rect.Right >= screen.Right - 2 && rect.Bottom >= screen.Bottom - 2;
                if (!fullscreen) return true;
                using var process = Process.GetProcessById((int)pid);
                string exe = process.MainModule?.FileName ?? "";
                if (string.IsNullOrWhiteSpace(exe)) return true;
                if (string.Equals(process.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase)) return true;
                found = exe;
                return false;
            }
            catch
            {
                return true;
            }
        };
        NativeMethods.EnumWindows(callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        return found;
    }
}
