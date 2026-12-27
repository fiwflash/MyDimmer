using System.Globalization;
using System.Text.RegularExpressions;

namespace MyDimmer.Core;

public enum VcpCodeType
{
    Continuous,
    NonContinuous,
    ReadOnly
}

public sealed class VcpFeatureInfo
{
    public byte Code { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public VcpCodeType Type { get; init; }
    public bool Writable { get; init; }
    public bool HighImpact { get; init; }
    public bool MultiTargetAllowed { get; init; }
    public bool VerifySkippedAfterWrite { get; init; }
    public bool ListedInCatalog { get; init; } = true;
    public List<string> Aliases { get; init; } = new();
    public Dictionary<string, int> NamedValues { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public string CodeHex => VcpCatalog.Hex(Code);
    public string TypeName => Type switch
    {
        VcpCodeType.Continuous => "continuous",
        VcpCodeType.NonContinuous => "nonContinuous",
        _ => "readOnly"
    };
}

public static class VcpCatalog
{
    public const byte BrightnessCode = 0x10;

    private static readonly Dictionary<string, int> InputSourceValues = new(StringComparer.OrdinalIgnoreCase)
    {
        ["vga1"] = 0x01,
        ["vga2"] = 0x02,
        ["dvi1"] = 0x03,
        ["dvi2"] = 0x04,
        ["dp1"] = 0x0F,
        ["dp2"] = 0x10,
        ["hdmi1"] = 0x11,
        ["hdmi2"] = 0x12
    };

    public static readonly IReadOnlyList<VcpFeatureInfo> Features = new List<VcpFeatureInfo>
    {
        new()
        {
            Code = BrightnessCode,
            Name = "brightness",
            Description = "raw hardware brightness",
            Type = VcpCodeType.Continuous,
            Writable = true,
            HighImpact = false,
            MultiTargetAllowed = true,
            ListedInCatalog = false
        },
        new()
        {
            Code = 0x12,
            Name = "ddc-contrast",
            Aliases = { "hardware-contrast" },
            Description = "hardware contrast",
            Type = VcpCodeType.Continuous,
            Writable = true,
            HighImpact = false,
            MultiTargetAllowed = true
        },
        new()
        {
            Code = 0x14,
            Name = "color-preset",
            Aliases = { "preset", "color" },
            Description = "color preset",
            Type = VcpCodeType.NonContinuous,
            Writable = true,
            HighImpact = true
        },
        new()
        {
            Code = 0x16,
            Name = "red-gain",
            Description = "red gain",
            Type = VcpCodeType.Continuous,
            Writable = true,
            HighImpact = true
        },
        new()
        {
            Code = 0x18,
            Name = "green-gain",
            Description = "green gain",
            Type = VcpCodeType.Continuous,
            Writable = true,
            HighImpact = true
        },
        new()
        {
            Code = 0x1A,
            Name = "blue-gain",
            Description = "blue gain",
            Type = VcpCodeType.Continuous,
            Writable = true,
            HighImpact = true
        },
        new()
        {
            Code = 0x60,
            Name = "input-source",
            Aliases = { "input" },
            Description = "input source",
            Type = VcpCodeType.NonContinuous,
            Writable = true,
            HighImpact = true,
            VerifySkippedAfterWrite = true,
            NamedValues = new Dictionary<string, int>(InputSourceValues, StringComparer.OrdinalIgnoreCase)
        },
        new()
        {
            Code = 0x62,
            Name = "volume",
            Aliases = { "audio-volume" },
            Description = "monitor audio volume",
            Type = VcpCodeType.Continuous,
            Writable = true,
            HighImpact = false,
            MultiTargetAllowed = true
        },
        new()
        {
            Code = 0x8D,
            Name = "mute",
            Aliases = { "audio-mute" },
            Description = "audio mute / screen blank",
            Type = VcpCodeType.NonContinuous,
            Writable = true,
            HighImpact = true
        },
        new()
        {
            Code = 0xC0,
            Name = "usage-time",
            Description = "display usage time",
            Type = VcpCodeType.ReadOnly,
            Writable = false
        },
        new()
        {
            Code = 0xD6,
            Name = "power-mode",
            Aliases = { "power" },
            Description = "monitor power mode",
            Type = VcpCodeType.NonContinuous,
            Writable = true,
            HighImpact = true,
            VerifySkippedAfterWrite = true
        },
        new()
        {
            Code = 0xDF,
            Name = "mccs-version",
            Aliases = { "vcp-version" },
            Description = "MCCS/VCP version",
            Type = VcpCodeType.ReadOnly,
            Writable = false
        }
    };

    private static readonly Dictionary<byte, VcpFeatureInfo> ByCode = Features.ToDictionary(f => f.Code);

    public static IEnumerable<VcpFeatureInfo> ListedFeatures => Features.Where(f => f.ListedInCatalog);

    public static VcpFeatureInfo? Resolve(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string trimmed = text.Trim();
        if (TryParseCode(trimmed, out byte numeric))
        {
            return ByCode.TryGetValue(numeric, out var known) ? known : null;
        }
        foreach (var feature in Features)
        {
            if (string.Equals(feature.Name, trimmed, StringComparison.OrdinalIgnoreCase)) return feature;
            if (feature.Aliases.Any(a => string.Equals(a, trimmed, StringComparison.OrdinalIgnoreCase))) return feature;
        }
        return null;
    }

    public static bool TryParseCode(string text, out byte code)
    {
        code = 0;
        string trimmed = text.Trim();
        if (trimmed.Length == 0) return false;
        try
        {
            if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                if (!int.TryParse(trimmed[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int hex)) return false;
                if (hex < 0 || hex > 0xFF) return false;
                code = (byte)hex;
                return true;
            }
            if (trimmed.All(char.IsDigit) && int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out int dec))
            {
                if (dec < 0 || dec > 0xFF) return false;
                code = (byte)dec;
                return true;
            }
        }
        catch
        {
            return false;
        }
        return false;
    }

    public static bool TryParseValue(VcpFeatureInfo feature, string? text, out int value, out string? error)
    {
        value = 0;
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "A VCP value is required.";
            return false;
        }
        string trimmed = text.Trim();
        if (feature.NamedValues.TryGetValue(trimmed, out int named))
        {
            value = named;
            return true;
        }
        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            if (!int.TryParse(trimmed[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int hex))
            {
                error = $"Invalid value '{text}' for {feature.Name}.";
                return false;
            }
            value = hex;
        }
        else if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dec))
        {
            value = dec;
        }
        else
        {
            error = feature.NamedValues.Count > 0
                ? $"Invalid value '{text}' for {feature.Name}. Use a number or one of: {string.Join(", ", feature.NamedValues.Keys)}."
                : $"Invalid value '{text}' for {feature.Name}. Use a decimal number or 0x-prefixed hexadecimal value.";
            return false;
        }
        if (value < 0 || value > 0xFFFF)
        {
            error = $"Value for {feature.Name} must be between 0 and 0xFFFF.";
            return false;
        }
        return true;
    }

    public static string Hex(int value) => "0x" + value.ToString("X", CultureInfo.InvariantCulture);
}

