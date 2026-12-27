using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyDimmer.Core;

public static class AppInfo
{
    public const string Name = "MyDimmer";
    public const string Version = "1.0.0";
    public const string PipeName = "MyDimmer.Pipe.v1";
    public const string MutexName = "Local\\MyDimmer.SingleInstance";
    public const int ApiVersion = 1;
    public const string ApiRevision = "1.2";
    public static readonly string[] Capabilities =
    {
        "temperature",
        "temperature-kelvin",
        "external-temperature",
        "external-brightness",
        "presets",
        "list-presets",
        "resume-automation",
        "vcp",
        "watch",
        "hdr"
    };
    public static readonly string[] ValidThemes = { "System", "Light", "Dark", "Midnight", "Botanical Forest", "Botanical Light", "Dusk" };
}

public sealed class SettingsStore
{
    public string FilePath { get; }
    public string DirectoryPath { get; }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public SettingsStore(string? directory = null)
    {
        DirectoryPath = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name);
        FilePath = Path.Combine(DirectoryPath, "settings.json");
    }

    public AppSettings Load()
    {
        if (!File.Exists(FilePath))
        {
            return CreateDefault();
        }
        try
        {
            string json = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (settings == null) return CreateDefault();
            Normalize(settings);
            return settings;
        }
        catch (Exception)
        {
            try
            {
                File.Copy(FilePath, FilePath + ".corrupt", overwrite: true);
            }
            catch
            {
            }
            return CreateDefault();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(DirectoryPath);
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        string temp = FilePath + ".tmp";
        File.WriteAllText(temp, json);
        if (File.Exists(FilePath))
        {
            File.Replace(temp, FilePath, null, ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(temp, FilePath);
        }
    }

    public static AppSettings CreateDefault()
    {
        var settings = new AppSettings();
        Normalize(settings);
        return settings;
    }

    public static AppSettings Clone(AppSettings settings)
    {
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        var clone = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? CreateDefault();
        Normalize(clone);
        return clone;
    }

    public static void Normalize(AppSettings settings)
    {
        settings.Displays ??= new();
        settings.LinkedGroups ??= new();
        settings.Presets ??= new();
        settings.Schedules ??= new();
        settings.AppRules ??= new();
        settings.Triggers ??= new TriggerSettings();
        settings.Hotkeys ??= new();
        settings.General ??= new GeneralSettings();

        settings.Displays.RemoveAll(d => string.IsNullOrWhiteSpace(d.Id));
        foreach (var display in settings.Displays)
        {
            display.Brightness = Math.Clamp(display.Brightness, 0, 100);
            display.Contrast = Math.Clamp(display.Contrast, 0, 100);
            display.Temperature = TemperatureMath.ClampNative(display.Temperature);
        }

        settings.General.WindowOpacity = Math.Clamp(settings.General.WindowOpacity, 0.4, 1.0);
        settings.General.HudSeconds = Math.Clamp(settings.General.HudSeconds, 1, 15);
        if (!AppInfo.ValidThemes.Contains(settings.General.Theme)) settings.General.Theme = "System";

        if (!settings.DefaultsInitialized)
        {
            if (settings.Hotkeys.Count == 0)
            {
                settings.Hotkeys.Add(DefaultBrightnessHotkey(HotkeyAction.BrightnessUp, 0x21, 10));
                settings.Hotkeys.Add(DefaultBrightnessHotkey(HotkeyAction.BrightnessDown, 0x22, 10));
            }
            settings.DefaultsInitialized = true;
        }

        if (settings.Triggers.Scopes.Count == 0)
        {
            settings.Triggers.Scopes.Add(new TriggerScopeSettings());
        }
        if (!settings.Triggers.Scopes.Any(s => s.TargetId == Scopes.All))
        {
            settings.Triggers.Scopes.Insert(0, new TriggerScopeSettings());
        }
        settings.Triggers.Scopes = settings.Triggers.Scopes
            .GroupBy(s => s.TargetId)
            .Select(g => g.First())
            .ToList();

        var order = settings.Triggers.PriorityOrder ?? new();
        foreach (var condition in Enum.GetValues<TriggerCondition>())
        {
            if (!order.Contains(condition)) order.Add(condition);
        }
        settings.Triggers.PriorityOrder = order.Distinct().ToList();

        foreach (var group in settings.LinkedGroups)
        {
            group.DisplayIds ??= new();
        }
        foreach (var preset in settings.Presets)
        {
            preset.Displays ??= new();
            preset.Description ??= "";
            if (string.IsNullOrWhiteSpace(preset.Icon)) preset.Icon = "sliders";
        }

        BuiltInPresets.EnsureSeeded(settings);
        BuiltInPresets.EnsureDisplays(settings);
    }

    private static HotkeyBinding DefaultBrightnessHotkey(HotkeyAction action, int key, int value) => new()
    {
        Id = "hk_" + Guid.NewGuid().ToString("N")[..12],
        Enabled = true,
        Modifiers = HotkeyManager.ModControl | HotkeyManager.ModAlt,
        Key = key,
        Action = action,
        TargetId = Scopes.All,
        Value = value
    };
}
