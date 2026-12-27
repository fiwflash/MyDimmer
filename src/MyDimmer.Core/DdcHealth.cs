using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyDimmer.Core;

public sealed class DisplayDdcHealth
{
    public string DisplayId { get; set; } = "";
    public string Label { get; set; } = "";
    public string Model { get; set; } = "";
    public string Adapter { get; set; } = "";
    public bool HardwareAvailable { get; set; }
    public string HardwareKind { get; set; } = "none";
    public bool CanReadDdc { get; set; }
    public bool DdcFailed { get; set; }
    public int HardwareMin { get; set; }
    public int HardwareMax { get; set; } = 100;
    public int? OriginalHardwareValue { get; set; }
    public string? DdcWritePath { get; set; }
    public string? CapabilitiesSummary { get; set; }
    public bool? CapabilitiesAvailable { get; set; }
    public int AdvertisedVcpCount { get; set; }

    public DateTime? LastProbeUtc { get; set; }
    public DateTime? LastCheckUtc { get; set; }
    public DateTime? LastReadUtc { get; set; }
    public DateTime? LastWriteUtc { get; set; }
    public DateTime? LastErrorUtc { get; set; }

    public int KnownGoodCount { get; set; }
    public int ReadSuccessCount { get; set; }
    public int ReadFailureCount { get; set; }
    public int WriteSuccessCount { get; set; }
    public int WriteFailureCount { get; set; }
    public int TimeoutCount { get; set; }
    public int ConsecutiveFailures { get; set; }
    public int ChecksRun { get; set; }

    public double? LastReadLatencyMs { get; set; }
    public double? AverageReadLatencyMs { get; set; }
    public double? MaxReadLatencyMs { get; set; }
    public double? LastHealthCheckLatencyMs { get; set; }
    public int? LastHealthCheckValue { get; set; }
    public int? LastHealthCheckMax { get; set; }

    public int HealthScore { get; set; }
    public string HealthGrade { get; set; } = "Unknown";
    public string? LastError { get; set; }
}

