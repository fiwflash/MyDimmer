using System.Collections.Concurrent;

namespace MyDimmer.Core;

public sealed class HotkeyOutcome
{
    public bool Handled { get; init; }
    public bool SettingsChanged { get; init; }
    public string Message { get; init; } = "";
    public string? UiAction { get; init; }
    public bool IsError { get; init; }
}

public sealed class AutomationEngine
{
    private readonly object _sync = new();
    private readonly DisplayManager _displays;
    private readonly ISystemEnvironment _environment;
    private readonly Func<DateTime> _utcNow;
    private readonly ConcurrentDictionary<string, PauseFlags> _pauses = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DisplayEvaluation> _evaluations = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ExternalBrightnessState> _externalBrightness = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ExternalTemperatureState> _externalTemperature = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _sessionTemperature = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _sessionBrightness = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _sessionContrast = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HdrRuleState> _hdrRuleStates = new(StringComparer.OrdinalIgnoreCase);
    private AppSettings _settings;

    private sealed class HdrRuleState
    {
        public bool OriginalEnabled { get; set; }
        public bool BaselineKnown { get; set; }
        public bool? LastFailedDesired { get; set; }
    }
    private SystemSnapshot _lastSnapshot = new();

    public event Action? StateChanged;

    public AutomationEngine(AppSettings settings, DisplayManager displays, ISystemEnvironment environment, Func<DateTime>? utcNow = null)
    {
        _settings = settings;
        _displays = displays;
        _environment = environment;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    public AppSettings Settings => _settings;
    public SystemSnapshot LastSnapshot { get { lock (_sync) return _lastSnapshot; } }

    public void UpdateSettings(AppSettings settings)
    {
        lock (_sync)
        {
            _settings = settings;
            _displays.MarkAllDirty();
        }
        Tick(forceDisplayApply: true);
    }

    public PauseFlags GetPauseFlags(string displayId)
    {
        return _pauses.GetOrAdd(displayId, _ => new PauseFlags());
    }

    public DisplayEvaluation? GetEvaluation(string displayId)
    {
        lock (_sync)
        {
            return _evaluations.TryGetValue(displayId, out var evaluation) ? evaluation : null;
        }
    }

    public void Tick(bool forceDisplayApply = false)
    {
        var snapshot = _environment.Capture();
        snapshot.FullscreenHostDisplayId = snapshot.ForegroundMonitorHandle == IntPtr.Zero
            ? null
            : _displays.GetDisplayIdByMonitor(snapshot.ForegroundMonitorHandle);
        _displays.RefreshNightLightState();
        _displays.RefreshHdrStates();
        bool changed = false;
        DateTime nowUtc = _utcNow();

        lock (_sync)
        {
            _lastSnapshot = snapshot;
            var active = _displays.ActiveDisplays;
            var activeIds = active.Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var stale in _externalBrightness.Keys.Where(id => !activeIds.Contains(id)).ToList())
            {
                _externalBrightness.Remove(stale);
                changed = true;
            }
            foreach (var stale in _externalTemperature.Keys.Where(id => !activeIds.Contains(id)).ToList())
            {
                _externalTemperature.Remove(stale);
                changed = true;
            }
            foreach (var stale in _sessionTemperature.Keys.Where(id => !activeIds.Contains(id)).ToList())
            {
                _sessionTemperature.Remove(stale);
                changed = true;
            }
            foreach (var stale in _sessionBrightness.Keys.Where(id => !activeIds.Contains(id)).ToList())
            {
                _sessionBrightness.Remove(stale);
                changed = true;
            }
            foreach (var stale in _sessionContrast.Keys.Where(id => !activeIds.Contains(id)).ToList())
            {
                _sessionContrast.Remove(stale);
                changed = true;
            }

            foreach (var runtime in active)
            {
                var pauses = GetPauseFlags(runtime.Id);
                var evaluation = RuleEngine.EvaluateDisplay(_settings, runtime.Setting, runtime.Id, snapshot, pauses);
                ApplyHandoff(runtime, evaluation, pauses, nowUtc);
                if (!_evaluations.TryGetValue(runtime.Id, out var previous) || EvaluationChanged(previous, evaluation))
                {
                    changed = true;
                }
                _evaluations[runtime.Id] = evaluation;
                ApplyRuleHdr(runtime, evaluation, pauses);
                _displays.Apply(runtime, evaluation.Brightness, evaluation.Contrast, evaluation.Temperature, evaluation.UseHardwareForBrightness, forceDisplayApply);
            }
            foreach (var stale in _evaluations.Keys.Where(id => !activeIds.Contains(id)).ToList())
            {
                _evaluations.Remove(stale);
                changed = true;
            }
            foreach (var stale in _hdrRuleStates.Keys.Where(id => !activeIds.Contains(id)).ToList())
            {
                _hdrRuleStates.Remove(stale);
                changed = true;
            }
        }

        if (changed)
        {
            StateChanged?.Invoke();
        }
    }

