using System.Text.Json.Serialization;

namespace MyDimmer.Core;

public static class Scopes
{
    public const string All = "__ALL__";
}

public enum DimmingMode
{
    HardwareOnly,
    HardwareSoftware,
    SoftwareOnly
}

public enum HdrMode
{
    NoChange,
    On,
    Off
}

public enum TriggerCondition
{
    Idle,
    Lock,
    LowBattery,
    Battery
}

public enum HotkeyAction
{
    BrightnessUp,
    BrightnessDown,
    SetBrightness,
    ContrastUp,
    ContrastDown,
    SetContrast,
    ResetLevels,
    Warmer,
    Cooler,
    SetTemperature,
    ApplyPreset,
    ShowHideWindow,
    CycleDisplays,
    ResumeAutomation
}

public sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public bool DefaultsInitialized { get; set; }
    public int BuiltInPresetsVersion { get; set; }
    public List<DisplaySetting> Displays { get; set; } = new();
    public List<LinkedGroup> LinkedGroups { get; set; } = new();
    public List<Preset> Presets { get; set; } = new();
    public List<Schedule> Schedules { get; set; } = new();
    public List<AppRule> AppRules { get; set; } = new();
    public TriggerSettings Triggers { get; set; } = new();
    public List<HotkeyBinding> Hotkeys { get; set; } = new();
    public GeneralSettings General { get; set; } = new();
    public string? LastSelectedTargetId { get; set; }
    public string? LastSettingsTab { get; set; }
}

public sealed class DisplaySetting
{
    public string Id { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public string Label { get; set; } = "";
    public string Model { get; set; } = "";
    public string Adapter { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public DimmingMode Mode { get; set; } = DimmingMode.SoftwareOnly;
    public int Brightness { get; set; } = 100;
    public int Contrast { get; set; } = 50;
    public int Temperature { get; set; }
    public bool SoftwarePaused { get; set; }
    public DateTime? LastSeenUtc { get; set; }
}

public sealed class LinkedGroup
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> DisplayIds { get; set; } = new();
}

public sealed class Preset
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool BuiltIn { get; set; }
    public string Icon { get; set; } = "sliders";
    public List<PresetDisplay> Displays { get; set; } = new();
}

public sealed class PresetDisplay
{
    public string DisplayId { get; set; } = "";
    public bool Included { get; set; } = true;
    public bool IncludeBrightness { get; set; } = true;
    public int Brightness { get; set; } = 100;
    public bool IncludeContrast { get; set; }
    public int Contrast { get; set; } = 50;
    public bool IncludeTemperature { get; set; }
    public int Temperature { get; set; }
    public HdrMode Hdr { get; set; } = HdrMode.NoChange;
}

public sealed class LevelsData
{
    public bool UsePreset { get; set; }
    public string? PresetId { get; set; }
    public bool IncludeBrightness { get; set; } = true;
    public int Brightness { get; set; } = 50;
    public bool IncludeContrast { get; set; }
    public int Contrast { get; set; } = 50;
    public bool IncludeTemperature { get; set; }
    public int Temperature { get; set; }

    public LevelsData Clone() => (LevelsData)MemberwiseClone();
}

public sealed class Schedule
{
    public string Id { get; set; } = "";
    public string TargetId { get; set; } = Scopes.All;
    public bool Enabled { get; set; } = true;
    public int StartMinute { get; set; } = 20 * 60;
    public int EndMinute { get; set; } = 6 * 60;
    public LevelsData Levels { get; set; } = new();
}

public sealed class AppRule
{
    public string Id { get; set; } = "";
    public string TargetId { get; set; } = Scopes.All;
    public bool Enabled { get; set; } = true;
    public string ExecutablePath { get; set; } = "";
    public bool FullscreenOnly { get; set; }
    public bool HostOnly { get; set; }
    public LevelsData Levels { get; set; } = new();
}

public sealed class TriggerRuleConfig
{
    public bool Enabled { get; set; }
    public int Brightness { get; set; } = 20;
    public bool ContrastEnabled { get; set; }
    public int Contrast { get; set; } = 50;
    public bool TemperatureEnabled { get; set; }
    public int Temperature { get; set; }
    public int DelaySeconds { get; set; } = 300;
    public int ThresholdPercent { get; set; } = 20;
    public bool UseHardwareBrightness { get; set; }

