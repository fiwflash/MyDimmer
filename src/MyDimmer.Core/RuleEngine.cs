namespace MyDimmer.Core;

public static class RuleEngine
{
    public static int Specificity(AppSettings settings, string targetId, string displayId)
    {
        if (string.Equals(targetId, displayId, StringComparison.OrdinalIgnoreCase)) return 3;
        var group = settings.LinkedGroups.FirstOrDefault(g => string.Equals(g.Id, targetId, StringComparison.OrdinalIgnoreCase));
        if (group != null && group.DisplayIds.Contains(displayId, StringComparer.OrdinalIgnoreCase)) return 2;
        if (targetId == Scopes.All) return 1;
        return 0;
    }

    public static bool ScopeApplies(AppSettings settings, string targetId, string displayId) => Specificity(settings, targetId, displayId) > 0;

    public static bool IsScheduleActive(Schedule schedule, int minuteOfDay)
    {
        int m = ((minuteOfDay % 1440) + 1440) % 1440;
        int start = ((schedule.StartMinute % 1440) + 1440) % 1440;
        int end = ((schedule.EndMinute % 1440) + 1440) % 1440;
        if (start == end) return false;
        if (start < end) return m >= start && m < end;
        return m >= start || m < end;
    }

    public static Schedule? FindActiveSchedule(AppSettings settings, string displayId, DateTime localNow)
    {
        if (!settings.General.EnableSchedules) return null;
        int minute = localNow.Hour * 60 + localNow.Minute;
        Schedule? best = null;
        int bestSpecificity = 0;
        foreach (var schedule in settings.Schedules)
        {
            if (!schedule.Enabled) continue;
            int specificity = Specificity(settings, schedule.TargetId, displayId);
            if (specificity <= 0) continue;
            if (!IsScheduleActive(schedule, minute)) continue;
            if (specificity > bestSpecificity)
            {
                best = schedule;
                bestSpecificity = specificity;
            }
        }
        return best;
    }

    public static ControlValues ResolveLevels(AppSettings settings, LevelsData? levels, string displayId)
    {
        if (levels == null) return new ControlValues();
        if (!levels.UsePreset)
        {
            return new ControlValues
            {
                Brightness = levels.IncludeBrightness ? Math.Clamp(levels.Brightness, 0, 100) : null,
                Contrast = levels.IncludeContrast ? Math.Clamp(levels.Contrast, 0, 100) : null,
                Temperature = levels.IncludeTemperature ? TemperatureMath.ClampNative(levels.Temperature) : null
            };
        }
        var preset = settings.Presets.FirstOrDefault(p => string.Equals(p.Id, levels.PresetId, StringComparison.OrdinalIgnoreCase));
        if (preset == null) return new ControlValues();
        var entry = preset.Displays.FirstOrDefault(d => string.Equals(d.DisplayId, displayId, StringComparison.OrdinalIgnoreCase));
        if (entry == null || !entry.Included) return new ControlValues();
        return new ControlValues
        {
            Brightness = entry.IncludeBrightness ? Math.Clamp(entry.Brightness, 0, 100) : null,
            Contrast = entry.IncludeContrast ? Math.Clamp(entry.Contrast, 0, 100) : null,
            Temperature = entry.IncludeTemperature ? TemperatureMath.ClampNative(entry.Temperature) : null,
            Hdr = entry.Hdr
        };
    }