    private void ApplyRuleHdr(DisplayRuntime runtime, DisplayEvaluation evaluation, PauseFlags pauses)
    {
        bool active = !pauses.Hdr && evaluation.RuleHdr != HdrMode.NoChange;
        if (active)
        {
            bool desired = evaluation.RuleHdr == HdrMode.On;
            if (!_hdrRuleStates.TryGetValue(runtime.Id, out var state))
            {
                state = new HdrRuleState();
                if (runtime.HdrEnabled.HasValue)
                {
                    state.BaselineKnown = true;
                    state.OriginalEnabled = runtime.HdrEnabled.Value;
                }
                _hdrRuleStates[runtime.Id] = state;
            }
            if (runtime.HdrEnabled == desired)
            {
                state.LastFailedDesired = null;
                return;
            }
            if (state.LastFailedDesired == desired) return;
            if (!_displays.ApplyHdr(runtime, desired, out _))
            {
                state.LastFailedDesired = desired;
            }
            else
            {
                state.LastFailedDesired = null;
            }
            return;
        }

        if (_hdrRuleStates.Remove(runtime.Id, out var previous) && previous.BaselineKnown && runtime.HdrEnabled != previous.OriginalEnabled)
        {
            _displays.ApplyHdr(runtime, previous.OriginalEnabled, out _);
        }
    }

    private void ApplyHandoff(DisplayRuntime runtime, DisplayEvaluation evaluation, PauseFlags pauses, DateTime nowUtc)
    {
        bool scheduleBrightness = evaluation.ScheduleValues?.Brightness != null;
        bool appBrightness = evaluation.AppRuleValues?.Brightness != null;
        bool triggerBrightness = evaluation.Trigger != null;
        evaluation.ScheduleOwnsBrightness = !pauses.Brightness && scheduleBrightness;
        evaluation.PerAppOwnsBrightness = !pauses.Brightness && appBrightness;
        evaluation.TriggerOwnsBrightness = !pauses.Brightness && triggerBrightness;
        evaluation.RuleOwnsBrightness = evaluation.ScheduleOwnsBrightness || evaluation.PerAppOwnsBrightness || evaluation.TriggerOwnsBrightness;
        bool brightnessBlocked = pauses.Brightness || evaluation.RuleOwnsBrightness;
        if (pauses.Brightness && _sessionBrightness.TryGetValue(runtime.Id, out int sessionBrightness))
        {
            evaluation.Brightness = Math.Clamp(sessionBrightness, 0, 100);
        }
        if (pauses.Contrast && _sessionContrast.TryGetValue(runtime.Id, out int sessionContrast))
        {
            evaluation.Contrast = Math.Clamp(sessionContrast, 0, 100);
        }

        if (_externalBrightness.TryGetValue(runtime.Id, out var eb))
        {
            HandoffRules.EvaluateBrightness(eb, nowUtc, brightnessBlocked);
            bool fresh = eb.IsFresh(nowUtc);
            evaluation.ExternalBrightnessActive = fresh;
            evaluation.ExternalBrightness = fresh ? eb.Brightness : null;
            evaluation.ExternalBrightnessSource = fresh ? eb.Source : null;
            if (!brightnessBlocked && eb.AppliedBrightness is int appliedBrightness)
            {
                evaluation.Brightness = Math.Clamp(appliedBrightness, 0, 100);
                evaluation.Sources.Add($"External brightness ({eb.Source})");
            }
        }

        bool appTemperature = evaluation.AppRuleValues?.Temperature != null;
        bool scheduleTemperature = evaluation.ScheduleValues?.Temperature != null;
        bool triggerTemperature = evaluation.Trigger?.Config.TemperatureEnabled == true;
        evaluation.RuleOwnsTemperature = !pauses.Temperature && (appTemperature || scheduleTemperature || triggerTemperature);
        bool temperatureBlocked = pauses.Temperature || evaluation.RuleOwnsTemperature;

        if (_externalTemperature.TryGetValue(runtime.Id, out var et))
        {
            HandoffRules.EvaluateTemperature(et, nowUtc, temperatureBlocked);
            bool fresh = et.IsFresh(nowUtc);
            evaluation.ExternalTemperatureActive = fresh;
            evaluation.ExternalTemperature = fresh ? et.Native : null;
            evaluation.ExternalTemperatureSource = fresh ? et.Source : null;
        }

        if (pauses.Temperature)
        {
            evaluation.TemperatureOwner = "manual";
            evaluation.Temperature = _sessionTemperature.TryGetValue(runtime.Id, out int pausedSessionTemp)
                ? TemperatureMath.ClampNative(pausedSessionTemp)
                : evaluation.BaselineTemperature;
        }
        else if (evaluation.RuleOwnsTemperature)
        {
            evaluation.TemperatureOwner = appTemperature ? "perApp" : "schedule";
        }
        else if (_externalTemperature.TryGetValue(runtime.Id, out var etApplied) && etApplied.AppliedNative is int externalTemp)
        {
            evaluation.TemperatureOwner = "external";
            evaluation.Temperature = TemperatureMath.ClampNative(externalTemp);
            if (!evaluation.Sources.Any(s => s.StartsWith("External temperature", StringComparison.Ordinal)))
            {
                evaluation.Sources.Add("External temperature");
            }
        }
        else if (_sessionTemperature.TryGetValue(runtime.Id, out int sessionTemp))
        {
            evaluation.TemperatureOwner = "session";
            evaluation.Temperature = TemperatureMath.ClampNative(sessionTemp);
        }
        else
        {
            evaluation.TemperatureOwner = "saved";
            evaluation.Temperature = evaluation.BaselineTemperature;
        }
    }

