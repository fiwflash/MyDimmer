using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace MyDimmer.Core;

public sealed class SystemEnvironment : ISystemEnvironment
{
    private readonly object _sync = new();
    private bool _locked;
    private DateTime _idleResetUtc = DateTime.MinValue;

    public void SetLocked(bool locked)
    {
        lock (_sync)
        {
            _locked = locked;
            if (!locked) _idleResetUtc = DateTime.UtcNow;
        }
    }

    public void NotifyResume()
    {
        lock (_sync)
        {
            _idleResetUtc = DateTime.UtcNow;
        }
    }

    public void ResetIdleTimer()
    {
        lock (_sync)
        {
            _idleResetUtc = DateTime.UtcNow;
        }
    }

    public SystemSnapshot Capture()
    {
        var now = DateTime.Now;
        var snapshot = new SystemSnapshot
        {
            Now = now,
            IsLocked = _locked,
            IdleSeconds = GetEffectiveIdleSeconds(),
            ProcessRunningProbe = IsProcessRunning
        };

        FillPower(snapshot);
        FillForeground(snapshot);
        return snapshot;
    }

    private double GetEffectiveIdleSeconds()
    {
        double raw = 0;
        try
        {
            var info = new NativeMethods.LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<NativeMethods.LASTINPUTINFO>() };
            if (NativeMethods.GetLastInputInfo(ref info))
            {
                uint current = NativeMethods.GetTickCount();
                uint elapsedMs = unchecked(current - info.dwTime);
                raw = elapsedMs / 1000.0;
            }
        }
        catch
        {
            raw = 0;
        }
        DateTime reset;
        lock (_sync) reset = _idleResetUtc;
        if (reset != DateTime.MinValue)
        {
            double sinceReset = (DateTime.UtcNow - reset).TotalSeconds;
            if (sinceReset >= 0) raw = Math.Min(raw, sinceReset);
        }
        return Math.Max(0, raw);
    }

    private static void FillPower(SystemSnapshot snapshot)
    {
        try
        {
            if (PowerNative.GetSystemPowerStatus(out var status))
            {
                bool noBattery = status.BatteryFlag == 128 || status.BatteryFlag == 255;
                snapshot.HasBattery = !noBattery;
                snapshot.OnBattery = snapshot.HasBattery && status.ACLineStatus == 0;
                snapshot.BatteryPercent = status.BatteryLifePercent <= 100 ? status.BatteryLifePercent : -1;
            }
        }
        catch
        {
            snapshot.HasBattery = false;
            snapshot.OnBattery = false;
            snapshot.BatteryPercent = -1;
        }
    }

    private static void FillForeground(SystemSnapshot snapshot)
    {
        try
        {
            IntPtr hwnd = NativeMethods.GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return;

            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return;
            string exe = "";
            try
            {
                using var process = Process.GetProcessById((int)pid);
                exe = process.MainModule?.FileName ?? "";
            }
            catch
            {
            }
            snapshot.ForegroundExecutable = exe;

            var classNameBuilder = new StringBuilder(256);
            NativeMethods.GetClassName(hwnd, classNameBuilder, classNameBuilder.Capacity);
            string className = classNameBuilder.ToString();
            bool shellClass = className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
            bool shellWindow = hwnd == NativeMethods.GetDesktopWindow() || hwnd == NativeMethods.GetShellWindow();
            snapshot.ForegroundIsShell = shellClass || shellWindow;

            if (!NativeMethods.IsWindowVisible(hwnd)) return;
            if (!NativeMethods.GetWindowRect(hwnd, out var windowRect)) return;
            if (windowRect.Width <= 0 || windowRect.Height <= 0) return;
            IntPtr monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero) return;
            snapshot.ForegroundMonitorHandle = monitor;
            var info = new NativeMethods.MONITORINFOEX { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>() };
            if (!NativeMethods.GetMonitorInfo(monitor, ref info)) return;
            var screen = info.rcMonitor;
            snapshot.ForegroundIsFullscreen = windowRect.Left <= screen.Left + 2 && windowRect.Top <= screen.Top + 2 &&
                                              windowRect.Right >= screen.Right - 2 && windowRect.Bottom >= screen.Bottom - 2;
        }
        catch
        {
        }
    }

    private static bool IsProcessRunning(string exePath)
    {
        try
        {
            string rule = RuleEngine.NormalizePath(exePath);
            if (rule.Length == 0) return false;
            string name = Path.GetFileNameWithoutExtension(rule);
            if (string.IsNullOrWhiteSpace(name)) return false;
            var processes = Process.GetProcessesByName(name);
            try
            {
                if (processes.Length == 0) return false;
                bool ruleHasDirectory = rule.Contains('\\') || rule.Contains('/');
                if (!ruleHasDirectory) return true;
                foreach (var process in processes)
                {
                    try
                    {
                        string? actual = process.MainModule?.FileName;
                        if (string.IsNullOrEmpty(actual)) return true;
                        if (string.Equals(Path.GetFullPath(actual), rule, StringComparison.OrdinalIgnoreCase)) return true;
                    }
                    catch
                    {
                        return true;
                    }
                }
                return false;
            }
            finally
            {
                foreach (var process in processes) process.Dispose();
            }
        }
        catch
        {
            return false;
        }
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct SYSTEM_POWER_STATUS
{
    public byte ACLineStatus;
    public byte BatteryFlag;
    public byte BatteryLifePercent;
    public byte SystemStatusFlag;
    public uint BatteryLifeTime;
    public uint BatteryFullLifeTime;
}

internal static class PowerNative
{
    [DllImport("kernel32.dll")]
    public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);
}
