namespace MyDimmer.Core;

public sealed class BuiltInPresetTemplate
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Icon { get; init; } = "sliders";
    public HdrMode Hdr { get; init; } = HdrMode.NoChange;
    public int Brightness { get; init; } = 100;
    public int Contrast { get; init; } = 50;
    public int Temperature { get; init; }
}

public static class BuiltInPresets
{
    public const int Version = 1;

    public static readonly IReadOnlyList<BuiltInPresetTemplate> Catalog = new[]
    {
        new BuiltInPresetTemplate
        {
            Id = "ps_builtin_eye_comfort",
            Name = "Eye Comfort",
            Description = "Warm, soft light for long browsing and work sessions.",
            Icon = "eye",
            Hdr = HdrMode.Off,
            Brightness = 65,
            Contrast = 45,
            Temperature = -35
        },
        new BuiltInPresetTemplate
        {
            Id = "ps_builtin_cinema",
            Name = "Cinema & Media",
            Description = "Full brightness, neutral color, and HDR on for the best picture.",
            Icon = "play",
            Hdr = HdrMode.On,
            Brightness = 100,
            Contrast = 50,
            Temperature = 0
        },
        new BuiltInPresetTemplate
        {
            Id = "ps_builtin_gaming",
            Name = "Gaming",
            Description = "Clear, responsive balance with a slightly cool tint and HDR off.",
            Icon = "game",
            Hdr = HdrMode.Off,
            Brightness = 85,
            Contrast = 55,
            Temperature = 5
        }
    };

    public static BuiltInPresetTemplate? FindTemplate(string presetId) =>
        Catalog.FirstOrDefault(t => string.Equals(t.Id, presetId, StringComparison.OrdinalIgnoreCase));

    public static PresetDisplay CreateDisplay(string displayId, BuiltInPresetTemplate template) => new()
    {
        DisplayId = displayId,
        Included = true,
        IncludeBrightness = true,
        Brightness = template.Brightness,
        IncludeContrast = true,
        Contrast = template.Contrast,
        IncludeTemperature = true,
        Temperature = template.Temperature,
        Hdr = template.Hdr
    };

    public static bool EnsureSeeded(AppSettings settings)
    {
        if (settings.BuiltInPresetsVersion >= Version) return false;
        var existingIds = settings.Presets.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = settings.Presets.Select(p => p.Name).ToList();
        var added = new List<Preset>();
        foreach (var template in Catalog)
        {
            if (existingIds.Contains(template.Id)) continue;
            var preset = new Preset
            {
                Id = template.Id,
                Name = UniqueName(template.Name, names),
                Description = template.Description,
                BuiltIn = true,
                Icon = template.Icon
            };
            names.Add(preset.Name);
            foreach (var display in settings.Displays)
            {
                preset.Displays.Add(CreateDisplay(display.Id, template));
            }
            added.Add(preset);
        }
        if (added.Count > 0)
        {
            settings.Presets.InsertRange(0, added);
        }
        settings.BuiltInPresetsVersion = Version;
        return true;
    }

    public static bool EnsureDisplays(AppSettings settings)
    {
        bool changed = false;
        foreach (var preset in settings.Presets)
        {
            if (!preset.BuiltIn) continue;
            var template = FindTemplate(preset.Id);
            if (template == null) continue;
            var known = preset.Displays.Select(d => d.DisplayId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var display in settings.Displays)
            {
                if (string.IsNullOrWhiteSpace(display.Id) || known.Contains(display.Id)) continue;
                preset.Displays.Add(CreateDisplay(display.Id, template));
                known.Add(display.Id);
                changed = true;
            }
        }
        return changed;
    }

    private static string UniqueName(string baseName, IReadOnlyCollection<string> existing)
    {
        var set = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!set.Contains(baseName)) return baseName;
        string candidate = baseName + " (built-in)";
        if (!set.Contains(candidate)) return candidate;
        for (int i = 2; i < 1000; i++)
        {
            candidate = $"{baseName} (built-in {i})";
            if (!set.Contains(candidate)) return candidate;
        }
        return baseName + " (built-in)";
    }
}