    private static bool EvaluationChanged(DisplayEvaluation a, DisplayEvaluation b)
    {
        return a.Brightness != b.Brightness || a.Contrast != b.Contrast || a.Temperature != b.Temperature ||
               a.UseHardwareForBrightness != b.UseHardwareForBrightness ||
               a.Pauses.Brightness != b.Pauses.Brightness || a.Pauses.Contrast != b.Pauses.Contrast || a.Pauses.Temperature != b.Pauses.Temperature ||
               a.Schedule?.Id != b.Schedule?.Id || a.AppRule?.Rule.Id != b.AppRule?.Rule.Id || a.Trigger?.Condition != b.Trigger?.Condition ||
               a.Sources.Count != b.Sources.Count || !a.Sources.SequenceEqual(b.Sources) ||
               a.RuleOwnsBrightness != b.RuleOwnsBrightness || a.TemperatureOwner != b.TemperatureOwner ||
               a.ExternalBrightnessActive != b.ExternalBrightnessActive || a.ExternalBrightness != b.ExternalBrightness || a.ExternalBrightnessSource != b.ExternalBrightnessSource ||
               a.ExternalTemperatureActive != b.ExternalTemperatureActive || a.ExternalTemperature != b.ExternalTemperature || a.ExternalTemperatureSource != b.ExternalTemperatureSource ||
               a.RuleHdr != b.RuleHdr || a.RuleOwnsHdr != b.RuleOwnsHdr;
    }

    public int GetEffectiveBrightness(DisplayRuntime runtime) => GetEvaluation(runtime.Id)?.Brightness ?? (runtime.AppliedBrightness >= 0 ? runtime.AppliedBrightness : runtime.Setting.Brightness);
    public int GetEffectiveContrast(DisplayRuntime runtime) => GetEvaluation(runtime.Id)?.Contrast ?? (runtime.AppliedContrast >= 0 ? runtime.AppliedContrast : runtime.Setting.Contrast);
    public int GetEffectiveTemperature(DisplayRuntime runtime) => GetEvaluation(runtime.Id)?.Temperature ?? runtime.Setting.Temperature;

    public string GetControlMode(DisplayRuntime runtime)
    {
        if (!runtime.Setting.Enabled) return "disabled";
        bool hardwareUsable = runtime.HardwareAvailable && !runtime.DdcFailed;
        if (runtime.Setting.Mode != DimmingMode.SoftwareOnly && hardwareUsable) return runtime.HardwareKind;
        return runtime.SoftwareAvailable ? "software" : "unknown";
    }

    private static bool IsBrightnessRuleOwned(DisplayEvaluation? evaluation, PauseFlags pauses)
    {
        if (pauses.Brightness || evaluation == null) return false;
        return evaluation.ScheduleValues?.Brightness != null || evaluation.AppRuleValues?.Brightness != null || evaluation.Trigger != null;
    }

    private static bool IsTemperatureRuleOwned(DisplayEvaluation? evaluation, PauseFlags pauses)
    {
        if (pauses.Temperature || evaluation == null) return false;
        return evaluation.AppRuleValues?.Temperature != null || evaluation.ScheduleValues?.Temperature != null || evaluation.Trigger?.Config.TemperatureEnabled == true;
    }

    private bool IsBrightnessBlockedLocked(string displayId)
    {
        var pauses = GetPauseFlags(displayId);
        if (pauses.Brightness) return true;
        _evaluations.TryGetValue(displayId, out var evaluation);
        return IsBrightnessRuleOwned(evaluation, pauses);
    }