public sealed class DdcHealthFile
{
    public int Version { get; set; } = 1;
    public DateTime UpdatedUtc { get; set; }
    public Dictionary<string, DisplayDdcHealth> Displays { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public static class DdcHealthMath
{
    public static (int Score, string Grade) Evaluate(DisplayDdcHealth h)
    {
        if (!h.HardwareAvailable)
        {
            return (0, "Unavailable");
        }
        if (!string.Equals(h.HardwareKind, "ddc", StringComparison.OrdinalIgnoreCase))
        {
            return (70, "WMI fallback");
        }
        int score = 100;
        if (h.DdcFailed) score -= 35;
        score -= Math.Min(30, h.ConsecutiveFailures * 10);
        int totalReads = h.ReadSuccessCount + h.ReadFailureCount;
        if (totalReads >= 3)
        {
            double failureRatio = h.ReadFailureCount / (double)totalReads;
            if (failureRatio > 0.5) score -= 30;
            else if (failureRatio > 0.2) score -= 18;
            else if (failureRatio > 0.05) score -= 8;
        }
        int totalWrites = h.WriteSuccessCount + h.WriteFailureCount;
        if (totalWrites >= 2)
        {
            double failureRatio = h.WriteFailureCount / (double)totalWrites;
            if (failureRatio > 0.5) score -= 20;
            else if (failureRatio > 0.2) score -= 10;
        }
        if (h.TimeoutCount > 0) score -= Math.Min(15, h.TimeoutCount * 5);
        double? latency = h.AverageReadLatencyMs ?? h.LastHealthCheckLatencyMs;
        if (latency.HasValue)
        {
            if (latency.Value > 500) score -= 22;
            else if (latency.Value > 250) score -= 14;
            else if (latency.Value > 120) score -= 7;
        }
        if (h.CapabilitiesAvailable == false) score -= 5;
        if (!h.CanReadDdc && h.KnownGoodCount == 0) score -= 15;
        score = Math.Clamp(score, 0, 100);
        string grade = score >= 90 ? "Excellent" : score >= 75 ? "Good" : score >= 55 ? "Fair" : "Poor";
        return (score, grade);
    }

    public static string Recommendation(DisplayDdcHealth h)
    {
        if (!h.HardwareAvailable) return "No hardware brightness path detected; software dimming is used.";
        if (!string.Equals(h.HardwareKind, "ddc", StringComparison.OrdinalIgnoreCase)) return "WMI backlight is active; DDC/CI VCP commands are unavailable on this path.";
        if (h.DdcFailed || h.ConsecutiveFailures >= 2) return "Hardware writes are failing. Check the cable/adapter, disable other DDC tools, then try hardware again.";
        if (h.CapabilitiesAvailable == false) return "The monitor did not return a DDC capabilities string. Basic brightness should still work, but VCP support is advisory only.";
        if (h.HealthScore >= 90) return "DDC/CI responds quickly and reliably on this display.";
        if (h.HealthScore >= 75) return "DDC/CI is usable with occasional latency or missing capability data.";
        return "DDC/CI responses look unreliable. Prefer Hardware + software or Software only if brightness writes fail.";
    }
}

public sealed class DdcHealthStore
{
    private readonly object _sync = new();
    private readonly bool _persist;
    private DdcHealthFile _file;

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string FilePath { get; }
    public string DirectoryPath { get; }

    public DdcHealthStore(string? directory = null, bool persist = true)
    {
        _persist = persist;
        DirectoryPath = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name);
        FilePath = Path.Combine(DirectoryPath, "DdcHealth.json");
        _file = LoadFile();
    }

    private DdcHealthFile LoadFile()
    {
        if (!_persist || !File.Exists(FilePath)) return new DdcHealthFile();
        try
        {
            string json = File.ReadAllText(FilePath);
            var loaded = JsonSerializer.Deserialize<DdcHealthFile>(json, JsonOptions);
            if (loaded == null) return new DdcHealthFile();
            loaded.Displays ??= new(StringComparer.OrdinalIgnoreCase);
            return loaded;
        }
        catch
        {
            return new DdcHealthFile();
        }
    }

    public DisplayDdcHealth Get(string displayId)
    {
        lock (_sync)
        {
            if (!_file.Displays.TryGetValue(displayId, out var entry))
            {
                entry = new DisplayDdcHealth { DisplayId = displayId };
                _file.Displays[displayId] = entry;
            }
            return Clone(entry);
        }
    }

    public DisplayDdcHealth Update(string displayId, Action<DisplayDdcHealth> mutate)
    {
        DisplayDdcHealth snapshot;
        lock (_sync)
        {
            if (!_file.Displays.TryGetValue(displayId, out var entry))
            {
                entry = new DisplayDdcHealth { DisplayId = displayId };
                _file.Displays[displayId] = entry;
            }
            mutate(entry);
            var (score, grade) = DdcHealthMath.Evaluate(entry);
            entry.HealthScore = score;
            entry.HealthGrade = grade;
            _file.UpdatedUtc = DateTime.UtcNow;
            snapshot = Clone(entry);
            SaveLocked();
        }
        return snapshot;
    }

    public void ResetStatistics(string displayId)
    {
        Update(displayId, entry =>
        {
            entry.KnownGoodCount = 0;
            entry.ReadSuccessCount = 0;
            entry.ReadFailureCount = 0;
            entry.WriteSuccessCount = 0;
            entry.WriteFailureCount = 0;
            entry.TimeoutCount = 0;
            entry.ConsecutiveFailures = 0;
            entry.ChecksRun = 0;
            entry.LastReadLatencyMs = null;
            entry.AverageReadLatencyMs = null;
            entry.MaxReadLatencyMs = null;
            entry.LastHealthCheckLatencyMs = null;
            entry.LastHealthCheckValue = null;
            entry.LastHealthCheckMax = null;
            entry.LastError = null;
            entry.LastErrorUtc = null;
            entry.LastCheckUtc = null;
        });
    }

    public void Save()
    {
        lock (_sync)
        {
            SaveLocked();
        }
    }

    private void SaveLocked()
    {
        if (!_persist) return;
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            string json = JsonSerializer.Serialize(_file, JsonOptions);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, json);
            if (File.Exists(FilePath)) File.Replace(temp, FilePath, null, ignoreMetadataErrors: true);
            else File.Move(temp, FilePath);
        }
        catch
        {
        }
    }

    private static DisplayDdcHealth Clone(DisplayDdcHealth entry)
    {
        return new DisplayDdcHealth
        {
            DisplayId = entry.DisplayId,
            Label = entry.Label,
            Model = entry.Model,
            Adapter = entry.Adapter,
            HardwareAvailable = entry.HardwareAvailable,
            HardwareKind = entry.HardwareKind,
            CanReadDdc = entry.CanReadDdc,
            DdcFailed = entry.DdcFailed,
            HardwareMin = entry.HardwareMin,
            HardwareMax = entry.HardwareMax,
            OriginalHardwareValue = entry.OriginalHardwareValue,
            DdcWritePath = entry.DdcWritePath,
            CapabilitiesSummary = entry.CapabilitiesSummary,
            CapabilitiesAvailable = entry.CapabilitiesAvailable,
            AdvertisedVcpCount = entry.AdvertisedVcpCount,
            LastProbeUtc = entry.LastProbeUtc,
            LastCheckUtc = entry.LastCheckUtc,
            LastReadUtc = entry.LastReadUtc,
            LastWriteUtc = entry.LastWriteUtc,
            LastErrorUtc = entry.LastErrorUtc,
            KnownGoodCount = entry.KnownGoodCount,
            ReadSuccessCount = entry.ReadSuccessCount,
            ReadFailureCount = entry.ReadFailureCount,
            WriteSuccessCount = entry.WriteSuccessCount,
            WriteFailureCount = entry.WriteFailureCount,
            TimeoutCount = entry.TimeoutCount,
            ConsecutiveFailures = entry.ConsecutiveFailures,
            ChecksRun = entry.ChecksRun,
            LastReadLatencyMs = entry.LastReadLatencyMs,
            AverageReadLatencyMs = entry.AverageReadLatencyMs,
            MaxReadLatencyMs = entry.MaxReadLatencyMs,
            LastHealthCheckLatencyMs = entry.LastHealthCheckLatencyMs,
            LastHealthCheckValue = entry.LastHealthCheckValue,
            LastHealthCheckMax = entry.LastHealthCheckMax,
            HealthScore = entry.HealthScore,
            HealthGrade = entry.HealthGrade,
            LastError = entry.LastError
        };
    }
}
