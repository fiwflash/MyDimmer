namespace MyDimmer.Core;

public sealed class CommandProcessor
{
    private readonly Func<AppSettings> _getSettings;
    private readonly DisplayManager _displays;
    private readonly AutomationEngine _automation;
    private readonly Action _saveNow;
    private readonly Action? _showWindow;
    private readonly Action? _exitApp;

    public CommandProcessor(Func<AppSettings> getSettings, DisplayManager displays, AutomationEngine automation, Action saveNow, Action? showWindow = null, Action? exitApp = null)
    {
        _getSettings = getSettings;
        _displays = displays;
        _automation = automation;
        _saveNow = saveNow;
        _showWindow = showWindow;
        _exitApp = exitApp;
    }

    public CliResponse Handle(CliRequest request)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(request.Command))
            {
                return CliResponse.Fail(1, "No command specified.", "invalidArguments");
            }
            if (request.Targets != null && request.Targets.Count > 0 && !string.IsNullOrWhiteSpace(request.Target) && !request.Targets.Contains(request.Target, StringComparer.OrdinalIgnoreCase))
            {
                request.Targets.Add(request.Target!);
            }
            var response = request.Command switch
            {
                "show-window" => HandleShow(),
                "exit-app" => HandleExit(),
                "list-displays" => HandleListDisplays(request),
                "get-state" => HandleGetState(request),
                "list-presets" => HandleListPresets(),
                "apply-preset" => HandleApplyPreset(request),
                "set-brightness" => HandleSetBrightness(request, adjust: false),
                "adjust-brightness" => HandleSetBrightness(request, adjust: true),
                "set-contrast" => HandleSetContrast(request, adjust: false),
                "adjust-contrast" => HandleSetContrast(request, adjust: true),
                "set-temperature" => HandleSetTemperature(request, adjust: false),
                "adjust-temperature" => HandleSetTemperature(request, adjust: true),
                "resume-automation" => HandleResumeAutomation(request),
                "reset-levels" => HandleResetLevels(request),
                "set-ddc" => HandleSetDdc(request),
                "resume-software" => HandleResumeSoftware(request),
                "list-vcp" => HandleListVcp(request),
                "get-vcp" => HandleGetVcp(request),
                "set-vcp" => HandleSetVcp(request),
                "update-external-brightness" => HandleUpdateExternalBrightness(request),
                "update-external-temperature" => HandleUpdateExternalTemperature(request),
                "resume-temperature" => HandleResumeTemperature(request),
                _ => CliResponse.Fail(4, $"Unknown command: {request.Command}", "unsupportedCommand")
            };
            response.AutomationInterrupted = ComputeAutomationInterrupted();
            return response;
        }
        catch (Exception ex)
        {
            return CliResponse.Fail(5, "Command failed: " + ex.Message, "operationFailed");
        }
    }

    private CliResponse HandleShow()
    {
        _showWindow?.Invoke();
        return CliResponse.Ok("Main window shown");
    }

    private CliResponse HandleExit()
    {
        if (_exitApp == null) return CliResponse.Fail(5, "Exit is not available.");
        _exitApp();
        return CliResponse.Ok("MyDimmer is exiting");
    }

    private CliResponse HandleListDisplays(CliRequest request)
    {
        var settings = _getSettings();
        var displays = _displays.ActiveDisplays.Select(d => (object)BuildDisplayDto(d, settings)).ToList();
        var response = CliResponse.Ok($"{displays.Count} active display(s)");
        response.Displays = displays;
        response.LinkedGroups = BuildLinkedGroups(settings);
        return response;
    }

    private CliResponse HandleGetState(CliRequest request)
    {
        var settings = _getSettings();
        bool hasTarget = !string.IsNullOrWhiteSpace(request.Target) || (request.Targets != null && request.Targets.Count > 0);
        List<DisplayRuntime> targets;
        if (hasTarget)
        {
            var resolved = ResolveTargets(request, out var error);
            if (resolved == null) return error!;
            targets = resolved;
        }
        else
        {
            targets = _displays.ActiveDisplays.ToList();
        }
        var displays = targets.Select(d => (object)BuildDisplayDto(d, settings)).ToList();
        var response = CliResponse.Ok($"{displays.Count} display(s)");
        response.Displays = displays;
        response.LinkedGroups = BuildLinkedGroups(settings);
        response.Extra["automation"] = new
        {
            schedulesEnabled = settings.General.EnableSchedules,
            appRulesEnabled = settings.General.EnableAppRules,
            triggersEnabled = settings.General.EnableTriggers,
            hotkeysEnabled = settings.General.EnableHotkeys,
            localAutomationEnabled = settings.General.LocalAutomationEnabled
        };
        return response;
    }

    private CliResponse HandleListPresets()
    {
        var settings = _getSettings();
        var presets = settings.Presets.Select(p => (object)BuildPresetDto(p, settings)).ToList();
        var response = CliResponse.Ok($"{presets.Count} preset(s)");
        response.Presets = presets;
        return response;
    }

    private CliResponse HandleApplyPreset(CliRequest request)
    {
        var settings = _getSettings();
        string query = request.Name ?? request.Id ?? "";
        var preset = settings.Presets.FirstOrDefault(p => string.Equals(p.Id, query, StringComparison.OrdinalIgnoreCase))
                     ?? settings.Presets.FirstOrDefault(p => string.Equals(p.Name, query, StringComparison.OrdinalIgnoreCase));
        if (preset == null) return CliResponse.Fail(3, $"Preset not found: {query}", "presetNotFound");
        var applyResult = _automation.ApplyPreset(preset, persist: request.Save);
        if (request.Save) _saveNow();
        string message = $"Preset '{preset.Name}' applied to {applyResult.Applied} display(s)";
        if (applyResult.HdrFailed) message += " (HDR warning: " + applyResult.HdrWarning + ")";
        var response = CliResponse.Ok(message);
        response.Partial = applyResult.HdrFailed;
        response.Displays = _displays.ActiveDisplays.Select(d => (object)BuildDisplayDto(d, settings)).ToList();
        response.Extra["applied"] = applyResult.Applied;
        response.Extra["preset"] = BuildPresetDto(preset, settings);
        response.Extra["hdrResults"] = applyResult.HdrResults.Select(h => new
        {
            displayId = h.DisplayId,
            label = h.Label,
            requested = HdrModeText(h.Requested),
            success = h.Success,
            supported = h.Supported,
            enabled = h.Enabled,
            error = h.Error
        }).ToList();
        return response;
    }

    private CliResponse HandleSetBrightness(CliRequest request, bool adjust)
    {
        if (request.Value == null) return CliResponse.Fail(1, "A brightness value is required.", "invalidArguments");
        string? mode = null;
        if (!string.IsNullOrWhiteSpace(request.BrightnessMode))
        {
            string rawMode = request.BrightnessMode.Trim().ToLowerInvariant();
            mode = rawMode switch
            {
                "gamma" or "software" => "software",
                "ddc" => "ddc",
                _ => null
            };
            if (mode == null) return CliResponse.Fail(1, "--brightness-mode must be gamma, software, or ddc.", "invalidArguments");
            if (adjust) return CliResponse.Fail(1, "--brightness-mode is only valid with --set-brightness.", "invalidArguments");
        }
        if (!adjust && (request.Value < 0 || request.Value > 100)) return CliResponse.Fail(1, "Brightness must be between 0 and 100.", "invalidArguments");
        if (adjust && (request.Value < -100 || request.Value > 100)) return CliResponse.Fail(1, "Brightness adjustment must be between -100 and 100.", "invalidArguments");
        var targets = ResolveTargets(request, out var targetError);
        if (targets == null) return targetError!;

        var settings = _getSettings();
        string? source = string.IsNullOrWhiteSpace(request.Source) ? null : request.Source.Trim();
        bool namedSource = source != null && !source.Equals("cli", StringComparison.OrdinalIgnoreCase);
        bool cooperative = namedSource && !request.Save;

        if (mode != null)
        {
            _automation.SetDdcPreference(targets, mode == "ddc");
            _saveNow();
        }

        var previous = targets.ToDictionary(t => t.Id, t => _automation.GetEffectiveBrightness(t), StringComparer.OrdinalIgnoreCase);
        var enabled = targets.Where(t => t.Setting.Enabled).ToList();
        var dispositions = new Dictionary<string, ChangeDisposition>(StringComparer.OrdinalIgnoreCase);
        bool anyApplied = enabled.Count > 0;

        if (enabled.Count > 0)
        {
            if (cooperative)
            {
                foreach (var target in enabled)
                {
                    int baseBrightness = adjust ? _automation.GetCooperativeBrightnessBase(target, source!) : 0;
                    int requested = adjust ? Math.Clamp(baseBrightness + request.Value.Value, 0, 100) : request.Value.Value;
                    dispositions[target.Id] = _automation.ApplyCooperativeBrightness(target, requested, source!);
                }
            }
            else
            {
                int requested;
                if (adjust)
                {
                    int current = (int)Math.Round(enabled.Average(t => previous[t.Id]));
                    requested = Math.Clamp(current + request.Value.Value, 0, 100);
                }
                else
                {
                    requested = request.Value.Value;
                }
                if (request.Save)
                {
                    _automation.ManualSetBrightness(enabled, requested, settings.General.KeepBrightnessDifferences);
                    _saveNow();
                }
                else
                {
                    _automation.ApplyCliManualBrightness(enabled, requested);
                }
            }
        }

        var results = new List<Dictionary<string, object?>>();
        int successCount = 0;
        int failCount = 0;
        string? firstError = null;
        foreach (var target in targets)
        {
            var r = BaseResult(target);
            if (!target.Setting.Enabled)
            {
                r["success"] = false;
                r["previousBrightness"] = previous[target.Id];
                r["brightness"] = _automation.GetEffectiveBrightness(target);
                r["controlMode"] = "disabled";
                r["errorCode"] = "controlDisabled";
                r["message"] = "Brightness control is disabled for this display.";
                r["previousBrightness"] = previous[target.Id];
                failCount++;
                firstError ??= "controlDisabled";
            }
            else
            {
                r["success"] = true;
                r["previousBrightness"] = previous[target.Id];
                r["brightness"] = _automation.GetEffectiveBrightness(target);
                r["controlMode"] = _automation.GetControlMode(target);
                r["errorCode"] = null;
                if (cooperative)
                {
                    var disposition = dispositions.TryGetValue(target.Id, out var d) ? d : ChangeDisposition.Deferred;
                    r["brightnessDisposition"] = disposition == ChangeDisposition.Applied ? "applied" : "deferred";
                    r["message"] = disposition == ChangeDisposition.Applied ? "Applied." : "Deferred while automation owns brightness; external intent refreshed.";
                }
                else
                {
                    r["brightnessDisposition"] = "applied";
                    r["message"] = "Applied.";
                }
                successCount++;
            }
            results.Add(r);
        }
        var response = FinalizeResults($"Applied brightness to {successCount} of {targets.Count} display(s).", results, successCount, failCount, firstError, anyApplied);
        response.Displays = targets.Select(t => (object)BuildDisplayDto(t, settings)).ToList();
        return response;
    }

    private CliResponse HandleSetContrast(CliRequest request, bool adjust)
    {
        if (request.Save) return CliResponse.Fail(1, "--save is not valid with contrast commands.", "invalidArguments");
        if (!string.IsNullOrWhiteSpace(request.Source)) return CliResponse.Fail(1, "--source is not valid with contrast commands.", "invalidArguments");
        if (request.Value == null) return CliResponse.Fail(1, "A contrast value is required.", "invalidArguments");
        if (!adjust && (request.Value < 0 || request.Value > 100)) return CliResponse.Fail(1, "Contrast must be between 0 and 100.", "invalidArguments");
        if (adjust && (request.Value < -100 || request.Value > 100)) return CliResponse.Fail(1, "Contrast adjustment must be between -100 and 100.", "invalidArguments");
        var targets = ResolveTargets(request, out var targetError);
        if (targets == null) return targetError!;
        var settings = _getSettings();
        var previous = targets.ToDictionary(t => t.Id, t => _automation.GetEffectiveContrast(t), StringComparer.OrdinalIgnoreCase);
        var enabled = targets.Where(t => t.Setting.Enabled).ToList();
        if (enabled.Count > 0)
        {
            int requested;
            if (adjust)
            {
                int current = (int)Math.Round(enabled.Average(t => previous[t.Id]));
                requested = Math.Clamp(current + request.Value.Value, 0, 100);
            }
            else
            {
                requested = request.Value.Value;
            }
            _automation.ApplyCliContrast(enabled, requested);
        }
        var results = new List<Dictionary<string, object?>>();
        int successCount = 0;
        int failCount = 0;
        string? firstError = null;
        foreach (var target in targets)
        {
            var r = BaseResult(target);
            r["previousContrast"] = previous[target.Id];
            if (!target.Setting.Enabled)
            {
                r["success"] = false;
                r["contrast"] = _automation.GetEffectiveContrast(target);
                r["controlMode"] = "disabled";
                r["errorCode"] = "controlDisabled";
                r["message"] = "Display control is disabled for this display.";
                failCount++;
                firstError ??= "controlDisabled";
            }
            else
            {
                r["success"] = true;
                r["contrast"] = _automation.GetEffectiveContrast(target);
                r["controlMode"] = _automation.GetControlMode(target);
                r["errorCode"] = null;
                r["message"] = "Applied.";
                successCount++;
            }
            results.Add(r);
        }
        var response = FinalizeResults($"Applied contrast to {successCount} of {targets.Count} display(s).", results, successCount, failCount, firstError, enabled.Count > 0);
        response.Displays = targets.Select(t => (object)BuildDisplayDto(t, settings)).ToList();
        return response;
    }

    private CliResponse HandleSetTemperature(CliRequest request, bool adjust)
    {
        if (request.Value == null) return CliResponse.Fail(1, "A temperature value is required.", "invalidArguments");
        bool kelvin = string.Equals(request.Unit, "kelvin", StringComparison.OrdinalIgnoreCase);
        if (request.Unit != null && !kelvin && !string.Equals(request.Unit, "native", StringComparison.OrdinalIgnoreCase))
        {
            return CliResponse.Fail(1, "Temperature unit must be native or kelvin.", "invalidArguments");
        }
        int value = request.Value.Value;
        if (!adjust)
        {
            if (kelvin && (value < TemperatureMath.WarmestKelvin || value > TemperatureMath.CoolestKelvin)) return CliResponse.Fail(1, "Kelvin must be between 2500 and 8300.", "invalidArguments");
            if (!kelvin && (value < -100 || value > 100)) return CliResponse.Fail(1, "Native temperature must be between -100 (warm) and 100 (cool).", "invalidArguments");
        }
        else
        {
            if (kelvin && (value < -5800 || value > 5800)) return CliResponse.Fail(1, "Kelvin adjustment must be between -5800 and 5800.", "invalidArguments");
            if (!kelvin && (value < -200 || value > 200)) return CliResponse.Fail(1, "Native temperature adjustment must be between -200 and 200.", "invalidArguments");
        }
        string? source = string.IsNullOrWhiteSpace(request.Source) ? null : request.Source.Trim();
        bool namedSource = source != null && !source.Equals("cli", StringComparison.OrdinalIgnoreCase);
        if (namedSource && request.Save) return CliResponse.Fail(1, "--save is not valid with a named cooperative temperature source.", "invalidArguments");
        var targets = ResolveTargets(request, out var targetError);
        if (targets == null) return targetError!;
        var settings = _getSettings();

        var results = new List<Dictionary<string, object?>>();
        int successCount = 0;
        int failCount = 0;
        string? firstError = null;
        bool anySaved = false;
        foreach (var target in targets)
        {
            var r = BaseResult(target);
            int previous = _automation.GetEffectiveTemperature(target);
            r["previousTemperature"] = previous;
            if (!target.Setting.Enabled)
            {
                r["success"] = false;
                r["temperature"] = null;
                r["effectiveTemperature"] = previous;
                r["effectiveApproximateTemperatureKelvin"] = TemperatureMath.NativeToKelvin(previous);
                r["controlMode"] = "disabled";
                r["errorCode"] = "controlDisabled";
                r["message"] = "Display control is disabled for this display.";
                failCount++;
                firstError ??= "controlDisabled";
                results.Add(r);
                continue;
            }

            int native;
            double? requestedKelvin = null;
            if (adjust)
            {
                int baseNative = namedSource ? _automation.GetCooperativeTemperatureBase(target, source!) : _automation.GetEffectiveTemperature(target);
                if (kelvin)
                {
                    int baseKelvin = TemperatureMath.NativeToKelvin(baseNative);
                    int targetKelvin = Math.Clamp(baseKelvin + value, TemperatureMath.WarmestKelvin, TemperatureMath.CoolestKelvin);
                    native = TemperatureMath.KelvinToNative(targetKelvin);
                    requestedKelvin = targetKelvin;
                }
                else
                {
                    native = TemperatureMath.ClampNative(baseNative + value);
                }
            }
            else
            {
                if (kelvin)
                {
                    native = TemperatureMath.KelvinToNative(value);
                    requestedKelvin = value;
                }
                else
                {
                    native = TemperatureMath.ClampNative(value);
                }
            }

            ChangeDisposition disposition;
            if (namedSource)
            {
                disposition = _automation.ApplyCooperativeTemperature(target, native, source!, requestedKelvin);
            }
            else
            {
                disposition = _automation.ApplyManualTemperature(target, native, request.Save);
                if (request.Save) anySaved = true;
            }

            r["success"] = true;
            r["temperature"] = native;
            r["approximateTemperatureKelvin"] = TemperatureMath.NativeToKelvin(native);
            if (requestedKelvin.HasValue) r["requestedTemperatureKelvin"] = (int)Math.Round(requestedKelvin.Value);
            r["effectiveTemperature"] = _automation.GetEffectiveTemperature(target);
            r["effectiveApproximateTemperatureKelvin"] = TemperatureMath.NativeToKelvin((int)r["effectiveTemperature"]!);
            r["temperatureDisposition"] = disposition == ChangeDisposition.Applied ? "applied" : "deferred";
            if (!namedSource && request.Save) r["persistenceStatus"] = "queued";
            r["controlMode"] = _automation.GetControlMode(target);
            r["errorCode"] = null;
            r["message"] = disposition == ChangeDisposition.Applied ? "Applied." : "Deferred while another temperature owner is active; external intent refreshed.";
            successCount++;
            results.Add(r);
        }
        if (anySaved) _saveNow();
        var response = FinalizeResults($"Applied temperature to {successCount} of {targets.Count} display(s).", results, successCount, failCount, firstError, successCount > 0);
        response.Displays = targets.Select(t => (object)BuildDisplayDto(t, settings)).ToList();
        return response;
    }

    private CliResponse HandleResumeAutomation(CliRequest request)
    {
        if (request.ExpectedBrightness == null)
        {
            return CliResponse.Fail(1, "--resume-automation requires --expected-brightness <0-100>.", "invalidArguments");
        }
        int expected = request.ExpectedBrightness.Value;
        if (expected < 0 || expected > 100) return CliResponse.Fail(1, "--expected-brightness must be between 0 and 100.", "invalidArguments");
        var targets = ResolveTargets(request, out var targetError);
        if (targets == null) return targetError!;
        var settings = _getSettings();
        var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var previousById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var currentById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var target in targets)
        {
            if (!target.Setting.Enabled) continue;
            if (_automation.TryResumeBrightnessContrast(target, expected, out int previous, out int current))
            {
                matched.Add(target.Id);
                previousById[target.Id] = previous;
            }
            else
            {
                previousById[target.Id] = previous;
                currentById[target.Id] = current;
            }
        }
        if (matched.Count > 0)
        {
            _automation.Tick(forceDisplayApply: true);
            _automation.NotifyStateChanged();
        }
        var results = new List<Dictionary<string, object?>>();
        int successCount = 0;
        int failCount = 0;
        string? firstError = null;
        foreach (var target in targets)
        {
            var r = BaseResult(target);
            if (!target.Setting.Enabled)
            {
                r["success"] = false;
                r["previousBrightness"] = _automation.GetEffectiveBrightness(target);
                r["brightness"] = _automation.GetEffectiveBrightness(target);
                r["expectedBrightness"] = expected;
                r["controlMode"] = "disabled";
                r["errorCode"] = "controlDisabled";
                r["message"] = "Display control is disabled for this display.";
                failCount++;
                firstError ??= "controlDisabled";
            }
            else if (matched.Contains(target.Id))
            {
                r["success"] = true;
                r["previousBrightness"] = previousById[target.Id];
                r["brightness"] = _automation.GetEffectiveBrightness(target);
                r["expectedBrightness"] = expected;
                r["controlMode"] = _automation.GetControlMode(target);
                r["errorCode"] = null;
                r["message"] = "Automation resumed for brightness and contrast; any temperature override was kept.";
                successCount++;
            }
            else
            {
                r["success"] = false;
                r["previousBrightness"] = previousById.TryGetValue(target.Id, out int p) ? p : _automation.GetEffectiveBrightness(target);
                r["brightness"] = currentById.TryGetValue(target.Id, out int c) ? c : _automation.GetEffectiveBrightness(target);
                r["expectedBrightness"] = expected;
                r["controlMode"] = _automation.GetControlMode(target);
                r["errorCode"] = "brightnessMismatch";
                r["message"] = $"Expected brightness {expected}% but tracked brightness is {r["brightness"]}%. Automation was not resumed.";
                failCount++;
                firstError ??= "brightnessMismatch";
            }
            results.Add(r);
        }
        var response = FinalizeResults($"Resumed automation on {successCount} of {targets.Count} display(s).", results, successCount, failCount, firstError, successCount > 0);
        response.Displays = targets.Select(t => (object)BuildDisplayDto(t, settings)).ToList();
        return response;
    }

    private CliResponse HandleResetLevels(CliRequest request)
    {
        var targets = ResolveTargets(request, out var targetError);
        if (targets == null) return targetError!;
        _automation.ApplyCliReset(targets, request.Save);
        if (request.Save) _saveNow();
        var settings = _getSettings();
        var results = targets.Select(t => new Dictionary<string, object?>
        {
            ["displayId"] = t.Id,
            ["targetId"] = t.Id,
            ["sessionId"] = SessionId(t),
            ["identity"] = t.Identity,
            ["deviceName"] = t.DeviceName,
            ["name"] = t.Label,
            ["success"] = true,
            ["brightness"] = _automation.GetEffectiveBrightness(t),
            ["contrast"] = _automation.GetEffectiveContrast(t),
            ["temperature"] = _automation.GetEffectiveTemperature(t),
            ["controlMode"] = _automation.GetControlMode(t),
            ["errorCode"] = null,
            ["message"] = "Levels reset."
        }).ToList();
        var response = FinalizeResults($"Reset levels on {targets.Count} display(s).", results, targets.Count, 0, null, true);
        response.Displays = targets.Select(t => (object)BuildDisplayDto(t, settings)).ToList();
        return response;
    }

    private CliResponse HandleSetDdc(CliRequest request)
    {
        if (request.Enabled == null) return CliResponse.Fail(1, "enabled (true/false) is required for --set-ddc.", "invalidArguments");
        var targets = ResolveTargets(request, out var targetError);
        if (targets == null) return targetError!;
        var settings = _getSettings();
        bool enabling = request.Enabled.Value;
        if (enabling && targets.All(t => !t.HardwareAvailable))
        {
            return CliResponse.Fail(4, "No target display supports hardware brightness (DDC/CI or WMI unavailable).", "hardwareUnavailable");
        }
        if (enabling)
        {
            _automation.SetDdcEnabled(targets.Where(t => t.HardwareAvailable).ToList(), true);
        }
        else
        {
            _automation.SetDdcEnabled(targets, false);
        }
        _saveNow();
        var results = new List<Dictionary<string, object?>>();
        int successCount = 0;
        int failCount = 0;
        string? firstError = null;
        foreach (var target in targets)
        {
            var r = BaseResult(target);
            if (enabling && !target.HardwareAvailable)
            {
                r["success"] = false;
                r["ddcEnabled"] = target.Setting.Mode != DimmingMode.SoftwareOnly;
                r["brightness"] = _automation.GetEffectiveBrightness(target);
                r["controlMode"] = _automation.GetControlMode(target);
                r["errorCode"] = "hardwareUnavailable";
                r["message"] = "Hardware brightness is not available on this display.";
                failCount++;
                firstError ??= "hardwareUnavailable";
            }
            else
            {
                r["success"] = true;
                r["ddcEnabled"] = target.Setting.Mode != DimmingMode.SoftwareOnly;
                r["brightness"] = _automation.GetEffectiveBrightness(target);
                r["controlMode"] = _automation.GetControlMode(target);
                r["errorCode"] = null;
                r["message"] = enabling ? "Hardware brightness preference enabled." : "Hardware brightness preference disabled; safety brightness 100% saved.";
                successCount++;
            }
            results.Add(r);
        }
        var response = FinalizeResults($"DDC/CI {(enabling ? "enabled" : "disabled")} for {successCount} of {targets.Count} display(s).", results, successCount, failCount, firstError, successCount > 0);
        response.Displays = targets.Select(t => (object)BuildDisplayDto(t, settings)).ToList();
        return response;
    }

    private CliResponse HandleResumeSoftware(CliRequest request)
    {
        var targets = ResolveTargets(request, out var targetError);
        if (targets == null) return targetError!;
        _automation.ResumeSoftware(targets);
        if (request.Save) _saveNow();
        var settings = _getSettings();
        var response = CliResponse.Ok($"Software adjustments resumed on {targets.Count} display(s).");
        response.Displays = targets.Select(t => (object)BuildDisplayDto(t, settings)).ToList();
        return response;
    }

    private CliResponse HandleUpdateExternalBrightness(CliRequest request)
    {
        if (request.Save) return CliResponse.Fail(1, "--save is not valid with --update-external-brightness.", "invalidArguments");
        string? source = string.IsNullOrWhiteSpace(request.Source) ? null : request.Source.Trim();
        if (source == null || source.Equals("cli", StringComparison.OrdinalIgnoreCase))
        {
            return CliResponse.Fail(1, "--update-external-brightness requires a named --source other than cli.", "invalidArguments");
        }
        if (request.Value == null) return CliResponse.Fail(1, "A brightness value is required.", "invalidArguments");
        if (request.Value < 0 || request.Value > 100) return CliResponse.Fail(1, "Brightness must be between 0 and 100.", "invalidArguments");
        var targets = ResolveTargets(request, out var targetError);
        if (targets == null) return targetError!;
        var settings = _getSettings();
        var results = new List<Dictionary<string, object?>>();
        int successCount = 0;
        int failCount = 0;
        string? firstError = null;
        foreach (var target in targets)
        {
            var r = BaseResult(target);
            int previous = _automation.GetEffectiveBrightness(target);
            r["previousBrightness"] = previous;
            if (!target.Setting.Enabled)
            {
                r["success"] = false;
                r["brightness"] = previous;
                r["effectiveBrightness"] = previous;
                r["controlMode"] = "disabled";
                r["errorCode"] = "controlDisabled";
                r["message"] = "Display control is disabled for this display.";
                failCount++;
                firstError ??= "controlDisabled";
                results.Add(r);
                continue;
            }
            _automation.RefreshExternalBrightness(target, request.Value.Value, source);
            var evaluation = _automation.GetEvaluation(target.Id);
            r["success"] = true;
            r["brightness"] = request.Value.Value;
            r["brightnessDisposition"] = "refreshed";
            r["effectiveBrightness"] = _automation.GetEffectiveBrightness(target);
            r["externalBrightnessActive"] = evaluation?.ExternalBrightnessActive ?? false;
            r["externalBrightnessSource"] = evaluation?.ExternalBrightnessSource;
            r["controlMode"] = _automation.GetControlMode(target);
            r["errorCode"] = null;
            r["message"] = "External brightness intent refreshed without moving the display.";
            successCount++;
            results.Add(r);
        }
        var response = FinalizeResults($"Refreshed external brightness intent for {successCount} of {targets.Count} display(s).", results, successCount, failCount, firstError, successCount > 0);
        response.Displays = targets.Select(t => (object)BuildDisplayDto(t, settings)).ToList();
        return response;
    }

    private CliResponse HandleUpdateExternalTemperature(CliRequest request)
    {
        if (request.Save) return CliResponse.Fail(1, "--save is not valid with --update-external-temperature.", "invalidArguments");
        string? source = string.IsNullOrWhiteSpace(request.Source) ? null : request.Source.Trim();
        if (source == null || source.Equals("cli", StringComparison.OrdinalIgnoreCase))
        {
            return CliResponse.Fail(1, "--update-external-temperature requires a named --source other than cli.", "invalidArguments");
        }
        if (request.Value == null) return CliResponse.Fail(1, "A temperature value is required.", "invalidArguments");
        bool kelvin = string.Equals(request.Unit, "kelvin", StringComparison.OrdinalIgnoreCase);
        if (request.Unit != null && !kelvin && !string.Equals(request.Unit, "native", StringComparison.OrdinalIgnoreCase))
        {
            return CliResponse.Fail(1, "Temperature unit must be native or kelvin.", "invalidArguments");
        }
        int value = request.Value.Value;
        if (kelvin && (value < TemperatureMath.WarmestKelvin || value > TemperatureMath.CoolestKelvin)) return CliResponse.Fail(1, "Kelvin must be between 2500 and 8300.", "invalidArguments");
        if (!kelvin && (value < -100 || value > 100)) return CliResponse.Fail(1, "Native temperature must be between -100 (warm) and 100 (cool).", "invalidArguments");
        int native = kelvin ? TemperatureMath.KelvinToNative(value) : TemperatureMath.ClampNative(value);
        double? requestedKelvin = kelvin ? value : null;
        var targets = ResolveTargets(request, out var targetError);
        if (targets == null) return targetError!;
        var settings = _getSettings();
        var results = new List<Dictionary<string, object?>>();
        int successCount = 0;
        int failCount = 0;
        string? firstError = null;
        foreach (var target in targets)
        {
            var r = BaseResult(target);
            int previous = _automation.GetEffectiveTemperature(target);
            r["previousTemperature"] = previous;
            if (!target.Setting.Enabled)
            {
                r["success"] = false;
                r["temperature"] = null;
                r["effectiveTemperature"] = previous;
                r["effectiveApproximateTemperatureKelvin"] = TemperatureMath.NativeToKelvin(previous);
                r["controlMode"] = "disabled";
                r["errorCode"] = "controlDisabled";
                r["message"] = "Display control is disabled for this display.";
                failCount++;
                firstError ??= "controlDisabled";
                results.Add(r);
                continue;
            }
            _automation.RefreshExternalTemperature(target, native, source, requestedKelvin);
            var evaluation = _automation.GetEvaluation(target.Id);
            r["success"] = true;
            r["temperature"] = native;
            r["approximateTemperatureKelvin"] = TemperatureMath.NativeToKelvin(native);
            if (requestedKelvin.HasValue) r["requestedTemperatureKelvin"] = value;
            r["effectiveTemperature"] = _automation.GetEffectiveTemperature(target);
            r["effectiveApproximateTemperatureKelvin"] = TemperatureMath.NativeToKelvin(_automation.GetEffectiveTemperature(target));
            r["temperatureDisposition"] = "refreshed";
            r["temperatureOwner"] = evaluation?.TemperatureOwner;
            r["externalTemperatureActive"] = evaluation?.ExternalTemperatureActive ?? false;
            r["externalTemperatureSource"] = evaluation?.ExternalTemperatureSource;
            r["controlMode"] = _automation.GetControlMode(target);
            r["errorCode"] = null;
            r["message"] = "External temperature intent refreshed without changing the tint.";
            successCount++;
            results.Add(r);
        }
        var response = FinalizeResults($"Refreshed external temperature intent for {successCount} of {targets.Count} display(s).", results, successCount, failCount, firstError, successCount > 0);
        response.Displays = targets.Select(t => (object)BuildDisplayDto(t, settings)).ToList();
        return response;
    }

    private CliResponse HandleResumeTemperature(CliRequest request)
    {
        if (request.Save) return CliResponse.Fail(1, "--save is not valid with --resume-temperature.", "invalidArguments");
        if (request.Value != null) return CliResponse.Fail(1, "--resume-temperature does not accept a temperature value.", "invalidArguments");
        var targets = ResolveTargets(request, out var targetError);
        if (targets == null) return targetError!;
        var settings = _getSettings();
        string? source = string.IsNullOrWhiteSpace(request.Source) ? null : request.Source.Trim();
        var results = new List<Dictionary<string, object?>>();
        int successCount = 0;
        int failCount = 0;
        string? firstError = null;
        foreach (var target in targets)
        {
            var r = BaseResult(target);
            int previous = _automation.GetEffectiveTemperature(target);
            r["previousTemperature"] = previous;
            if (!target.Setting.Enabled)
            {
                r["success"] = false;
                r["effectiveTemperature"] = previous;
                r["effectiveApproximateTemperatureKelvin"] = TemperatureMath.NativeToKelvin(previous);
                r["controlMode"] = "disabled";
                r["errorCode"] = "controlDisabled";
                r["message"] = "Display control is disabled for this display.";
                failCount++;
                firstError ??= "controlDisabled";
                results.Add(r);
                continue;
            }
            _automation.ResumeTemperature(target, source);
            var evaluation = _automation.GetEvaluation(target.Id);
            int effective = _automation.GetEffectiveTemperature(target);
            r["success"] = true;
            r["effectiveTemperature"] = effective;
            r["effectiveApproximateTemperatureKelvin"] = TemperatureMath.NativeToKelvin(effective);
            r["temperatureDisposition"] = "released";
            r["temperatureOwner"] = evaluation?.TemperatureOwner;
            r["controlMode"] = _automation.GetControlMode(target);
            r["errorCode"] = null;
            r["message"] = string.IsNullOrWhiteSpace(source) || source.Equals("cli", StringComparison.OrdinalIgnoreCase)
                ? "Manual temperature override released."
                : $"External temperature source '{source}' released.";
            successCount++;
            results.Add(r);
        }
        var response = FinalizeResults($"Released temperature on {successCount} of {targets.Count} display(s).", results, successCount, failCount, firstError, successCount > 0);
        response.Displays = targets.Select(t => (object)BuildDisplayDto(t, settings)).ToList();
        return response;
    }

    private CliResponse HandleListVcp(CliRequest request)
    {
        if (request.Save) return CliResponse.Fail(1, "save is not valid with VCP commands.", "invalidArguments");
        var targets = ResolveTargets(request, out var targetError);
        if (targets == null) return targetError!;
        var settings = _getSettings();
        var results = new List<Dictionary<string, object?>>();
        int successCount = 0;
        int failCount = 0;
        string? firstError = null;
        foreach (var target in targets)
        {
            var r = BaseResult(target);
            long code = (long)VcpCatalog.BrightnessCode;
            r["vcpCode"] = code;
            var outcome = _displays.ListVcp(target);
            if (!outcome.Ok)
            {
                r["success"] = false;
                r["controlMode"] = "ddc";
                r["errorCode"] = outcome.ErrorCode;
                r["message"] = outcome.Error;
                failCount++;
                firstError ??= outcome.ErrorCode;
            }
            else
            {
                r["success"] = true;
                r["capabilitiesAvailable"] = outcome.CapabilitiesAvailable;
                r["vcpFeatures"] = outcome.Features.Select(f => new Dictionary<string, object?>
                {
                    ["vcpCode"] = (int)f.Feature.Code,
                    ["vcpCodeHex"] = f.Feature.CodeHex,
                    ["vcpName"] = f.Feature.Name,
                    ["vcpDescription"] = f.Feature.Description,
                    ["vcpCodeType"] = f.Feature.TypeName,
                    ["vcpWritable"] = f.Feature.Writable,
                    ["vcpRequiresForce"] = f.Feature.HighImpact,
                    ["vcpCapabilityAdvertised"] = f.Advertised,
                    ["vcpAliases"] = f.Feature.Aliases.Count > 0 ? f.Feature.Aliases : null,
                    ["vcpNamedValues"] = f.Feature.NamedValues.Count > 0 ? f.Feature.NamedValues : null
                }).ToList();
                r["controlMode"] = _automation.GetControlMode(target);
                r["errorCode"] = null;
                r["message"] = outcome.CapabilitiesAvailable
                    ? "VCP feature catalog returned with monitor capability hints."
                    : "VCP feature catalog returned; monitor capabilities string was unavailable.";
                successCount++;
            }
            results.Add(r);
        }
        var response = FinalizeResults($"Listed VCP features for {successCount} of {targets.Count} display(s).", results, successCount, failCount, firstError, successCount > 0);
        response.Extra["vcpFeatures"] = BuildVcpFeatureCatalog();
        return response;
    }

    private static List<object> BuildVcpFeatureCatalog()
    {
        return VcpCatalog.ListedFeatures.Select(f => (object)new
        {
            vcpCode = (int)f.Code,
            vcpCodeHex = f.CodeHex,
            vcpName = f.Name,
            vcpDescription = f.Description,
            vcpCodeType = f.TypeName,
            vcpWritable = f.Writable,
            vcpRequiresForce = f.HighImpact,
            vcpAliases = f.Aliases.Count > 0 ? f.Aliases : null,
            vcpNamedValues = f.NamedValues.Count > 0 ? f.NamedValues : null
        }).ToList();
    }

    private CliResponse HandleGetVcp(CliRequest request)
    {
        if (request.Save) return CliResponse.Fail(1, "save is not valid with VCP commands.", "invalidArguments");
        var feature = VcpCatalog.Resolve(request.VcpFeature);
        if (feature == null) return CliResponse.Fail(1, $"Unknown VCP feature: {request.VcpFeature}", "invalidVcpCode");
        var targets = ResolveTargets(request, out var targetError);
        if (targets == null) return targetError!;
        var settings = _getSettings();
        var results = new List<Dictionary<string, object?>>();
        int successCount = 0;
        int failCount = 0;
        string? firstError = null;
        foreach (var target in targets)
        {
            var r = BaseResult(target);
            r["vcpCode"] = (int)feature.Code;
            r["vcpCodeHex"] = feature.CodeHex;
            r["vcpName"] = feature.Name;
            r["vcpDescription"] = feature.Description;
            r["vcpCodeType"] = feature.TypeName;
            r["vcpRequiresForce"] = feature.HighImpact;
            var outcome = _displays.GetVcp(target, feature.Code);
            r["vcpCapabilityAdvertised"] = outcome.Advertised;
            if (!outcome.Ok)
            {
                r["success"] = false;
                r["controlMode"] = target.HardwareKind == "ddc" ? "ddc" : _automation.GetControlMode(target);
                r["errorCode"] = outcome.ErrorCode;
                r["message"] = outcome.Error;
                failCount++;
                firstError ??= outcome.ErrorCode;
            }
            else
            {
                r["success"] = true;
                r["vcpValue"] = outcome.Current;
                r["vcpValueHex"] = VcpCatalog.Hex(outcome.Current);
                if (feature.Type == VcpCodeType.Continuous)
                {
                    r["vcpMax"] = outcome.Max;
                    r["vcpMaxHex"] = VcpCatalog.Hex(outcome.Max);
                }
                r["vcpReadLatencyMs"] = Math.Round(outcome.ElapsedMs, 1);
                r["controlMode"] = "ddc";
                r["errorCode"] = null;
                r["message"] = "VCP feature value returned.";
                successCount++;
            }
            results.Add(r);
        }
        var response = FinalizeResults($"Read VCP {feature.Name} on {successCount} of {targets.Count} display(s).", results, successCount, failCount, firstError, successCount > 0);
        response.Displays = targets.Select(t => (object)BuildDisplayDto(t, settings)).ToList();
        return response;
    }

    private CliResponse HandleSetVcp(CliRequest request)
    {
        if (request.Save) return CliResponse.Fail(1, "save is not valid with VCP commands.", "invalidArguments");
        var feature = VcpCatalog.Resolve(request.VcpFeature);
        if (feature == null) return CliResponse.Fail(1, $"Unknown VCP feature: {request.VcpFeature}", "invalidVcpCode");
        if (string.IsNullOrWhiteSpace(request.VcpValue)) return CliResponse.Fail(1, $"A value is required for {feature.Name}.", "missingVcpValue");
        if (!VcpCatalog.TryParseValue(feature, request.VcpValue, out int value, out string? valueError))
        {
            return CliResponse.Fail(1, valueError ?? "Invalid VCP value.", "invalidVcpValue");
        }
        if (!feature.Writable)
        {
            return CliResponse.Fail(4, $"{feature.Name} ({feature.CodeHex}) is read-only and not enabled for writes.", "vcpWriteUnsupported");
        }
        if (feature.Type == VcpCodeType.Continuous && value > 0xFFFF)
        {
            return CliResponse.Fail(1, $"Value for {feature.Name} is out of range.", "invalidVcpValue");
        }
        var targets = ResolveTargets(request, out var targetError);
        if (targets == null) return targetError!;
        if (targets.Count > 1 && !feature.MultiTargetAllowed)
        {
            return CliResponse.Fail(4, $"High-impact VCP write {feature.Name} requires a target that resolves to exactly one display.", "multiTargetUnsupportedForVcp");
        }
        if (feature.HighImpact && !request.Force)
        {
            return CliResponse.Fail(4, $"--force is required for high-impact VCP write {feature.Name}.", "forceRequiredForVcp");
        }
        var settings = _getSettings();
        var results = new List<Dictionary<string, object?>>();
        int successCount = 0;
        int failCount = 0;
        string? firstError = null;
        foreach (var target in targets)
        {
            var r = BaseResult(target);
            r["vcpCode"] = (int)feature.Code;
            r["vcpCodeHex"] = feature.CodeHex;
            r["vcpName"] = feature.Name;
            r["vcpDescription"] = feature.Description;
            r["vcpCodeType"] = feature.TypeName;
            var outcome = _displays.SetVcp(target, feature, value, request.Force, request.Verify);
            if (outcome.PreviousValue.HasValue)
            {
                r["previousVcpValue"] = outcome.PreviousValue.Value;
                r["previousVcpValueHex"] = VcpCatalog.Hex(outcome.PreviousValue.Value);
            }
            r["vcpValue"] = value;
            r["vcpValueHex"] = VcpCatalog.Hex(value);
            if (feature.Type == VcpCodeType.Continuous && outcome.Max.HasValue)
            {
                r["vcpMax"] = outcome.Max.Value;
                r["vcpMaxHex"] = VcpCatalog.Hex(outcome.Max.Value);
            }
            r["vcpCapabilityAdvertised"] = outcome.Advertised;
            r["vcpRequiresForce"] = feature.HighImpact;
            r["vcpVerified"] = outcome.Verified ?? false;
            r["vcpVerificationStatus"] = outcome.VerificationStatus;
            if (outcome.ActualValue.HasValue)
            {
                r["vcpActualValue"] = outcome.ActualValue.Value;
                r["vcpActualValueHex"] = VcpCatalog.Hex(outcome.ActualValue.Value);
            }
            r["vcpWriteLatencyMs"] = Math.Round(outcome.ElapsedMs, 1);
            r["controlMode"] = "ddc";
            if (outcome.Ok)
            {
                r["success"] = true;
                r["errorCode"] = null;
                r["message"] = outcome.VerificationStatus == "matched" ? "VCP feature write accepted and verified." : "VCP feature write accepted.";
                successCount++;
            }
            else
            {
                r["success"] = false;
                r["errorCode"] = outcome.ErrorCode;
                r["message"] = outcome.Error;
                failCount++;
                firstError ??= outcome.ErrorCode;
            }
            results.Add(r);
        }
        var response = FinalizeResults($"VCP write accepted for {successCount} of {targets.Count} display(s).", results, successCount, failCount, firstError, successCount > 0);
        response.Displays = targets.Select(t => (object)BuildDisplayDto(t, settings)).ToList();
        return response;
    }

    private List<DisplayRuntime>? ResolveTargets(CliRequest request, out CliResponse? error)
    {
        var selectors = new List<string>();
        if (request.Targets != null) selectors.AddRange(request.Targets);
        if (!string.IsNullOrWhiteSpace(request.Target) && !selectors.Contains(request.Target!, StringComparer.OrdinalIgnoreCase)) selectors.Add(request.Target!);
        if (selectors.Count == 0) selectors.Add("all");
        var result = new List<DisplayRuntime>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in selectors)
        {
            string selector = raw.Trim();
            if (selector.Length == 0) continue;
            var resolved = _displays.ResolveTarget(selector);
            if (resolved.Count == 0)
            {
                error = CliResponse.Fail(3, $"Target not found or no active display matches: {selector}", "targetNotFound");
                return null;
            }
            foreach (var runtime in resolved)
            {
                if (seen.Add(runtime.Id)) result.Add(runtime);
            }
        }
        if (result.Count == 0)
        {
            error = CliResponse.Fail(3, "No active display matches the requested target.", "targetNotFound");
            return null;
        }
        error = null;
        return result;
    }

    private CliResponse FinalizeResults(string okMessage, List<Dictionary<string, object?>> results, int successCount, int failCount, string? firstErrorCode, bool anySuccess)
    {
        var response = new CliResponse { Results = results.Cast<object>().ToList() };
        if (failCount == 0)
        {
            response.Success = true;
            response.ExitCode = 0;
            response.Message = okMessage;
        }
        else if (successCount > 0 || (anySuccess && successCount > 0))
        {
            response.Success = false;
            response.Partial = true;
            response.ExitCode = 6;
            response.ErrorCode = "partialFailure";
            response.Message = $"{okMessage} ({successCount} succeeded, {failCount} failed)";
        }
        else
        {
            response.Success = false;
            response.ExitCode = CliResponse.ExitCodeForError(firstErrorCode);
            response.ErrorCode = firstErrorCode ?? "operationFailed";
            string detail = results.Count > 0 && results[0].TryGetValue("message", out var firstMessage) && firstMessage is string s && s.Length > 0
                ? s
                : "No target succeeded.";
            response.Message = detail;
        }
        return response;
    }

    private Dictionary<string, object?> BaseResult(DisplayRuntime d)
    {
        return new Dictionary<string, object?>
        {
            ["displayId"] = d.Id,
            ["targetId"] = d.Id,
            ["sessionId"] = SessionId(d),
            ["identity"] = d.Identity,
            ["deviceName"] = d.DeviceName,
            ["name"] = d.Label
        };
    }

    private string SessionId(DisplayRuntime d)
    {
        var active = _displays.ActiveDisplays;
        for (int i = 0; i < active.Count; i++)
        {
            if (string.Equals(active[i].Id, d.Id, StringComparison.OrdinalIgnoreCase)) return "display_" + (i + 1);
        }
        return d.Id;
    }

    private bool ComputeAutomationInterrupted()
    {
        foreach (var d in _displays.ActiveDisplays)
        {
            var pauses = _automation.GetPauseFlags(d.Id);
            if (pauses.Brightness || pauses.Contrast) return true;
        }
        return false;
    }

    private object BuildDisplayDto(DisplayRuntime d, AppSettings settings)
    {
        var evaluation = _automation.GetEvaluation(d.Id);
        var pauses = _automation.GetPauseFlags(d.Id);
        int brightness = evaluation?.Brightness ?? d.Setting.Brightness;
        int contrast = evaluation?.Contrast ?? d.Setting.Contrast;
        int temp = evaluation?.Temperature ?? d.Setting.Temperature;
        int kelvin = TemperatureMath.NativeToKelvin(temp);
        string mode = d.Setting.Mode switch
        {
            DimmingMode.HardwareOnly => "hardwareOnly",
            DimmingMode.HardwareSoftware => "hardwareSoftware",
            _ => "softwareOnly"
        };
        bool scheduleActive = evaluation?.ScheduleActive ?? false;
        bool perAppActive = evaluation?.PerAppActive ?? false;
        bool scheduleInterrupted = scheduleActive && (pauses.Brightness || pauses.Contrast);
        bool perAppInterrupted = perAppActive && (pauses.Brightness || pauses.Contrast || pauses.Temperature);
        bool automationInterrupted = pauses.Brightness || pauses.Contrast;
        bool ddcActive = d.Setting.Mode != DimmingMode.SoftwareOnly && d.HardwareAvailable && !d.DdcFailed;
        return new
        {
            id = d.Id,
            targetId = d.Id,
            sessionId = SessionId(d),
            identity = d.Identity,
            label = d.Label,
            name = d.Label,
            model = d.Model,
            deviceName = d.DeviceName,
            adapter = d.Adapter,
            isPrimary = d.IsPrimary,
            stableTarget = d.Id,
            online = true,
            isConnected = true,
            enabled = d.Setting.Enabled,
            controlEnabled = d.Setting.Enabled,
            controlMode = _automation.GetControlMode(d),
            ddcEnabled = d.Setting.Mode != DimmingMode.SoftwareOnly,
            ddcWriteEnabled = ddcActive,
            hardwareAvailable = d.HardwareAvailable,
            hardwareEnabled = d.Setting.Mode != DimmingMode.SoftwareOnly,
            hardwareKind = d.HardwareKind,
            hardwareDetail = d.HardwareDetail,
            ddcFailed = d.DdcFailed,
            hardwareCurrent = d.HardwareCurrent,
            supportsBrightness = d.Setting.Enabled,
            supportsContrast = d.Setting.Enabled,
            softwareAvailable = d.SoftwareAvailable,
            softwarePaused = d.Setting.SoftwarePaused,
            hdrSupported = d.HdrSupported,
            hdrEnabled = d.HdrEnabled,
            hdrKnown = d.HdrKnown,
            hdrError = d.HdrError,
            dimmingMode = mode,
            brightnessCrossover = d.Setting.Mode == DimmingMode.HardwareSoftware && d.HardwareAvailable && !d.DdcFailed ? GammaMath.CombinedCrossover : (int?)null,
            brightness,
            contrast,
            temperature = temp,
            temperatureNative = temp,
            temperatureKelvin = kelvin,
            approximateTemperatureKelvin = kelvin,
            temperatureLabel = TemperatureMath.Label(temp),
            savedTemperature = d.Setting.Temperature,
            temperatureAvailable = true,
            temperatureOwner = evaluation?.TemperatureOwner ?? "saved",
            temperatureAutomationInterrupted = pauses.Temperature,
            baseBrightness = d.Setting.Brightness,
            baseContrast = d.Setting.Contrast,
            baseTemperatureNative = d.Setting.Temperature,
            appliedHardwarePath = d.AppliedHardwarePath,
            appliedCombinedPath = d.AppliedCombinedPath,
            scheduleActive,
            scheduleInterrupted,
            perAppActive,
            perAppInterrupted,
            automationInterrupted,
            externalBrightnessActive = evaluation?.ExternalBrightnessActive ?? false,
            externalBrightness = evaluation?.ExternalBrightness,
            externalBrightnessSource = evaluation?.ExternalBrightnessSource,
            externalTemperatureActive = evaluation?.ExternalTemperatureActive ?? false,
            externalTemperature = evaluation?.ExternalTemperature,
            externalTemperatureSource = evaluation?.ExternalTemperatureSource,
            paused = new { brightness = pauses.Brightness, contrast = pauses.Contrast, temperature = pauses.Temperature, hdr = pauses.Hdr },
            automationSources = evaluation?.Sources ?? new List<string>(),
            scheduleId = evaluation?.Schedule?.Id,
            appRuleId = evaluation?.AppRule?.Rule.Id,
            trigger = evaluation?.Trigger?.Condition.ToString()
        };
    }

    private object BuildPresetDto(Preset preset, AppSettings settings)
    {
        return new
        {
            id = preset.Id,
            name = preset.Name,
            description = preset.Description,
            builtIn = preset.BuiltIn,
            icon = preset.Icon,
            requiresTarget = false,
            displays = preset.Displays.Select(pd => new
            {
                displayId = pd.DisplayId,
                label = settings.Displays.FirstOrDefault(d => d.Id == pd.DisplayId)?.Label ?? pd.DisplayId,
                included = pd.Included,
                includeBrightness = pd.IncludeBrightness,
                brightness = pd.Brightness,
                includeContrast = pd.IncludeContrast,
                contrast = pd.Contrast,
                includeTemperature = pd.IncludeTemperature,
                temperatureNative = pd.Temperature,
                temperatureKelvin = TemperatureMath.NativeToKelvin(pd.Temperature),
                hdr = HdrModeText(pd.Hdr)
            }).ToList()
        };
    }

    private static string HdrModeText(HdrMode mode) => mode switch
    {
        HdrMode.On => "on",
        HdrMode.Off => "off",
        _ => "noChange"
    };

    private List<object> BuildLinkedGroups(AppSettings settings)
    {
        var active = _displays.ActiveDisplays;
        var membersByDisplay = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < active.Count; i++) membersByDisplay[active[i].Id] = "display_" + (i + 1);
        return settings.LinkedGroups.Select(g =>
        {
            var connected = active.Where(d => g.DisplayIds.Contains(d.Id, StringComparer.OrdinalIgnoreCase)).ToList();
            return (object)new
            {
                id = g.Id,
                targetId = g.Id,
                identity = "__LINKED_DISPLAYS__:" + g.Id,
                name = g.Name,
                isEnabled = true,
                isConnected = connected.Count > 0,
                connectedMemberCount = connected.Count,
                totalMemberCount = g.DisplayIds.Count,
                displayIds = g.DisplayIds,
                memberTargetIds = connected.Select(d => d.Id).ToList(),
                memberIdentities = connected.Select(d => d.Identity).ToList(),
                memberSessionIds = connected.Select(d => membersByDisplay.TryGetValue(d.Id, out var s) ? s : d.Id).ToList()
            };
        }).ToList();
    }
}