    private bool IsTemperatureBlockedLocked(string displayId, PauseFlags pauses)
    {
        if (pauses.Temperature) return true;
        _evaluations.TryGetValue(displayId, out var evaluation);
        return IsTemperatureRuleOwned(evaluation, pauses);
    }

    public void ManualSetBrightness(IReadOnlyList<DisplayRuntime> targets, int value, bool keepRelative = true)
    {
        if (targets.Count == 0) return;
        value = Math.Clamp(value, 0, 100);
        lock (_sync)
        {
            if (targets.Count == 1)
            {
                var target = targets[0];
                target.Setting.Brightness = value;
                GetPauseFlags(target.Id).Brightness = true;
                _externalBrightness.Remove(target.Id);
                _sessionBrightness.Remove(target.Id);
            }
            else
            {
                int oldAverage = (int)Math.Round(targets.Average(GetEffectiveBrightness));
                int delta = value - oldAverage;
                bool relative = keepRelative && _settings.General.KeepBrightnessDifferences;
                foreach (var target in targets)
                {
                    target.Setting.Brightness = relative
                        ? Math.Clamp(GetEffectiveBrightness(target) + delta, 0, 100)
                        : value;
                    GetPauseFlags(target.Id).Brightness = true;
                    _externalBrightness.Remove(target.Id);
                    _sessionBrightness.Remove(target.Id);
                }
            }
        }
        Tick();
        StateChanged?.Invoke();
    }

    public void ApplyCliManualBrightness(IReadOnlyList<DisplayRuntime> targets, int value)
    {
        if (targets.Count == 0) return;
        value = Math.Clamp(value, 0, 100);
        lock (_sync)
        {
            if (targets.Count == 1)
            {
                var target = targets[0];
                _sessionBrightness[target.Id] = value;
                GetPauseFlags(target.Id).Brightness = true;
                _externalBrightness.Remove(target.Id);
            }
            else
            {
                int oldAverage = (int)Math.Round(targets.Average(GetEffectiveBrightness));
                int delta = value - oldAverage;
                bool relative = _settings.General.KeepBrightnessDifferences;
                foreach (var target in targets)
                {
                    _sessionBrightness[target.Id] = relative
                        ? Math.Clamp(GetEffectiveBrightness(target) + delta, 0, 100)
                        : value;
                    GetPauseFlags(target.Id).Brightness = true;
                    _externalBrightness.Remove(target.Id);
                }
            }
        }
        Tick();
        StateChanged?.Invoke();
    }

    public ChangeDisposition ApplyCooperativeBrightness(DisplayRuntime target, int value, string source)
    {
        value = Math.Clamp(value, 0, 100);
        ChangeDisposition disposition;
        lock (_sync)
        {
            bool blockedNow = IsBrightnessBlockedLocked(target.Id);
            if (!_externalBrightness.TryGetValue(target.Id, out var state))
            {
                state = new ExternalBrightnessState();
                _externalBrightness[target.Id] = state;
            }
            disposition = HandoffRules.RecordCooperativeBrightness(state, source, value, _utcNow(), blockedNow);
        }
        Tick();
        StateChanged?.Invoke();
        return disposition;
    }

    public void RefreshExternalBrightness(DisplayRuntime target, int value, string source)
    {
        value = Math.Clamp(value, 0, 100);
        lock (_sync)
        {
            bool blockedNow = IsBrightnessBlockedLocked(target.Id);
            if (!_externalBrightness.TryGetValue(target.Id, out var state))
            {
                state = new ExternalBrightnessState();
                _externalBrightness[target.Id] = state;
            }
            HandoffRules.RefreshBrightness(state, source, value, _utcNow(), blockedNow);
        }
        Tick();
        StateChanged?.Invoke();
    }

    public int GetCooperativeBrightnessBase(DisplayRuntime target, string source)
    {
        lock (_sync)
        {
            if (_externalBrightness.TryGetValue(target.Id, out var state) && string.Equals(state.Source, source, StringComparison.OrdinalIgnoreCase))
            {
                DateTime now = _utcNow();
                if (state.AppliedBrightness is int applied) return applied;
                if (state.IsFresh(now)) return state.Brightness;
            }
        }
        return GetEffectiveBrightness(target);
    }

    public void ManualSetContrast(IReadOnlyList<DisplayRuntime> targets, int value)
    {
        if (targets.Count == 0) return;
        value = Math.Clamp(value, 0, 100);
        lock (_sync)
        {
            foreach (var target in targets)
            {
                target.Setting.Contrast = value;
                GetPauseFlags(target.Id).Contrast = true;
                _sessionContrast.Remove(target.Id);
            }
        }
        Tick();
        StateChanged?.Invoke();
    }