    public static string NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        string p = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
        bool hasDirectory = p.Contains('\\') || p.Contains('/');
        if (Path.IsPathRooted(p) || hasDirectory)
        {
            try
            {
                p = Path.GetFullPath(p);
            }
            catch
            {
            }
        }
        return p;
    }

    public static bool PathsMatch(string? rulePath, string? candidatePath)
    {
        string rule = NormalizePath(rulePath);
        string candidate = NormalizePath(candidatePath);
        if (rule.Length == 0 || candidate.Length == 0) return false;
        if (string.Equals(rule, candidate, StringComparison.OrdinalIgnoreCase)) return true;
        bool ruleHasDirectory = rule.Contains('\\') || rule.Contains('/');
        if (!ruleHasDirectory)
        {
            return string.Equals(Path.GetFileName(rule), Path.GetFileName(candidate), StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    public static AppRuleMatch? FindWinningAppRule(AppSettings settings, string displayId, SystemSnapshot snapshot)
    {
        if (!settings.General.EnableAppRules) return null;
        string? foregroundExe = snapshot.ForegroundExecutable;
        bool foregroundValid = !snapshot.ForegroundIsShell && !string.IsNullOrWhiteSpace(foregroundExe);

        if (foregroundValid)
        {
            var foregroundRule = BestRuleForDisplay(settings, displayId, rule =>
                rule.Enabled && !rule.FullscreenOnly && PathsMatch(rule.ExecutablePath, foregroundExe));
            if (foregroundRule != null) return new AppRuleMatch(foregroundRule, AppRuleTier.Foreground);
        }

        if (snapshot.ForegroundIsFullscreen && !snapshot.ForegroundIsShell)
        {
            var fullscreenRule = BestRuleForDisplay(settings, displayId, rule =>
            {
                if (!rule.Enabled || !rule.FullscreenOnly) return false;
                if (!string.IsNullOrWhiteSpace(rule.ExecutablePath) && !PathsMatch(rule.ExecutablePath, foregroundExe)) return false;
                if (rule.HostOnly && !string.Equals(snapshot.FullscreenHostDisplayId, displayId, StringComparison.OrdinalIgnoreCase)) return false;
                return true;
            });
            if (fullscreenRule != null) return new AppRuleMatch(fullscreenRule, AppRuleTier.Fullscreen);
        }

        var runningRule = BestRuleForDisplay(settings, displayId, rule =>
            rule.Enabled && !rule.FullscreenOnly && !string.IsNullOrWhiteSpace(rule.ExecutablePath) && snapshot.IsProcessRunning(rule.ExecutablePath));
        if (runningRule != null) return new AppRuleMatch(runningRule, AppRuleTier.Running);

        return null;
    }

    private static AppRule? BestRuleForDisplay(AppSettings settings, string displayId, Func<AppRule, bool> predicate)
    {
        AppRule? best = null;
        int bestSpecificity = 0;
        foreach (var rule in settings.AppRules)
        {
            if (!predicate(rule)) continue;
            int specificity = Specificity(settings, rule.TargetId, displayId);
            if (specificity <= 0) continue;
            if (specificity > bestSpecificity)
            {
                best = rule;
                bestSpecificity = specificity;
            }
        }
        return best;
    }

    public static TriggerScopeSettings FindTriggerScope(AppSettings settings, string displayId)
    {
        var scopes = settings.Triggers.Scopes;
        var exact = scopes.FirstOrDefault(s => string.Equals(s.TargetId, displayId, StringComparison.OrdinalIgnoreCase));
        if (exact != null) return exact;
        foreach (var scope in scopes)
        {
            if (scope.TargetId == Scopes.All) continue;
            if (Specificity(settings, scope.TargetId, displayId) == 2) return scope;
        }
        return settings.Triggers.AllScope;
    }

    public static bool IsTriggerConditionActive(TriggerCondition condition, TriggerRuleConfig config, SystemSnapshot snapshot) => condition switch
    {
        TriggerCondition.Idle => snapshot.IdleSeconds >= Math.Max(1, config.DelaySeconds),
        TriggerCondition.Lock => snapshot.IsLocked,
        TriggerCondition.LowBattery => snapshot.HasBattery && snapshot.BatteryPercent >= 0 && snapshot.BatteryPercent <= config.ThresholdPercent,
        TriggerCondition.Battery => snapshot.HasBattery && snapshot.OnBattery,
        _ => false
    };

    public static TriggerMatch? FindActiveTrigger(AppSettings settings, string displayId, SystemSnapshot snapshot)
    {
        if (!settings.General.EnableTriggers) return null;
        var scope = FindTriggerScope(settings, displayId);
        foreach (var condition in settings.Triggers.PriorityOrder)
        {
            var config = scope.Get(condition);
            if (!config.Enabled) continue;
            if (!IsTriggerConditionActive(condition, config, snapshot)) continue;
            return new TriggerMatch(condition, config, scope);
        }
        return null;
    }

    public static DisplayEvaluation EvaluateDisplay(AppSettings settings, DisplaySetting baseline, string displayId, SystemSnapshot snapshot, PauseFlags pauses)
    {
        var evaluation = new DisplayEvaluation
        {
            DisplayId = displayId,
            BaselineBrightness = Math.Clamp(baseline.Brightness, 0, 100),
            BaselineContrast = Math.Clamp(baseline.Contrast, 0, 100),
            BaselineTemperature = TemperatureMath.ClampNative(baseline.Temperature),
            Pauses = pauses
        };
        evaluation.Brightness = evaluation.BaselineBrightness;
        evaluation.Contrast = evaluation.BaselineContrast;
        evaluation.Temperature = evaluation.BaselineTemperature;

        var schedule = FindActiveSchedule(settings, displayId, snapshot.Now);
        ControlValues? scheduleValues = null;
        if (schedule != null)
        {
            scheduleValues = ResolveLevels(settings, schedule.Levels, displayId);
            evaluation.Schedule = schedule;
            evaluation.ScheduleValues = scheduleValues;
            if (scheduleValues.Any) evaluation.Sources.Add($"Schedule {LevelsRules.FormatMinutes(schedule.StartMinute)}–{LevelsRules.FormatMinutes(schedule.EndMinute)}");
        }

        var appRule = FindWinningAppRule(settings, displayId, snapshot);
        ControlValues? ruleValues = null;
        if (appRule != null)
        {
            ruleValues = ResolveLevels(settings, appRule.Rule.Levels, displayId);
            evaluation.AppRule = appRule;
            evaluation.AppRuleValues = ruleValues;
            if (ruleValues.Any) evaluation.Sources.Add($"App rule {appRule.Rule.ExecutablePath}");
        }

        var trigger = FindActiveTrigger(settings, displayId, snapshot);
        if (trigger != null)
        {
            evaluation.Trigger = trigger;
            evaluation.Sources.Add($"{trigger.Condition} trigger (max {trigger.Config.Brightness}%)");
        }

        if (!pauses.Brightness)
        {
            if (scheduleValues?.Brightness is int sb) evaluation.Brightness = sb;
            if (ruleValues?.Brightness is int rb) evaluation.Brightness = rb;
            if (trigger != null)
            {
                evaluation.Brightness = Math.Min(evaluation.Brightness, Math.Clamp(trigger.Config.Brightness, 0, 100));
                evaluation.UseHardwareForBrightness = trigger.Config.UseHardwareBrightness;
            }
        }

        if (!pauses.Contrast)
        {
            if (scheduleValues?.Contrast is int sc) evaluation.Contrast = sc;
            if (ruleValues?.Contrast is int rc) evaluation.Contrast = rc;
            if (trigger?.Config.ContrastEnabled == true) evaluation.Contrast = Math.Clamp(trigger.Config.Contrast, 0, 100);
        }

        if (!pauses.Temperature)
        {
            if (scheduleValues?.Temperature is int st) evaluation.Temperature = st;
            if (ruleValues?.Temperature is int rt) evaluation.Temperature = rt;
            if (trigger?.Config.TemperatureEnabled == true) evaluation.Temperature = TemperatureMath.ClampNative(trigger.Config.Temperature);
        }

        if (!pauses.Hdr)
        {
            if (scheduleValues != null && scheduleValues.Hdr != HdrMode.NoChange) evaluation.RuleHdr = scheduleValues.Hdr;
            if (ruleValues != null && ruleValues.Hdr != HdrMode.NoChange) evaluation.RuleHdr = ruleValues.Hdr;
        }
        evaluation.RuleOwnsHdr = evaluation.RuleHdr != HdrMode.NoChange;
        if (evaluation.RuleOwnsHdr) evaluation.Sources.Add("HDR " + (evaluation.RuleHdr == HdrMode.On ? "on" : "off"));

        return evaluation;
    }
}
