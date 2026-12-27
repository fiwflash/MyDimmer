namespace MyDimmer.Core;

public sealed class PauseFlags
{
    public bool Brightness { get; set; }
    public bool Contrast { get; set; }
    public bool Temperature { get; set; }
    public bool Hdr { get; set; }
    public bool Any => Brightness || Contrast || Temperature || Hdr;

    public void Clear()
    {
        Brightness = false;
        Contrast = false;
        Temperature = false;
        Hdr = false;
    }

    public void ClearBrightnessAndContrast()
    {
        Brightness = false;
        Contrast = false;
    }
}

public enum ChangeDisposition
{
    Applied,
    Deferred,
    Refreshed,
    Released
}

public static class Handoff
{
    public const double FreshnessSeconds = 5.0;

    public static bool IsFresh(DateTime recordedUtc, DateTime nowUtc)
    {
        double age = (nowUtc - recordedUtc).TotalSeconds;
        return age >= 0 && age <= FreshnessSeconds;
    }
}

public sealed class ExternalBrightnessState
{
    public string Source { get; set; } = "";
    public int Brightness { get; set; }
    public int? AppliedBrightness { get; set; }
    public DateTime RecordedUtc { get; set; }
    public bool PendingApply { get; set; }
    public bool Blocked { get; set; }

    public bool IsFresh(DateTime nowUtc) => Handoff.IsFresh(RecordedUtc, nowUtc);

    public ExternalBrightnessState Clone() => (ExternalBrightnessState)MemberwiseClone();
}

public sealed class ExternalTemperatureState
{
    public string Source { get; set; } = "";
    public int Native { get; set; }
    public double? RequestedKelvin { get; set; }
    public int? AppliedNative { get; set; }
    public DateTime RecordedUtc { get; set; }
    public bool PendingApply { get; set; }
    public bool Blocked { get; set; }

    public bool IsFresh(DateTime nowUtc) => Handoff.IsFresh(RecordedUtc, nowUtc);

    public ExternalTemperatureState Clone() => (ExternalTemperatureState)MemberwiseClone();
}

public static class HandoffRules
{
    public static ChangeDisposition RecordCooperativeBrightness(ExternalBrightnessState state, string source, int value, DateTime nowUtc, bool blockedNow)
    {
        state.Source = source;
        state.Brightness = value;
        state.RecordedUtc = nowUtc;
        if (!blockedNow)
        {
            state.AppliedBrightness = value;
            state.PendingApply = false;
            state.Blocked = false;
            return ChangeDisposition.Applied;
        }
        state.AppliedBrightness = null;
        state.PendingApply = true;
        state.Blocked = true;
        return ChangeDisposition.Deferred;
    }

    public static void RefreshBrightness(ExternalBrightnessState state, string source, int value, DateTime nowUtc, bool blockedNow)
    {
        bool sameSource = string.Equals(state.Source, source, StringComparison.OrdinalIgnoreCase) && state.RecordedUtc != default;
        if (!sameSource)
        {
            state.AppliedBrightness = null;
            state.Blocked = false;
        }
        state.Source = source;
        state.Brightness = value;
        state.RecordedUtc = nowUtc;
        state.PendingApply = true;
        if (blockedNow)
        {
            state.Blocked = true;
            state.AppliedBrightness = null;
        }
    }

    public static void EvaluateBrightness(ExternalBrightnessState state, DateTime nowUtc, bool blockedNow)
    {
        bool fresh = state.IsFresh(nowUtc);
        if (!fresh) state.PendingApply = false;
        if (blockedNow)
        {
            state.AppliedBrightness = null;
            if (fresh && state.PendingApply) state.Blocked = true;
            return;
        }
        if (state.PendingApply && fresh && state.Blocked)
        {
            state.AppliedBrightness = state.Brightness;
            state.PendingApply = false;
            state.Blocked = false;
        }
    }

    public static ChangeDisposition RecordCooperativeTemperature(ExternalTemperatureState state, string source, int native, double? requestedKelvin, DateTime nowUtc, bool blockedNow)
    {
        state.Source = source;
        state.Native = native;
        state.RequestedKelvin = requestedKelvin;
        state.RecordedUtc = nowUtc;
        if (!blockedNow)
        {
            state.AppliedNative = native;
            state.PendingApply = false;
            state.Blocked = false;
            return ChangeDisposition.Applied;
        }
        state.AppliedNative = null;
        state.PendingApply = true;
        state.Blocked = true;
        return ChangeDisposition.Deferred;
    }

    public static void RefreshTemperature(ExternalTemperatureState state, string source, int native, double? requestedKelvin, DateTime nowUtc, bool blockedNow)
    {
        bool sameSource = string.Equals(state.Source, source, StringComparison.OrdinalIgnoreCase) && state.RecordedUtc != default;
        if (!sameSource)
        {
            state.AppliedNative = null;
            state.Blocked = false;
        }
        state.Source = source;
        state.Native = native;
        state.RequestedKelvin = requestedKelvin;
        state.RecordedUtc = nowUtc;
        state.PendingApply = true;
        if (blockedNow)
        {
            state.Blocked = true;
            state.AppliedNative = null;
        }
    }

    public static void EvaluateTemperature(ExternalTemperatureState state, DateTime nowUtc, bool blockedNow)
    {
        bool fresh = state.IsFresh(nowUtc);
        if (!fresh) state.PendingApply = false;
        if (blockedNow)
        {
            state.AppliedNative = null;
            if (fresh && state.PendingApply) state.Blocked = true;
            return;
        }
        if (state.PendingApply && fresh && state.Blocked)
        {
            state.AppliedNative = state.Native;
            state.PendingApply = false;
            state.Blocked = false;
        }
    }
}