    public void ApplyCliContrast(IReadOnlyList<DisplayRuntime> targets, int value)
    {
        if (targets.Count == 0) return;
        value = Math.Clamp(value, 0, 100);
        lock (_sync)
        {
            foreach (var target in targets)
            {
                _sessionContrast[target.Id] = value;
                GetPauseFlags(target.Id).Contrast = true;
            }
        }
        Tick();
        StateChanged?.Invoke();
    }

    public void ManualSetTemperature(IReadOnlyList<DisplayRuntime> targets, int native)
    {
        if (targets.Count == 0) return;
        native = TemperatureMath.ClampNative(native);
        lock (_sync)
        {
            foreach (var target in targets)
            {
                target.Setting.Temperature = native;
                GetPauseFlags(target.Id).Temperature = true;
                _sessionTemperature.Remove(target.Id);
                _externalTemperature.Remove(target.Id);
                _sessionBrightness.Remove(target.Id);
                _sessionContrast.Remove(target.Id);
            }
        }
        Tick();
        StateChanged?.Invoke();
    }

    public ChangeDisposition ApplyManualTemperature(DisplayRuntime target, int native, bool save)
    {
        native = TemperatureMath.ClampNative(native);
        lock (_sync)
        {
            var pauses = GetPauseFlags(target.Id);
            _externalTemperature.Remove(target.Id);
            bool ruleOwns = IsTemperatureRuleOwned(_evaluations.TryGetValue(target.Id, out var ev) ? ev : null, pauses);
            if (pauses.Temperature || ruleOwns)
            {
                pauses.Temperature = true;
                target.Setting.Temperature = native;
                _sessionTemperature.Remove(target.Id);
            }
            else if (save)
            {
                target.Setting.Temperature = native;
                _sessionTemperature.Remove(target.Id);
            }
            else
            {
                _sessionTemperature[target.Id] = native;
            }
        }
        Tick();
        StateChanged?.Invoke();
        return ChangeDisposition.Applied;
    }

    public ChangeDisposition ApplyCooperativeTemperature(DisplayRuntime target, int native, string source, double? requestedKelvin = null)
    {
        native = TemperatureMath.ClampNative(native);
        ChangeDisposition disposition;
        lock (_sync)
        {
            var pauses = GetPauseFlags(target.Id);
            bool blockedNow = IsTemperatureBlockedLocked(target.Id, pauses);
            if (!_externalTemperature.TryGetValue(target.Id, out var state))
            {
                state = new ExternalTemperatureState();
                _externalTemperature[target.Id] = state;
            }
            disposition = HandoffRules.RecordCooperativeTemperature(state, source, native, requestedKelvin, _utcNow(), blockedNow);
        }
        Tick();
        StateChanged?.Invoke();
        return disposition;
    }

    public void RefreshExternalTemperature(DisplayRuntime target, int native, string source, double? requestedKelvin = null)
    {
        native = TemperatureMath.ClampNative(native);
        lock (_sync)
        {
            var pauses = GetPauseFlags(target.Id);
            bool blockedNow = IsTemperatureBlockedLocked(target.Id, pauses);
            if (!_externalTemperature.TryGetValue(target.Id, out var state))
            {
                state = new ExternalTemperatureState();
                _externalTemperature[target.Id] = state;
            }
            HandoffRules.RefreshTemperature(state, source, native, requestedKelvin, _utcNow(), blockedNow);
        }
        Tick();
        StateChanged?.Invoke();
    }

    public int GetCooperativeTemperatureBase(DisplayRuntime target, string source)
    {
        lock (_sync)
        {
            if (_externalTemperature.TryGetValue(target.Id, out var state) && string.Equals(state.Source, source, StringComparison.OrdinalIgnoreCase))
            {
                DateTime now = _utcNow();
                if (state.AppliedNative is int applied) return applied;
                if (state.IsFresh(now)) return state.Native;
            }
        }
        return GetEffectiveTemperature(target);
    }

    public ChangeDisposition ResumeTemperature(DisplayRuntime target, string? source)
    {
        lock (_sync)
        {
            if (string.IsNullOrWhiteSpace(source) || source.Equals("cli", StringComparison.OrdinalIgnoreCase))
            {
                GetPauseFlags(target.Id).Temperature = false;
                _sessionTemperature.Remove(target.Id);
            }
            else if (_externalTemperature.TryGetValue(target.Id, out var state) && string.Equals(state.Source, source, StringComparison.OrdinalIgnoreCase))
            {
                _externalTemperature.Remove(target.Id);
            }
        }
        Tick();
        StateChanged?.Invoke();
        return ChangeDisposition.Released;
    }

