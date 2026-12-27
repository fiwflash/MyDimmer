using System.Text.Json;
using MyDimmer.Core;

namespace MyDimmer.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (args.Length == 0 || args.Contains("--help") || args.Contains("-h"))
        {
            PrintHelp();
            return 0;
        }
        if (args.Contains("--version"))
        {
            Console.WriteLine($"MyDimmer.Cli {AppInfo.Version}");
            return 0;
        }
        if (args.Contains("--api-version"))
        {
            if (args.Contains("--json"))
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    apiVersion = AppInfo.ApiVersion,
                    apiRevision = AppInfo.ApiRevision,
                    wireVersion = 1,
                    cliVersion = AppInfo.Version,
                    name = AppInfo.Name,
                    capabilities = AppInfo.Capabilities
                }, CliProtocol.PrettyJsonOptions));
            }
            else
            {
                Console.WriteLine($"MyDimmer local API revision {AppInfo.ApiRevision} (wire version 1), CLI {AppInfo.Version}");
            }
            return 0;
        }

        var parse = Parse(args);
        if (parse.Error != null)
        {
            return WriteParseError(parse.Error, parse.Json);
        }
        bool json = parse.Json;
        bool pretty = parse.Pretty;
        bool silent = parse.Silent;

        if (parse.Watch)
        {
            return RunWatch(parse.TimeoutMs);
        }

        CliResponse response;
        try
        {
            response = CliClient.Send(parse.Request, parse.TimeoutMs);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            response = CliResponse.Fail(2, "MyDimmer is not running or Local automation is disabled. Start MyDimmer and enable Local automation in Settings > General.", "appUnavailable");
            response.Capabilities = Array.Empty<string>();
            response.ApiRevision = "";
        }
        return WriteResponse(response, parse.Request.Command, json, pretty, silent);
    }

    private static int WriteParseError(string message, bool json)
    {
        if (json)
        {
            var error = CliResponse.Fail(1, message, "invalidArguments");
            Console.WriteLine(JsonSerializer.Serialize(error, CliProtocol.JsonOptions));
        }
        else
        {
            Console.Error.WriteLine("MyDimmer CLI error: " + message);
        }
        return 1;
    }

    private static int RunWatch(int timeoutMs)
    {
        string? lastStateJson = null;
        bool first = true;
        while (true)
        {
            CliResponse response;
            try
            {
                response = CliClient.Send(new CliRequest { Command = "get-state" }, timeoutMs);
            }
            catch (Exception)
            {
                var error = CliResponse.Fail(2, "MyDimmer is not running or Local automation is disabled. Start MyDimmer and enable Local automation in Settings > General.", "appUnavailable");
                error.Capabilities = Array.Empty<string>();
                error.ApiRevision = "";
                Console.WriteLine(JsonSerializer.Serialize(error, CliProtocol.JsonOptions));
                Console.Out.Flush();
                return 2;
            }
            if (!response.Success)
            {
                Console.WriteLine(JsonSerializer.Serialize(response, CliProtocol.JsonOptions));
                Console.Out.Flush();
                return response.ExitCode == 0 ? 5 : response.ExitCode;
            }

            var state = new Dictionary<string, object?>
            {
                ["automationInterrupted"] = response.AutomationInterrupted,
                ["displays"] = response.Displays ?? new List<object>(),
                ["linkedGroups"] = response.LinkedGroups ?? new List<object>()
            };
            string stateJson = JsonSerializer.Serialize(state, CliProtocol.JsonOptions);
            if (first || !string.Equals(stateJson, lastStateJson, StringComparison.Ordinal))
            {
                var envelope = new Dictionary<string, object?>
                {
                    ["apiVersion"] = response.ApiVersion,
                    ["apiRevision"] = response.ApiRevision,
                    ["capabilities"] = response.Capabilities,
                    ["event"] = first ? "snapshot" : "stateChanged",
                    ["timestampUtc"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
                    ["state"] = state
                };
                Console.WriteLine(JsonSerializer.Serialize(envelope, CliProtocol.JsonOptions));
                Console.Out.Flush();
                lastStateJson = stateJson;
                first = false;
            }
            Thread.Sleep(500);
        }
    }

    private sealed class ParseResult
    {
        public CliRequest Request { get; set; } = new();
        public bool Json { get; set; }
        public bool Pretty { get; set; }
        public bool Silent { get; set; }
        public bool Watch { get; set; }
        public int TimeoutMs { get; set; } = 5000;
        public string? Error { get; set; }
    }

    private static List<string> ExpandArgs(string[] args)
    {
        var expanded = new List<string>();
        foreach (string arg in args)
        {
            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                int eq = arg.IndexOf('=');
                if (eq > 2)
                {
                    expanded.Add(arg[..eq]);
                    expanded.Add(arg[(eq + 1)..]);
                    continue;
                }
            }
            expanded.Add(arg);
        }
        return expanded;
    }

    private static ParseResult Parse(string[] rawArgs)
    {
        var result = new ParseResult();
        var args = ExpandArgs(rawArgs);
        string? command = null;
        string? commandFlag = null;
        string? targetScalar = null;
        var targets = new List<string>();
        string? unit = null;
        string? source = null;
        string? name = null;
        string? brightnessMode = null;
        int? expectedBrightness = null;
        bool save = false;
        bool watch = false;
        bool force = false;
        bool? verify = null;
        var seenOptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void SetCommand(string cmd, string flag)
        {
            if (command != null)
            {
                result.Error = $"Duplicate or conflicting command flags: {commandFlag} and {flag}.";
                return;
            }
            command = cmd;
            commandFlag = flag;
        }

        bool NeedValue(int index, out string value)
        {
            value = "";
            if (index + 1 >= args.Count)
            {
                result.Error = $"Missing value after {args[index]}";
                return false;
            }
            value = args[index + 1];
            return true;
        }

        int? ParseInt(int index, string what)
        {
            if (!NeedValue(index, out string text)) return null;
            if (!int.TryParse(text, out int value))
            {
                result.Error = $"Invalid number for {what}: {text}";
                return null;
            }
            return value;
        }

        bool NoteOption(string flag)
        {
            if (!seenOptions.Add(flag))
            {
                result.Error = $"Duplicate option: {flag}";
                return false;
            }
            return true;
        }

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--json": result.Json = true; break;
                case "--pretty": result.Pretty = true; break;
                case "--silent": result.Silent = true; break;
                case "--save": save = true; break;
                case "--watch": watch = true; break;
                case "--force": force = true; break;
                case "--verify":
                    if (verify == false) { result.Error = "--verify and --no-verify cannot be combined."; return result; }
                    verify = true;
                    break;
                case "--no-verify":
                    if (verify == true) { result.Error = "--verify and --no-verify cannot be combined."; return result; }
                    verify = false;
                    break;
                case "--list-displays": SetCommand("list-displays", arg); break;
                case "--get-state": SetCommand("get-state", arg); break;
                case "--list-presets": SetCommand("list-presets", arg); break;
                case "--resume-automation": SetCommand("resume-automation", arg); break;
                case "--reset-levels": SetCommand("reset-levels", arg); break;
                case "--resume-software": SetCommand("resume-software", arg); break;
                case "--resume-temperature": SetCommand("resume-temperature", arg); break;
                case "--show-window": SetCommand("show-window", arg); break;
                case "--exit-app": SetCommand("exit-app", arg); break;
                case "--list-vcp": SetCommand("list-vcp", arg); break;
                case "--target":
                {
                    if (!NeedValue(i, out string value)) return result;
                    i++;
                    targets.Add(value);
                    break;
                }
                case "--temperature-unit":
                    if (!NoteOption(arg)) return result;
                    if (!NeedValue(i, out unit)) return result;
                    i++;
                    break;
                case "--source":
                    if (!NoteOption(arg)) return result;
                    if (!NeedValue(i, out source)) return result;
                    i++;
                    break;
                case "--brightness-mode":
                    if (!NoteOption(arg)) return result;
                    if (!NeedValue(i, out brightnessMode)) return result;
                    i++;
                    break;
                case "--expected-brightness":
                {
                    if (!NoteOption(arg)) return result;
                    int? value = ParseInt(i, arg);
                    if (value == null) return result;
                    expectedBrightness = value;
                    i++;
                    break;
                }
                case "--timeout":
                {
                    if (!NoteOption(arg)) return result;
                    int? value = ParseInt(i, arg);
                    if (value == null) return result;
                    if (value < 100 || value > 120000)
                    {
                        result.Error = "--timeout must be between 100 and 120000 milliseconds.";
                        return result;
                    }
                    result.TimeoutMs = value.Value;
                    i++;
                    break;
                }
                case "--apply-preset":
                    if (!NeedValue(i, out string presetName)) return result;
                    i++;
                    SetCommand("apply-preset", arg);
                    name = presetName;
                    break;
                case "--set-brightness":
                case "--adjust-brightness":
                case "--set-contrast":
                case "--adjust-contrast":
                case "--set-temperature":
                case "--adjust-temperature":
                case "--update-external-brightness":
                case "--update-external-temperature":
                {
                    int? value = ParseInt(i, arg);
                    if (value == null) return result;
                    i++;
                    SetCommand(arg[2..], arg);
                    result.Request.Value = value;
                    break;
                }
                case "--set-ddc":
                {
                    if (!NeedValue(i, out string raw)) return result;
                    i++;
                    if (raw.Equals("enabled", StringComparison.OrdinalIgnoreCase) || raw.Equals("true", StringComparison.OrdinalIgnoreCase) || raw == "1")
                        result.Request.Enabled = true;
                    else if (raw.Equals("disabled", StringComparison.OrdinalIgnoreCase) || raw.Equals("false", StringComparison.OrdinalIgnoreCase) || raw == "0")
                        result.Request.Enabled = false;
                    else
                    {
                        result.Error = "--set-ddc expects enabled or disabled.";
                        return result;
                    }
                    SetCommand("set-ddc", arg);
                    break;
                }
                case "--get-vcp":
                {
                    if (!NeedValue(i, out string feature)) return result;
                    i++;
                    SetCommand("get-vcp", arg);
                    result.Request.VcpFeature = feature;
                    break;
                }
                case "--set-vcp":
                {
                    if (!NeedValue(i, out string feature)) return result;
                    if (i + 2 >= args.Count)
                    {
                        result.Error = "--set-vcp requires a feature and a value.";
                        return result;
                    }
                    string vcpValue = args[i + 2];
                    i += 2;
                    SetCommand("set-vcp", arg);
                    result.Request.VcpFeature = feature;
                    result.Request.VcpValue = vcpValue;
                    break;
                }
                default:
                    result.Error = $"Unknown argument: {arg}";
                    return result;
            }
            if (result.Error != null) return result;
        }

        if (watch)
        {
            if (command != null) { result.Error = "--watch cannot be combined with another command flag."; return result; }
            if (!result.Json) { result.Error = "--watch requires --json."; return result; }
            if (result.Pretty) { result.Error = "--pretty is not valid with --watch."; return result; }
            if (targets.Count > 0 || targetScalar != null) { result.Error = "--target is not supported with --watch."; return result; }
            if (save) { result.Error = "--save is not valid with --watch."; return result; }
            if (source != null || unit != null || brightnessMode != null || expectedBrightness != null || force || verify != null || result.Request.Enabled != null || result.Request.VcpFeature != null || result.Request.Value != null)
            {
                result.Error = "--watch cannot be combined with other command options.";
                return result;
            }
            result.Watch = true;
            result.Pretty = false;
            return result;
        }
        if (command == null)
        {
            result.Error = "No command specified. Run with --help to see available commands.";
            return result;
        }

        bool targetTakesValue = command is "get-state" or "set-brightness" or "adjust-brightness" or "set-contrast" or "adjust-contrast" or "set-temperature" or "adjust-temperature" or "resume-automation" or "reset-levels" or "set-ddc" or "resume-software" or "update-external-brightness" or "update-external-temperature" or "resume-temperature" or "list-vcp" or "get-vcp" or "set-vcp";
        if (targets.Count > 0 && !targetTakesValue)
        {
            result.Error = $"--target is not valid with --{command}.";
            return result;
        }

        bool saveAllowed = command is "set-brightness" or "adjust-brightness" or "set-temperature" or "adjust-temperature" or "apply-preset" or "reset-levels" or "resume-software";
        if (save && command is "set-vcp" or "get-vcp" or "list-vcp") { result.Error = "save is not valid with VCP commands."; return result; }
        if (save && !saveAllowed)
        {
            result.Error = $"--save is not valid with --{command}.";
            return result;
        }

        bool sourceAllowed = command is "set-brightness" or "adjust-brightness" or "set-temperature" or "adjust-temperature" or "update-external-brightness" or "update-external-temperature" or "resume-temperature";
        if (source != null && !sourceAllowed)
        {
            result.Error = $"--source is not valid with --{command}.";
            return result;
        }
        if (source != null && string.IsNullOrWhiteSpace(source))
        {
            result.Error = "--source requires a non-empty name.";
            return result;
        }

        bool unitAllowed = command is "set-temperature" or "adjust-temperature" or "update-external-temperature";
        if (unit != null && !unitAllowed)
        {
            result.Error = $"--temperature-unit is not valid with --{command}.";
            return result;
        }

        if (brightnessMode != null && command != "set-brightness")
        {
            result.Error = command == "adjust-brightness"
                ? "--brightness-mode is only valid with --set-brightness."
                : $"--brightness-mode is not valid with --{command}.";
            return result;
        }

        if (expectedBrightness != null && command != "resume-automation")
        {
            result.Error = $"--expected-brightness is not valid with --{command}.";
            return result;
        }
        if (command == "resume-automation" && expectedBrightness == null)
        {
            result.Error = "--resume-automation requires --expected-brightness <0-100>.";
            return result;
        }

        if ((force || verify != null) && command != "set-vcp")
        {
            result.Error = "--force and --verify/--no-verify are only valid with --set-vcp.";
            return result;
        }

        result.Request.Command = command;
        result.Request.Targets = targets.Count > 0 ? targets : null;
        result.Request.Target = null;
        result.Request.Unit = unit;
        result.Request.Save = save;
        result.Request.Source = source;
        result.Request.BrightnessMode = brightnessMode;
        result.Request.ExpectedBrightness = expectedBrightness;
        result.Request.Force = force;
        result.Request.Verify = verify;
        if (command == "apply-preset") result.Request.Name = name;
        return result;
    }

    private static int WriteResponse(CliResponse response, string command, bool json, bool pretty, bool silent)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(response, pretty ? CliProtocol.PrettyJsonOptions : CliProtocol.JsonOptions));
        }
        else if (silent)
        {
            if (!response.Success) Console.Error.WriteLine(response.Message);
        }
        else if (response.Success || response.Partial || response.Results != null)
        {
            PrintTextResponse(response, command);
        }
        else
        {
            Console.Error.WriteLine(response.Message);
        }
        return response.ExitCode;
    }

    private static JsonElement AsElement(object? value)
    {
        if (value is JsonElement element) return element;
        return JsonSerializer.SerializeToElement(value, CliProtocol.JsonOptions);
    }

    private static void PrintTextResponse(CliResponse response, string command)
    {
        if (command == "list-displays" || command == "get-state")
        {
            PrintDisplays(response, command);
            return;
        }
        if (command == "list-presets")
        {
            PrintPresets(response);
            return;
        }
        if (response.Results != null && response.Results.Count > 0)
        {
            Console.WriteLine(response.Message);
            foreach (object item in response.Results) PrintResult(AsElement(item), command);
            return;
        }
        Console.WriteLine(response.Message);
    }

    private static void PrintDisplays(CliResponse response, string command)
    {
        if (response.Displays == null || response.Displays.Count == 0)
        {
            Console.WriteLine("No active displays.");
            Console.WriteLine(response.Message);
            return;
        }
        foreach (object item in response.Displays)
        {
            var d = AsElement(item);
            string paused = FormatPaused(d);
            string sources = FormatSources(d);
            Console.WriteLine($"{Str(d, "id")}  {Str(d, "label")}  [{Str(d, "deviceName")}{(Bool(d, "isPrimary") ? ", primary" : "")}]  ({Str(d, "sessionId")})");
            Console.WriteLine($"    brightness {Int(d, "brightness")}% (base {Int(d, "baseBrightness")}%)  contrast {Int(d, "contrast")}%  temperature {Str(d, "temperatureLabel")} [{Int(d, "temperature")} native, owner {Str(d, "temperatureOwner")}]");
            Console.WriteLine($"    mode {Str(d, "dimmingMode")}  controlMode {Str(d, "controlMode")}  hardware {Str(d, "hardwareKind")} (available={Bool(d, "hardwareAvailable")}, failed={Bool(d, "ddcFailed")}, enabled={Bool(d, "hardwareEnabled")})  softwareAvailable={Bool(d, "softwareAvailable")} paused={Bool(d, "softwarePaused")}");
            string hdrText = FormatHdr(d);
            if (hdrText.Length > 0) Console.WriteLine($"    {hdrText}");
            var automationParts = new List<string>();
            if (sources.Length > 0) automationParts.Add(sources);
            if (paused.Length > 0) automationParts.Add("paused: " + paused);
            if (Bool(d, "externalBrightnessActive")) automationParts.Add($"external brightness {Int(d, "externalBrightness")}% from {Str(d, "externalBrightnessSource")}");
            if (Bool(d, "externalTemperatureActive")) automationParts.Add($"external temperature {Int(d, "externalTemperature")} native from {Str(d, "externalTemperatureSource")}");
            if (automationParts.Count > 0) Console.WriteLine("    automation: " + string.Join("  ·  ", automationParts));
        }
        if (response.LinkedGroups != null && response.LinkedGroups.Count > 0)
        {
            Console.WriteLine("Linked groups:");
            foreach (object item in response.LinkedGroups)
            {
                var g = AsElement(item);
                Console.WriteLine($"  {Str(g, "id")}  {Str(g, "name")}  ({Int(g, "connectedMemberCount")}/{Int(g, "totalMemberCount")} connected)");
            }
        }
    }

    private static void PrintPresets(CliResponse response)
    {
        if (response.Presets == null || response.Presets.Count == 0)
        {
            Console.WriteLine("No saved presets.");
            return;
        }
        foreach (object item in response.Presets)
        {
            var p = AsElement(item);
            string builtIn = Bool(p, "builtIn") ? " [built-in]" : "";
            string description = Str(p, "description");
            Console.WriteLine($"{Str(p, "id")}  {Str(p, "name")}{builtIn}" + (description.Length > 0 ? "  ·  " + description : ""));
            if (p.TryGetProperty("displays", out var pd) && pd.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in pd.EnumerateArray())
                {
                    var controls = new List<string>();
                    if (Bool(d, "included"))
                    {
                        if (Bool(d, "includeBrightness")) controls.Add($"brightness {Int(d, "brightness")}%");
                        if (Bool(d, "includeContrast")) controls.Add($"contrast {Int(d, "contrast")}%");
                        if (Bool(d, "includeTemperature")) controls.Add($"temperature {Int(d, "temperatureNative")} native / {Int(d, "temperatureKelvin")} K");
                        string hdr = Str(d, "hdr");
                        if (hdr == "on") controls.Add("HDR on");
                        else if (hdr == "off") controls.Add("HDR off");
                    }
                    Console.WriteLine($"    {Str(d, "label")}: {(Bool(d, "included") ? string.Join(", ", controls) : "not included")}");
                }
            }
        }
    }

    private static string FormatHdr(JsonElement d)
    {
        if (!d.TryGetProperty("hdrKnown", out var known) || known.ValueKind != JsonValueKind.True) return "";
        bool supported = d.TryGetProperty("hdrSupported", out var sup) && sup.ValueKind == JsonValueKind.True;
        bool enabled = d.TryGetProperty("hdrEnabled", out var en) && en.ValueKind == JsonValueKind.True;
        if (!supported) return "HDR unsupported on this display";
        return enabled ? "HDR on" : "HDR off";
    }

    private static void PrintResult(JsonElement r, string command)
    {
        bool success = Bool(r, "success");
        string status = success ? "ok    " : "fail  ";
        string errorCode = Str(r, "errorCode");
        string message = Str(r, "message");
        var parts = new List<string>();
        switch (command)
        {
            case "set-brightness":
            case "adjust-brightness":
                parts.Add($"previous={Int(r, "previousBrightness")}");
                parts.Add($"brightness={Int(r, "brightness")}");
                if (Has(r, "brightnessDisposition")) parts.Add($"disposition={Str(r, "brightnessDisposition")}");
                parts.Add($"mode={Str(r, "controlMode")}");
                break;
            case "update-external-brightness":
                parts.Add($"previous={Int(r, "previousBrightness")}");
                parts.Add($"intent={Int(r, "brightness")}");
                parts.Add($"effective={Int(r, "effectiveBrightness")}");
                parts.Add($"active={Bool(r, "externalBrightnessActive")}");
                break;
            case "set-contrast":
            case "adjust-contrast":
                parts.Add($"previous={Int(r, "previousContrast")}");
                parts.Add($"contrast={Int(r, "contrast")}");
                parts.Add($"mode={Str(r, "controlMode")}");
                break;
            case "set-temperature":
            case "adjust-temperature":
                parts.Add($"previous={Int(r, "previousTemperature")}");
                if (Has(r, "temperature")) parts.Add($"temperature={Int(r, "temperature")} ({Int(r, "approximateTemperatureKelvin")}K)");
                parts.Add($"effective={Int(r, "effectiveTemperature")} ({Int(r, "effectiveApproximateTemperatureKelvin")}K)");
                parts.Add($"disposition={Str(r, "temperatureDisposition")}");
                if (Has(r, "requestedTemperatureKelvin")) parts.Add($"requestedKelvin={Int(r, "requestedTemperatureKelvin")}");
                if (Has(r, "persistenceStatus")) parts.Add($"persistence={Str(r, "persistenceStatus")}");
                break;
            case "update-external-temperature":
                parts.Add($"previous={Int(r, "previousTemperature")}");
                if (Has(r, "temperature")) parts.Add($"intent={Int(r, "temperature")} ({Int(r, "approximateTemperatureKelvin")}K)");
                parts.Add($"effective={Int(r, "effectiveTemperature")}");
                parts.Add($"disposition={Str(r, "temperatureDisposition")}");
                parts.Add($"active={Bool(r, "externalTemperatureActive")}");
                break;
            case "resume-temperature":
                parts.Add($"previous={Int(r, "previousTemperature")}");
                parts.Add($"effective={Int(r, "effectiveTemperature")} ({Int(r, "effectiveApproximateTemperatureKelvin")}K)");
                parts.Add($"owner={Str(r, "temperatureOwner")}");
                break;
            case "resume-automation":
                parts.Add($"previous={Int(r, "previousBrightness")}");
                parts.Add($"brightness={Int(r, "brightness")}");
                parts.Add($"expected={Int(r, "expectedBrightness")}");
                break;
            case "reset-levels":
                parts.Add($"brightness={Int(r, "brightness")}");
                parts.Add($"contrast={Int(r, "contrast")}");
                parts.Add($"temperature={Int(r, "temperature")}");
                break;
            case "set-ddc":
                parts.Add($"ddcEnabled={Bool(r, "ddcEnabled")}");
                parts.Add($"brightness={Int(r, "brightness")}");
                parts.Add($"mode={Str(r, "controlMode")}");
                break;
            case "get-vcp":
                parts.Add($"{Str(r, "vcpName")} [{Str(r, "vcpCodeHex")}]");
                if (Has(r, "vcpValue")) parts.Add($"value={Int(r, "vcpValue")} ({Str(r, "vcpValueHex")})");
                if (Has(r, "vcpMax")) parts.Add($"max={Int(r, "vcpMax")} ({Str(r, "vcpMaxHex")})");
                parts.Add($"advertised={FormatNullableBool(r, "vcpCapabilityAdvertised")}");
                break;
            case "set-vcp":
                parts.Add($"{Str(r, "vcpName")} [{Str(r, "vcpCodeHex")}]");
                parts.Add($"value={Int(r, "vcpValue")} ({Str(r, "vcpValueHex")})");
                if (Has(r, "previousVcpValue")) parts.Add($"previous={Int(r, "previousVcpValue")}");
                if (Has(r, "vcpMax")) parts.Add($"max={Int(r, "vcpMax")}");
                parts.Add($"advertised={FormatNullableBool(r, "vcpCapabilityAdvertised")}");
                parts.Add($"verified={Bool(r, "vcpVerified")} ({Str(r, "vcpVerificationStatus")})");
                if (Has(r, "vcpActualValue")) parts.Add($"actual={Int(r, "vcpActualValue")} ({Str(r, "vcpActualValueHex")})");
                break;
            case "list-vcp":
                parts.Add($"capabilitiesAvailable={Bool(r, "capabilitiesAvailable")}");
                break;
            default:
                if (Has(r, "brightness")) parts.Add($"brightness={Int(r, "brightness")}");
                break;
        }
        string suffix = success ? "" : $"  error={errorCode}  {message}";
        Console.WriteLine($"  {status} {Str(r, "targetId")} | {Str(r, "name")} | {string.Join(" | ", parts)}{suffix}");
        if (command == "list-vcp" && success && r.TryGetProperty("vcpFeatures", out var features) && features.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in features.EnumerateArray())
            {
                string aliases = f.TryGetProperty("vcpAliases", out var a) && a.ValueKind == JsonValueKind.Array
                    ? " aliases=" + string.Join(",", a.EnumerateArray().Select(x => x.GetString()))
                    : "";
                Console.WriteLine($"      {Str(f, "vcpCodeHex"),-5} {Str(f, "vcpName"),-16} {Str(f, "vcpCodeType"),-14} write={Bool(f, "vcpWritable"),-5} force={Bool(f, "vcpRequiresForce"),-5} advertised={FormatNullableBool(f, "vcpCapabilityAdvertised")}{aliases}");
            }
        }
    }

    private static string FormatPaused(JsonElement d)
    {
        if (!d.TryGetProperty("paused", out var paused) || paused.ValueKind != JsonValueKind.Object) return "";
        var parts = new List<string>();
        if (Bool(paused, "brightness")) parts.Add("brightness");
        if (Bool(paused, "contrast")) parts.Add("contrast");
        if (Bool(paused, "temperature")) parts.Add("temperature");
        if (Bool(paused, "hdr")) parts.Add("hdr");
        return string.Join(", ", parts);
    }

    private static string FormatSources(JsonElement d)
    {
        if (!d.TryGetProperty("automationSources", out var sources) || sources.ValueKind != JsonValueKind.Array) return "";
        return string.Join(" + ", sources.EnumerateArray().Select(s => s.GetString()).Where(s => !string.IsNullOrEmpty(s)));
    }

    private static string FormatNullableBool(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return "null";
        return v.ValueKind switch
        {
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => "null"
        };
    }

    private static bool Has(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null && v.ValueKind != JsonValueKind.Undefined;
    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : "";
    private static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.TryGetInt32(out int i) ? i : 0;
    private static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static void PrintHelp()
    {
        Console.WriteLine($"""
MyDimmer command-line help (CLI {AppInfo.Version}, local API revision {AppInfo.ApiRevision})

Quickstart:
  MyDimmer.Cli.exe --list-displays --json --pretty
  MyDimmer.Cli.exe --set-brightness 40 --target primary
  MyDimmer.Cli.exe --get-state --target primary --pretty

General and discovery:
  MyDimmer.Cli.exe --help
  MyDimmer.Cli.exe --version
  MyDimmer.Cli.exe --api-version [--json]
  MyDimmer.Cli.exe --list-displays [--json] [--pretty]
  MyDimmer.Cli.exe --get-state [--target ...] [--json] [--pretty]
  MyDimmer.Cli.exe --watch --json
  MyDimmer.Cli.exe --show-window
  MyDimmer.Cli.exe --exit-app
  Options: repeated --target all|primary|dd_...|grp_..., --timeout <ms>, --json, --pretty, --silent

Presets:
  MyDimmer.Cli.exe --list-presets [--json] [--pretty]
  MyDimmer.Cli.exe --apply-preset "Evening" [--save] [--json] [--pretty]

Brightness, contrast and temperature:
  MyDimmer.Cli.exe --set-brightness 40 --target all|primary|dd_... [--brightness-mode gamma|software|ddc] [--source name|cli] [--save]
  MyDimmer.Cli.exe --adjust-brightness -10 --target ... [--source name|cli] [--save]
  MyDimmer.Cli.exe --set-contrast 50 --target ... [--json]
  MyDimmer.Cli.exe --adjust-contrast -10 --target ... [--json]
  MyDimmer.Cli.exe --set-temperature -40 --target ... [--temperature-unit native|kelvin] [--source name|cli] [--save]
  MyDimmer.Cli.exe --adjust-temperature +10 --target ... [--temperature-unit native|kelvin] [--source name|cli] [--save]
  MyDimmer.Cli.exe --reset-levels --target ... [--save]
  * Kelvin absolute values run from 2500 to 8300 K; native runs from -100 (warm) through 0 (neutral) to 100 (cool).
  * Named --source (other than cli) without --save is cooperative: it defers while a schedule, app rule, or trigger owns brightness.
  * --source cli or omitted, and --save with a named source, behave as a manual override.

External sensor handoff:
  MyDimmer.Cli.exe --set-brightness 65 --target dd_... --source desk-light-sensor
  MyDimmer.Cli.exe --update-external-brightness 65 --target dd_... --source desk-light-sensor
  MyDimmer.Cli.exe --update-external-temperature 4500 --temperature-unit kelvin --source desk-temp --target dd_...
  MyDimmer.Cli.exe --resume-temperature --target dd_... [--source desk-temp]
  * External intents stay fresh for 5 seconds; refresh them while standing by.
  * --update-external-* requires a named --source other than cli and never moves the display immediately.

Automation and hardware:
  MyDimmer.Cli.exe --resume-automation --target ... --expected-brightness 20
  MyDimmer.Cli.exe --set-ddc enabled|disabled --target ... [--json]
  MyDimmer.Cli.exe --resume-software --target ... [--save] [--json]
  * --resume-automation requires --expected-brightness and only resumes targets whose tracked brightness matches it.
  * It clears brightness/contrast pauses and keeps any temperature override; use --resume-temperature separately.
  * --set-ddc saves the preference automatically; disabling sets gamma brightness to 100% as a safe handoff.

Advanced DDC/CI VCP commands:
  MyDimmer.Cli.exe --list-vcp --target ... [--pretty]
  MyDimmer.Cli.exe --get-vcp input-source --target ... [--pretty]
  MyDimmer.Cli.exe --set-vcp volume 30 --target dd_a --target dd_b
  MyDimmer.Cli.exe --set-vcp input-source hdmi1 --target dd_... --force [--verify|--no-verify]
  Supported names: ddc-contrast (0x12), color-preset (0x14), red-gain (0x16), green-gain (0x18),
  blue-gain (0x1A), input-source (0x60), volume (0x62), mute (0x8D), usage-time (0xC0, read-only),
  power-mode (0xD6), mccs-version (0xDF, read-only), and numeric raw 0x10 (not listed).
  input-source values: vga1, vga2, dvi1, dvi2, dp1, dp2, hdmi1, hdmi2, or a number.
  * High-impact writes (input-source, power-mode, mute, color-preset, RGB gains) require --force and one display.
  * Multi-target writes are allowed only for raw 0x10, ddc-contrast, and volume.
  * VCP commands reject --save and do not change MyDimmer sliders, saved levels, or automation state.

Notes:
  * MyDimmer must be running and Settings > General > Local automation must be enabled.
  * Requests go to the running app on this PC through a current-user named pipe. No network port is opened.
  * Exit codes: 0 ok, 1 invalid arguments, 2 app unavailable, 3 target not found, 4 unsupported operation,
    5 operation failed, 6 partial success, 7 timeout.
  * JSON responses include apiVersion, apiRevision, capabilities, success, partial, exitCode, errorCode, message,
    automationInterrupted, displays, linkedGroups, results, and presets.
  * --watch --json emits JSON Lines: one snapshot event, then stateChanged only when tracked state changes.
  * --save persists the new baseline levels to settings.json. Without --save, manual changes are live-only.
  * Brightness is a logical 0-100 scale. With Hardware + software, 100-30 uses hardware and below 30 adds software dimming.
""");
    }
}