    public TriggerRuleConfig Clone() => (TriggerRuleConfig)MemberwiseClone();
}

public sealed class TriggerScopeSettings
{
    public string TargetId { get; set; } = Scopes.All;
    public TriggerRuleConfig Idle { get; set; } = new();
    public TriggerRuleConfig Lock { get; set; } = new();
    public TriggerRuleConfig LowBattery { get; set; } = new();
    public TriggerRuleConfig Battery { get; set; } = new();

    public TriggerRuleConfig Get(TriggerCondition condition) => condition switch
    {
        TriggerCondition.Idle => Idle,
        TriggerCondition.Lock => Lock,
        TriggerCondition.LowBattery => LowBattery,
        TriggerCondition.Battery => Battery,
        _ => Idle
    };

    public TriggerScopeSettings Clone() => new()
    {
        TargetId = TargetId,
        Idle = Idle.Clone(),
        Lock = Lock.Clone(),
        LowBattery = LowBattery.Clone(),
        Battery = Battery.Clone()
    };
}

public sealed class TriggerSettings
{
    public List<TriggerScopeSettings> Scopes { get; set; } = new() { new TriggerScopeSettings() };
    public List<TriggerCondition> PriorityOrder { get; set; } = new()
    {
        TriggerCondition.Lock,
        TriggerCondition.Idle,
        TriggerCondition.LowBattery,
        TriggerCondition.Battery
    };

    [JsonIgnore]
    public TriggerScopeSettings AllScope
    {
        get
        {
            var scope = Scopes.FirstOrDefault(s => s.TargetId == MyDimmer.Core.Scopes.All);
            if (scope == null)
            {
                scope = new TriggerScopeSettings();
                Scopes.Insert(0, scope);
            }
            return scope;
        }
    }
}

public sealed class HotkeyBinding
{
    public string Id { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public int Modifiers { get; set; }
    public int Key { get; set; }
    public HotkeyAction Action { get; set; } = HotkeyAction.BrightnessUp;
    public string TargetId { get; set; } = Scopes.All;
    public int Value { get; set; } = 10;
    public string? PresetId { get; set; }
}

public sealed class GeneralSettings
{
    public bool StartWithWindows { get; set; }
    public bool StartInTray { get; set; }
    public bool ShowTrayIcon { get; set; } = true;
    public bool AutoHideFromTray { get; set; }
    public bool BriefFeedbackEnabled { get; set; } = true;
    public int HudSeconds { get; set; } = 3;
    public bool ReapplyOnLaunch { get; set; } = true;
    public bool RestoreHardwareOnExit { get; set; } = true;
    public bool RestoreSoftwareOnExit { get; set; } = true;
    public bool KeepBrightnessDifferences { get; set; } = true;
    public bool ExtraGammaGuard { get; set; }
    public bool UseEnhancedSoftwareDimming { get; set; }
    public bool EnableSchedules { get; set; } = true;
    public bool EnableAppRules { get; set; } = true;
    public bool EnableTriggers { get; set; } = true;
    public bool EnableHotkeys { get; set; } = true;
    public bool LocalAutomationEnabled { get; set; } = true;
    public string Theme { get; set; } = "System";
    public double WindowOpacity { get; set; } = 1.0;
    public bool AlwaysOnTop { get; set; }
    public bool ShowBrightness { get; set; } = true;
    public bool ShowContrast { get; set; } = true;
    public bool ShowTemperature { get; set; } = true;
    public bool ShowDisplays { get; set; } = true;
    public bool ShowPresets { get; set; } = true;
    public bool ShowAutomationStatus { get; set; } = true;
}

public sealed class HotkeyValidationResult
{
    public bool IsValid { get; init; }
    public string? Error { get; init; }

    public static HotkeyValidationResult Ok() => new() { IsValid = true };
    public static HotkeyValidationResult Fail(string error) => new() { IsValid = false, Error = error };
}