    public void ManualReset(IReadOnlyList<DisplayRuntime> targets)
    {
        if (targets.Count == 0) return;
        lock (_sync)
        {
            foreach (var target in targets)
            {
                target.Setting.Brightness = 100;
                target.Setting.Contrast = 50;
                target.Setting.Temperature = 0;
                var pauses = GetPauseFlags(target.Id);
                pauses.Brightness = true;
                pauses.Contrast = true;
                pauses.Temperature = true;
                _externalBrightness.Remove(target.Id);
                _externalTemperature.Remove(target.Id);
                _sessionTemperature.Remove(target.Id);
                _sessionBrightness.Remove(target.Id);
                _sessionContrast.Remove(target.Id);
            }
        }
        Tick();
        StateChanged?.Invoke();
    }

    public void ApplyCliReset(IReadOnlyList<DisplayRuntime> targets, bool save)
    {
        if (targets.Count == 0) return;
        lock (_sync)
        {
            foreach (var target in targets)
            {
                var pauses = GetPauseFlags(target.Id);
                pauses.Brightness = true;
                pauses.Contrast = true;
                pauses.Temperature = true;
                _externalBrightness.Remove(target.Id);
                _externalTemperature.Remove(target.Id);
                if (save)
                {
                    target.Setting.Brightness = 100;
                    target.Setting.Contrast = 50;
                    target.Setting.Temperature = 0;
                    _sessionBrightness.Remove(target.Id);
                    _sessionContrast.Remove(target.Id);
                    _sessionTemperature.Remove(target.Id);
                }
                else
                {
                    _sessionBrightness[target.Id] = 100;
                    _sessionContrast[target.Id] = 50;
                    _sessionTemperature[target.Id] = 0;
                }
            }
        }
        Tick();
        StateChanged?.Invoke();
    }

    public int ManualApplyPreset(Preset preset, bool persist = true) => ApplyPreset(preset, persist).Applied;

    public PresetApplyResult ApplyPreset(Preset preset, bool persist = true)
    {
        int applied = 0;
        var hdrResults = new List<PresetHdrOutcome>();
        lock (_sync)
        {
            foreach (var entry in preset.Displays)
            {
                if (!entry.Included) continue;
                var runtime = _displays.GetDisplay(entry.DisplayId);
                if (runtime == null) continue;
                var pauses = GetPauseFlags(runtime.Id);
                if (entry.IncludeBrightness)
                {
                    int value = Math.Clamp(entry.Brightness, 0, 100);
                    if (persist)
                    {
                        runtime.Setting.Brightness = value;
                        _sessionBrightness.Remove(runtime.Id);
                    }
                    else
                    {
                        _sessionBrightness[runtime.Id] = value;
                    }
                    pauses.Brightness = true;
                    _externalBrightness.Remove(runtime.Id);
                }
                if (entry.IncludeContrast)
                {
                    int value = Math.Clamp(entry.Contrast, 0, 100);
                    if (persist)
                    {
                        runtime.Setting.Contrast = value;
                        _sessionContrast.Remove(runtime.Id);
                    }
                    else
                    {
                        _sessionContrast[runtime.Id] = value;
                    }
                    pauses.Contrast = true;
                }
                if (entry.IncludeTemperature)
                {
                    int value = TemperatureMath.ClampNative(entry.Temperature);
                    if (persist)
                    {
                        runtime.Setting.Temperature = value;
                        _sessionTemperature.Remove(runtime.Id);
                    }
                    else
                    {
                        _sessionTemperature[runtime.Id] = value;
                    }
                    pauses.Temperature = true;
                    _externalTemperature.Remove(runtime.Id);
                }
                if (entry.Hdr != HdrMode.NoChange)
                {
                    pauses.Hdr = true;
                    _hdrRuleStates.Remove(runtime.Id);
                    bool desired = entry.Hdr == HdrMode.On;
                    bool ok = _displays.ApplyHdr(runtime, desired, out var hdrResult);
                    hdrResults.Add(new PresetHdrOutcome
                    {
                        DisplayId = runtime.Id,
                        Label = runtime.Label,
                        Requested = entry.Hdr,
                        Success = ok,
                        Supported = hdrResult.Supported,
                        Enabled = hdrResult.Enabled,
                        Error = ok ? null : hdrResult.Error
                    });
                }
                applied++;
            }
            _displays.MarkAllDirty();
        }
        Tick();
        StateChanged?.Invoke();
        return new PresetApplyResult { Applied = applied, HdrResults = hdrResults };
    }

    public void ResumeAutomation(IReadOnlyList<DisplayRuntime> targets)
    {
        lock (_sync)
        {
            foreach (var target in targets)
            {
                GetPauseFlags(target.Id).Clear();
                _sessionBrightness.Remove(target.Id);
                _sessionContrast.Remove(target.Id);
                _sessionTemperature.Remove(target.Id);
            }
        }
        Tick(forceDisplayApply: true);
        StateChanged?.Invoke();
    }