public static class VcpCapabilities
{
    private static readonly Regex VcpStart = new(@"vcp\s*\(", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static HashSet<byte>? Parse(string? capabilities)
    {
        if (string.IsNullOrWhiteSpace(capabilities)) return null;
        var match = VcpStart.Match(capabilities);
        if (!match.Success) return null;
        int start = match.Index + match.Length;
        int depth = 1;
        int end = capabilities.Length;
        for (int i = start; i < capabilities.Length; i++)
        {
            char c = capabilities[i];
            if (c == '(') depth++;
            else if (c == ')')
            {
                depth--;
                if (depth == 0)
                {
                    end = i;
                    break;
                }
            }
        }
        var set = new HashSet<byte>();
        var token = new System.Text.StringBuilder();
        int nested = 0;
        void Flush()
        {
            if (nested == 0 && token.Length > 0)
            {
                if (int.TryParse(token.ToString(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code) && code >= 0 && code <= 0xFF)
                {
                    set.Add((byte)code);
                }
            }
            token.Clear();
        }
        for (int i = start; i < end; i++)
        {
            char c = capabilities[i];
            if (c == '(')
            {
                Flush();
                nested++;
            }
            else if (c == ')')
            {
                Flush();
                if (nested > 0) nested--;
            }
            else if (nested > 0)
            {
                continue;
            }
            else if (char.IsWhiteSpace(c))
            {
                Flush();
            }
            else
            {
                token.Append(c);
            }
        }
        Flush();
        return set;
    }
}
