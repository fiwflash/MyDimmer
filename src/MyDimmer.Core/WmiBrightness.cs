using System.Management;

namespace MyDimmer.Core;

internal static class WmiBrightness
{
    public sealed record WmiMonitorInfo(string InstanceName, int CurrentBrightness);

    public static List<WmiMonitorInfo> Probe()
    {
        var result = new List<WmiMonitorInfo>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
            foreach (ManagementObject obj in searcher.Get())
            {
                string instance = obj["InstanceName"]?.ToString() ?? "";
                int current = obj["CurrentBrightness"] != null ? Convert.ToInt32(obj["CurrentBrightness"]) : 0;
                if (!string.IsNullOrWhiteSpace(instance))
                {
                    result.Add(new WmiMonitorInfo(instance, Math.Clamp(current, 0, 100)));
                }
                obj.Dispose();
            }
        }
        catch
        {
        }
        return result;
    }

    public static bool TrySet(string instanceName, int brightness)
    {
        byte value = (byte)Math.Clamp(brightness, 0, 100);
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE");
            foreach (ManagementObject obj in searcher.Get())
            {
                string instance = obj["InstanceName"]?.ToString() ?? "";
                if (string.Equals(instance, instanceName, StringComparison.OrdinalIgnoreCase))
                {
                    object? result = obj.InvokeMethod("WmiSetBrightness", new object[] { 1u, value });
                    uint rc = result == null ? 1u : Convert.ToUInt32(result);
                    obj.Dispose();
                    return rc == 0;
                }
                obj.Dispose();
            }
        }
        catch
        {
        }
        return false;
    }

    public static bool MatchesDevice(string wmiInstance, string deviceId)
    {
        string prefix = DevicePrefix(deviceId);
        return prefix.Length > 0 && wmiInstance.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static string DevicePrefix(string deviceId)
    {
        string normalized = deviceId.Replace("\\\\?\\", "").Replace('#', '\\');
        int guid = normalized.IndexOf('{');
        if (guid >= 0) normalized = normalized[..guid];
        normalized = normalized.TrimEnd('\\');
        return normalized;
    }
}