    public bool TryResumeBrightnessContrast(DisplayRuntime target, int expectedBrightness, out int previousBrightness, out int currentBrightness)
    {
        lock (_sync)
        {
            previousBrightness = GetEffectiveBrightness(target);
            currentBrightness = previousBrightness;
            if (previousBrightness != expectedBrightness) return false;
            GetPauseFlags(target.Id).ClearBrightnessAndContrast();
            _sessionBrightness.Remove(target.Id);
            _sessionContrast.Remove(target.Id);
            return true;
        }
    }

    public void NotifyStateChanged() => StateChanged?.Invoke();

    public int SetDdcEnabled(IReadOnlyList<DisplayRuntime> targets, bool enabled)
    {
        int changed = 0;
        lock (_sync)
        {
            foreach (var target in targets)
            {
                if (enabled)
                {
                    if (!target.HardwareAvailable) continue;
                    if (target.Setting.Mode == DimmingMode.SoftwareOnly)
                    {
                        target.Setting.Mode = DimmingMode.HardwareSoftware;
                        changed++;
                    }
                    target.DdcFailed = false;
                    target.HardwareFailures = 0;
                    target.LastHardwareTarget = null;
                }
                else
                {
                    if (target.Setting.Mode != DimmingMode.SoftwareOnly)
                    {
                        target.Setting.Mode = DimmingMode.SoftwareOnly;
                        target.Setting.Brightness = 100;
                        _externalBrightness.Remove(target.Id);
                        _sessionBrightness.Remove(target.Id);
                        changed++;
                    }
                }
                target.Dirty = true;
            }
        }
        Tick(forceDisplayApply: true);
        StateChanged?.Invoke();
        return changed;
    }

    public void SetDdcPreference(IReadOnlyList<DisplayRuntime> targets, bool enableDdc)
    {
        lock (_sync)
        {
            foreach (var target in targets)
            {
                if (enableDdc)
                {
                    if (!target.HardwareAvailable) continue;
                    if (target.Setting.Mode == DimmingMode.SoftwareOnly) target.Setting.Mode = DimmingMode.HardwareSoftware;
                    target.DdcFailed = false;
                    target.HardwareFailures = 0;
                    target.LastHardwareTarget = null;
                }
                else
                {
                    if (target.Setting.Mode != DimmingMode.SoftwareOnly) target.Setting.Mode = DimmingMode.SoftwareOnly;
                }
                target.Dirty = true;
            }
        }
        Tick(forceDisplayApply: true);
        StateChanged?.Invoke();
    }

    public void ResumeSoftware(IReadOnlyList<DisplayRuntime> targets)
    {
        lock (_sync)
        {
            foreach (var target in targets)
            {
                target.Setting.SoftwarePaused = false;
                target.Dirty = true;
            }
        }
        Tick(forceDisplayApply: true);
        StateChanged?.Invoke();
    }

    public void RetryHardware(string displayId)
    {
        _displays.RetryHardware(displayId);
        Tick(forceDisplayApply: true);
    }

    public bool HasPauses(IReadOnlyList<DisplayRuntime> targets)
    {
        return targets.Any(t => GetPauseFlags(t.Id).Any);
    }

    public string BuildStatus(IReadOnlyList<DisplayRuntime> targets)
    {
        if (targets.Count == 0) return "No display selected";
        var lines = new List<string>();
        foreach (var runtime in targets)
        {
            var evaluation = GetEvaluation(runtime.Id);
            if (evaluation == null) continue;
            var parts = new List<string>();
            if (!runtime.Setting.Enabled) parts.Add("control disabled");
            if (evaluation.Sources.Count > 0) parts.AddRange(evaluation.Sources);
            if (evaluation.ExternalBrightnessActive && !evaluation.RuleOwnsBrightness) parts.Add("external sensor");
            var pauses = GetPauseFlags(runtime.Id);
            var pauseParts = new List<string>();
            if (pauses.Brightness) pauseParts.Add("brightness");
            if (pauses.Contrast) pauseParts.Add("contrast");
            if (pauses.Temperature) pauseParts.Add("temperature");
            if (pauses.Hdr) pauseParts.Add("hdr");
            if (pauseParts.Count > 0) parts.Add("paused: " + string.Join(", ", pauseParts));
            if (parts.Count == 0) parts.Add("manual levels");
            if (targets.Count == 1)
            {
                lines.Add(string.Join(" · ", parts));
            }
            else if (parts.Count > 1 || parts[0] != "manual levels")
            {
                lines.Add($"{runtime.Label}: {string.Join(" · ", parts)}");
            }
        }
        if (lines.Count == 0) return "No automation active";
        string text = string.Join(" | ", lines);
        return text.Length > 260 ? text[..257] + "..." : text;
    }