public sealed class SystemSnapshot
{
    public DateTime Now { get; set; } = DateTime.Now;
    public double IdleSeconds { get; set; }
    public bool IsLocked { get; set; }
    public bool HasBattery { get; set; }
    public bool OnBattery { get; set; }
    public int BatteryPercent { get; set; } = -1;
    public string? ForegroundExecutable { get; set; }
    public bool ForegroundIsFullscreen { get; set; }
    public IntPtr ForegroundMonitorHandle { get; set; }
    public string? FullscreenHostDisplayId { get; set; }
    public bool ForegroundIsShell { get; set; }
    public Func<string, bool>? ProcessRunningProbe { get; set; }

    public bool IsProcessRunning(string exePath) => ProcessRunningProbe?.Invoke(exePath) ?? false;
}

public interface ISystemEnvironment
{
    SystemSnapshot Capture();
    void ResetIdleTimer();
}

public sealed class ForegroundWindowInfo
{
    public string? ExecutablePath { get; init; }
    public bool IsFullscreen { get; init; }
    public IntPtr MonitorHandle { get; init; }
    public bool IsShell { get; init; }
}

public sealed class ControlValues
{
    public int? Brightness { get; init; }
    public int? Contrast { get; init; }
    public int? Temperature { get; init; }
    public HdrMode Hdr { get; init; } = HdrMode.NoChange;

    public bool Any => Brightness.HasValue || Contrast.HasValue || Temperature.HasValue || Hdr != HdrMode.NoChange;
}

public sealed class PresetHdrOutcome
{
    public string DisplayId { get; init; } = "";
    public string Label { get; init; } = "";
    public HdrMode Requested { get; init; } = HdrMode.NoChange;
    public bool Success { get; init; }
    public bool Supported { get; init; }
    public bool Enabled { get; init; }
    public string? Error { get; init; }
}

public sealed class PresetApplyResult
{
    public int Applied { get; init; }
    public List<PresetHdrOutcome> HdrResults { get; init; } = new();
    public bool HdrFailed => HdrResults.Any(h => !h.Success);
    public string? HdrWarning => HdrFailed ? string.Join("; ", HdrResults.Where(h => !h.Success).Select(h => $"{h.Label}: {h.Error ?? "HDR change failed"}")) : null;
}

public enum AppRuleTier
{
    None,
    Foreground,
    Fullscreen,
    Running
}

public sealed record AppRuleMatch(AppRule Rule, AppRuleTier Tier);

public sealed record TriggerMatch(TriggerCondition Condition, TriggerRuleConfig Config, TriggerScopeSettings Scope);

public sealed class DisplayEvaluation
{
    public string DisplayId { get; init; } = "";
    public int BaselineBrightness { get; init; }
    public int BaselineContrast { get; init; }
    public int BaselineTemperature { get; init; }
    public int Brightness { get; set; }
    public int Contrast { get; set; }
    public int Temperature { get; set; }
    public bool UseHardwareForBrightness { get; set; }
    public PauseFlags Pauses { get; init; } = new();
    public Schedule? Schedule { get; set; }
    public ControlValues? ScheduleValues { get; set; }
    public AppRuleMatch? AppRule { get; set; }
    public ControlValues? AppRuleValues { get; set; }
    public TriggerMatch? Trigger { get; set; }
    public List<string> Sources { get; init; } = new();
    public bool ScheduleActive => Schedule != null;
    public bool PerAppActive => AppRule != null;
    public bool RuleOwnsBrightness { get; set; }
    public bool ScheduleOwnsBrightness { get; set; }
    public bool PerAppOwnsBrightness { get; set; }
    public bool TriggerOwnsBrightness { get; set; }
    public bool RuleOwnsTemperature { get; set; }
    public string TemperatureOwner { get; set; } = "saved";
    public HdrMode RuleHdr { get; set; } = HdrMode.NoChange;
    public bool RuleOwnsHdr { get; set; }
    public bool ExternalBrightnessActive { get; set; }
    public int? ExternalBrightness { get; set; }
    public string? ExternalBrightnessSource { get; set; }
    public bool ExternalTemperatureActive { get; set; }
    public int? ExternalTemperature { get; set; }
    public string? ExternalTemperatureSource { get; set; }
}

public static class LevelsRules
{
    public static string FormatMinutes(int minutes)
    {
        int m = ((minutes % 1440) + 1440) % 1440;
        return $"{m / 60:00}:{m % 60:00}";
    }

    public static string DescribeLevels(LevelsData levels, AppSettings settings)
    {
        if (levels.UsePreset)
        {
            var preset = settings.Presets.FirstOrDefault(p => p.Id == levels.PresetId);
            return preset != null ? $"Preset: {preset.Name}" : "Preset: (missing)";
        }
        var parts = new List<string>();
        if (levels.IncludeBrightness) parts.Add($"Brightness {levels.Brightness}%");
        if (levels.IncludeContrast) parts.Add($"Contrast {levels.Contrast}%");
        if (levels.IncludeTemperature) parts.Add($"Temperature {TemperatureMath.Label(levels.Temperature)}");
        return parts.Count == 0 ? "No levels" : string.Join(", ", parts);
    }
}