    public string GetEffectiveSummary(IReadOnlyList<DisplayRuntime> targets)
    {
        if (targets.Count == 0) return "";
        if (targets.Count == 1)
        {
            var t = targets[0];
            return $"{GetEffectiveBrightness(t)}% · {GetEffectiveContrast(t)}% · {TemperatureMath.Label(GetEffectiveTemperature(t))}";
        }
        return $"{targets.Count} displays";
    }

    public HotkeyOutcome ExecuteHotkey(HotkeyBinding binding)
    {
        var targets = _displays.ResolveTarget(binding.TargetId);
        switch (binding.Action)
        {
            case HotkeyAction.BrightnessUp:
            case HotkeyAction.BrightnessDown:
            {
                if (targets.Count == 0) return Error("No target display");
                int step = binding.Value <= 0 ? 10 : Math.Clamp(binding.Value, 1, 100);
                int current = (int)Math.Round(targets.Average(GetEffectiveBrightness));
                int next = Math.Clamp(current + (binding.Action == HotkeyAction.BrightnessUp ? step : -step), 0, 100);
                ManualSetBrightness(targets, next);
                return Changed($"Brightness {next}%");
            }
            case HotkeyAction.SetBrightness:
            {
                if (targets.Count == 0) return Error("No target display");
                int next = Math.Clamp(binding.Value, 0, 100);
                ManualSetBrightness(targets, next);
                return Changed($"Brightness {next}%");
            }
            case HotkeyAction.ContrastUp:
            case HotkeyAction.ContrastDown:
            {
                if (targets.Count == 0) return Error("No target display");
                int step = binding.Value <= 0 ? 10 : Math.Clamp(binding.Value, 1, 100);
                int current = (int)Math.Round(targets.Average(GetEffectiveContrast));
                int next = Math.Clamp(current + (binding.Action == HotkeyAction.ContrastUp ? step : -step), 0, 100);
                ManualSetContrast(targets, next);
                return Changed($"Contrast {next}%");
            }
            case HotkeyAction.SetContrast:
            {
                if (targets.Count == 0) return Error("No target display");
                int next = Math.Clamp(binding.Value, 0, 100);
                ManualSetContrast(targets, next);
                return Changed($"Contrast {next}%");
            }
            case HotkeyAction.Warmer:
            case HotkeyAction.Cooler:
            {
                if (targets.Count == 0) return Error("No target display");
                int step = binding.Value <= 0 ? 10 : Math.Clamp(binding.Value, 1, 100);
                int current = (int)Math.Round(targets.Average(GetEffectiveTemperature));
                int next = TemperatureMath.ClampNative(current + (binding.Action == HotkeyAction.Warmer ? -step : step));
                ManualSetTemperature(targets, next);
                return Changed(TemperatureMath.Label(next));
            }
            case HotkeyAction.SetTemperature:
            {
                if (targets.Count == 0) return Error("No target display");
                int next = TemperatureMath.ClampNative(binding.Value);
                ManualSetTemperature(targets, next);
                return Changed(TemperatureMath.Label(next));
            }
            case HotkeyAction.ResetLevels:
            {
                if (targets.Count == 0) return Error("No target display");
                ManualReset(targets);
                return Changed("Reset levels");
            }
            case HotkeyAction.ApplyPreset:
            {
                var preset = _settings.Presets.FirstOrDefault(p => p.Id == binding.PresetId);
                if (preset == null) return Error("Preset not found");
                var applyResult = ApplyPreset(preset);
                string presetMessage = $"Preset {preset.Name} applied ({applyResult.Applied} displays)";
                if (applyResult.HdrFailed) presetMessage += " · " + applyResult.HdrWarning;
                return Changed(presetMessage);
            }
            case HotkeyAction.ShowHideWindow:
                return new HotkeyOutcome { Handled = true, UiAction = "show-hide", Message = "Show/hide MyDimmer" };
            case HotkeyAction.CycleDisplays:
                return new HotkeyOutcome { Handled = true, UiAction = "cycle-displays", Message = "Cycle displays" };
            case HotkeyAction.ResumeAutomation:
                if (targets.Count == 0) return Error("No target display");
                ResumeAutomation(targets);
                return new HotkeyOutcome { Handled = true, SettingsChanged = false, Message = "Automation resumed" };
            default:
                return Error("Unknown action");
        }
    }

    private static HotkeyOutcome Error(string message) => new() { Handled = false, IsError = true, Message = message };
    private static HotkeyOutcome Changed(string message) => new() { Handled = true, SettingsChanged = true, Message = message };
}
