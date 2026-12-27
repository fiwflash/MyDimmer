using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace MyDimmer.Core;

public sealed class DisplayRuntime
{
    public DisplaySetting Setting { get; internal set; } = null!;
    public string Id { get; internal set; } = "";
    public string Identity { get; internal set; } = "";
    public string DeviceName { get; internal set; } = "";
    public IntPtr HMonitor { get; internal set; }
    public string Label { get; internal set; } = "";
    public string Model { get; internal set; } = "";
    public string Adapter { get; internal set; } = "";
    public bool IsPrimary { get; internal set; }
    public NativeMethods.RECT Bounds { get; internal set; }
    public bool HardwareAvailable { get; internal set; }
    public string HardwareKind { get; internal set; } = "none";
    public string HardwareDetail { get; internal set; } = "DDC/CI unavailable";
    public bool HardwareUsesGetMonitorBrightness { get; internal set; }
    public string? WmiInstanceName { get; internal set; }
    internal NativeMethods.PHYSICAL_MONITOR[]? PhysicalMonitors { get; set; }
    internal int PhysicalIndex { get; set; } = -1;

    public bool DdcFailed { get; internal set; }
    public int HardwareFailures { get; internal set; }
    public int HardwareMin { get; internal set; }
    public int HardwareMax { get; internal set; } = 100;
    public int HardwareCurrent { get; internal set; }
    public int OriginalHardwareValue { get; internal set; } = -1;
    internal int? LastHardwareTarget { get; set; }
    public bool HardwareTouched { get; internal set; }

    public bool SoftwareAvailable { get; internal set; }
    public bool? HdrSupported { get; internal set; }
    public bool? HdrEnabled { get; internal set; }
    public string? HdrError { get; internal set; }
    public bool HdrKnown => HdrEnabled.HasValue;
    internal IntPtr Hdc { get; set; }
    public bool ExpectedRampIsIdentity { get; internal set; } = true;
    internal ushort[]? ExpectedRamp { get; set; }

    public int AppliedBrightness { get; internal set; } = 100;
    public int AppliedContrast { get; internal set; } = 50;
    public int AppliedTemperature { get; internal set; }
    public bool AppliedUseHardwareForBrightness { get; internal set; }
    public bool AppliedHardwarePath { get; internal set; }
    public bool AppliedCombinedPath { get; internal set; }
    internal bool Dirty { get; set; } = true;

    internal ushort[]? NightLightBaseRamp { get; set; }
    internal string? CapabilitiesString { get; set; }
    internal HashSet<byte>? AdvertisedVcp { get; set; }
    internal bool CapabilitiesQueried { get; set; }
    public DisplayDdcHealth Health { get; internal set; } = new();

    public bool IsHardwareUsable => HardwareAvailable && !DdcFailed && Setting.Enabled;
    public bool IsSoftwareActive => Setting.Enabled && SoftwareAvailable && !Setting.SoftwarePaused;
    public string ModeLabel => Setting.Mode switch
    {
        DimmingMode.HardwareOnly => "Hardware only",
        DimmingMode.HardwareSoftware => "Hardware + software",
        _ => "Software only"
    };
}

public sealed class VcpReadOutcome
{
    public bool Ok { get; init; }
    public int Current { get; init; }
    public int Max { get; init; }
    public double ElapsedMs { get; init; }
    public string? ErrorCode { get; init; }
    public string? Error { get; init; }
    public bool? Advertised { get; init; }
}

public sealed class VcpWriteOutcome
{
    public bool Ok { get; set; }
    public string? ErrorCode { get; set; }
    public string? Error { get; set; }
    public int? PreviousValue { get; set; }
    public int Value { get; set; }
    public int? Max { get; set; }
    public double ElapsedMs { get; set; }
    public bool? Advertised { get; set; }
    public bool? Verified { get; set; }
    public string VerificationStatus { get; set; } = "notRequested";
    public int? ActualValue { get; set; }
}

public sealed class VcpListOutcome
{
    public bool Ok { get; init; }
    public string? ErrorCode { get; init; }
    public string? Error { get; init; }
    public bool CapabilitiesAvailable { get; init; }
    public List<(VcpFeatureInfo Feature, bool? Advertised)> Features { get; init; } = new();
}

public sealed class DisplayManager : IDisposable
{
    private readonly object _sync = new();
    private readonly List<DisplayRuntime> _active = new();
    private readonly DdcHealthStore _healthStore;
    private AppSettings _settings;
    private bool _disposed;
    private long _lastDdcOperationTicks;
    private bool? _nightLightOn;

    public event Action? DisplaysChanged;

    public DisplayManager(AppSettings settings, DdcHealthStore? healthStore = null)
    {
        _settings = settings;
        _healthStore = healthStore ?? new DdcHealthStore();
    }

    public AppSettings Settings => _settings;
    public DdcHealthStore HealthStore => _healthStore;
    public bool NightLightKnown => _nightLightOn.HasValue;
    public bool NightLightDetected => _nightLightOn == true;
    public IReadOnlyList<DisplayRuntime> ActiveDisplays
    {
        get
        {
            lock (_sync)
            {
                return _active.ToList();
            }
        }
    }

    public int ActiveCount { get { lock (_sync) return _active.Count; } }
    public bool SettingsDirty { get; set; }

    public IReadOnlyList<DisplaySetting> RememberedDisplays
    {
        get
        {
            lock (_sync)
            {
                var activeIds = _active.Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                return _settings.Displays.Where(d => !activeIds.Contains(d.Id)).ToList();
            }
        }
    }

    public string AdapterSummary
    {
        get
        {
            lock (_sync)
            {
                return string.Join(" / ", _active.Select(d => d.Adapter).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct());
            }
        }
    }

    public void UpdateSettings(AppSettings settings)
    {
        lock (_sync)
        {
            _settings = settings;
            var byId = settings.Displays.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var runtime in _active)
            {
                if (byId.TryGetValue(runtime.Id, out var setting))
                {
                    runtime.Setting = setting;
                    runtime.Dirty = true;
                }
            }
        }
        DisplaysChanged?.Invoke();
    }

    public void Refresh()
    {
        List<DisplayRuntime> old;
        lock (_sync)
        {
            old = _active.ToList();
        }
        foreach (var runtime in old)
        {
            ReleaseRuntime(runtime);
        }

        var rawMonitors = EnumerateRawMonitors();
        var wmiMonitors = WmiBrightness.Probe();
        var active = new List<DisplayRuntime>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        lock (_sync)
        {
            foreach (var raw in rawMonitors)
            {
                var runtime = BuildRuntime(raw, wmiMonitors, rawMonitors.Count);
                active.Add(runtime);
                seenIds.Add(runtime.Id);

                var setting = _settings.Displays.FirstOrDefault(s => string.Equals(s.Id, runtime.Id, StringComparison.OrdinalIgnoreCase));
                if (setting == null)
                {
                    setting = new DisplaySetting
                    {
                        Id = runtime.Id,
                        Mode = runtime.HardwareAvailable ? DimmingMode.HardwareSoftware : DimmingMode.SoftwareOnly,
                        Brightness = 100,
                        Contrast = 50,
                        Temperature = 0,
                        Enabled = true
                    };
                    _settings.Displays.Add(setting);
                    SettingsDirty = true;
                }
                if (setting.DeviceName != runtime.DeviceName || setting.Label != runtime.Label || setting.Model != runtime.Model || setting.Adapter != runtime.Adapter)
                {
                    setting.DeviceName = runtime.DeviceName;
                    setting.Label = runtime.Label;
                    setting.Model = runtime.Model;
                    setting.Adapter = runtime.Adapter;
                    SettingsDirty = true;
                }
                if (setting.LastSeenUtc == null || DateTime.UtcNow - setting.LastSeenUtc.Value > TimeSpan.FromMinutes(5))
                {
                    setting.LastSeenUtc = DateTime.UtcNow;
                }
                runtime.Setting = setting;
                if (setting.Mode != DimmingMode.SoftwareOnly)
                {
                    runtime.Dirty = true;
                }
            }
            if (BuiltInPresets.EnsureDisplays(_settings)) SettingsDirty = true;
            _active.Clear();
            _active.AddRange(active);
        }
        DisplaysChanged?.Invoke();
    }

    public void RefreshHdrStates()
    {
        bool anyChanged = false;
        lock (_sync)
        {
            if (_disposed) return;
            foreach (var runtime in _active)
            {
                var info = HdrManager.Query(runtime.DeviceName, runtime.Identity);
                bool? supported = info.Known ? info.Supported : null;
                bool? enabled = info.Known ? info.Enabled : null;
                if (runtime.HdrSupported != supported || runtime.HdrEnabled != enabled || runtime.HdrError != info.Error)
                {
                    runtime.HdrSupported = supported;
                    runtime.HdrEnabled = enabled;
                    runtime.HdrError = info.Error;
                    runtime.Dirty = true;
                    anyChanged = true;
                }
            }
        }
        if (anyChanged) DisplaysChanged?.Invoke();
    }

    public bool ApplyHdr(DisplayRuntime runtime, bool enabled, out HdrSetResult result)
    {
        lock (_sync)
        {
            if (_disposed)
            {
                result = new HdrSetResult { Ok = false, Error = "Display manager is shutting down." };
                return false;
            }
            var res = HdrManager.Set(runtime.DeviceName, enabled, runtime.Identity);
            var info = HdrManager.Query(runtime.DeviceName, runtime.Identity);
            runtime.HdrSupported = info.Known ? info.Supported : null;
            runtime.HdrEnabled = info.Known ? info.Enabled : null;
            runtime.HdrError = res.Ok ? info.Error : (res.Error ?? info.Error);
            runtime.Dirty = true;
            result = res;
            return res.Ok;
        }
    }

    public DisplayRuntime? GetDisplay(string id)
    {
        lock (_sync)
        {
            return _active.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
        }
    }

    public DisplayRuntime? GetPrimary()
    {
        lock (_sync)
        {
            return _active.FirstOrDefault(d => d.IsPrimary) ?? _active.FirstOrDefault();
        }
    }

    public string? GetDisplayIdByMonitor(IntPtr hmon)
    {
        lock (_sync)
        {
            return _active.FirstOrDefault(d => d.HMonitor == hmon)?.Id;
        }
    }

    public bool IsGroup(string targetId) => _settings.LinkedGroups.Any(g => string.Equals(g.Id, targetId, StringComparison.OrdinalIgnoreCase));

    public string GetGroupName(string targetId) => _settings.LinkedGroups.FirstOrDefault(g => string.Equals(g.Id, targetId, StringComparison.OrdinalIgnoreCase))?.Name ?? targetId;

    public string DescribeScope(string targetId)
    {
        if (targetId == Scopes.All) return "All displays";
        var group = _settings.LinkedGroups.FirstOrDefault(g => string.Equals(g.Id, targetId, StringComparison.OrdinalIgnoreCase));
        if (group != null) return $"Group: {group.Name}";
        var display = _settings.Displays.FirstOrDefault(d => string.Equals(d.Id, targetId, StringComparison.OrdinalIgnoreCase));
        if (display != null) return display.Label;
        return targetId;
    }

    public List<DisplayRuntime> ResolveTarget(string? targetId)
    {
        lock (_sync)
        {
            if (string.IsNullOrWhiteSpace(targetId) || string.Equals(targetId, "all", StringComparison.OrdinalIgnoreCase) || targetId == Scopes.All)
            {
                return _active.ToList();
            }
            if (string.Equals(targetId, "primary", StringComparison.OrdinalIgnoreCase))
            {
                var primary = _active.FirstOrDefault(d => d.IsPrimary) ?? _active.FirstOrDefault();
                return primary == null ? new List<DisplayRuntime>() : new List<DisplayRuntime> { primary };
            }
            if (targetId.StartsWith("display_", StringComparison.OrdinalIgnoreCase) && int.TryParse(targetId[8..], out int index))
            {
                if (index >= 1 && index <= _active.Count) return new List<DisplayRuntime> { _active[index - 1] };
                return new List<DisplayRuntime>();
            }
            var group = _settings.LinkedGroups.FirstOrDefault(g => string.Equals(g.Id, targetId, StringComparison.OrdinalIgnoreCase));
            if (group != null)
            {
                return _active.Where(d => group.DisplayIds.Contains(d.Id, StringComparer.OrdinalIgnoreCase)).ToList();
            }
            var display = _active.FirstOrDefault(d => string.Equals(d.Id, targetId, StringComparison.OrdinalIgnoreCase));
            return display == null ? new List<DisplayRuntime>() : new List<DisplayRuntime> { display };
        }
    }

    public List<DisplayRuntime> ResolveScope(string targetId)
    {
        return ResolveTarget(targetId);
    }

    public bool ScopeAppliesTo(string targetId, string displayId)
    {
        if (targetId == Scopes.All) return true;
        var display = _settings.Displays.FirstOrDefault(d => string.Equals(d.Id, displayId, StringComparison.OrdinalIgnoreCase));
        if (display != null)
        {
            return string.Equals(targetId, displayId, StringComparison.OrdinalIgnoreCase);
        }
        var group = _settings.LinkedGroups.FirstOrDefault(g => string.Equals(g.Id, targetId, StringComparison.OrdinalIgnoreCase));
        return group != null && group.DisplayIds.Contains(displayId, StringComparer.OrdinalIgnoreCase);
    }

    public int GetScopeSpecificity(string targetId, string displayId)
    {
        if (string.Equals(targetId, displayId, StringComparison.OrdinalIgnoreCase)) return 3;
        var group = _settings.LinkedGroups.FirstOrDefault(g => string.Equals(g.Id, targetId, StringComparison.OrdinalIgnoreCase));
        if (group != null && group.DisplayIds.Contains(displayId, StringComparer.OrdinalIgnoreCase)) return 2;
        if (targetId == Scopes.All) return 1;
        return 0;
    }

    public void MarkAllDirty()
    {
        lock (_sync)
        {
            foreach (var runtime in _active) runtime.Dirty = true;
        }
    }

    public void Apply(DisplayRuntime runtime, int brightness, int contrast, int temperature, bool useHardwareForBrightness = false, bool force = false)
    {
        lock (_sync)
        {
            if (_disposed) return;
            brightness = Math.Clamp(brightness, 0, 100);
            contrast = Math.Clamp(contrast, 0, 100);
            temperature = TemperatureMath.ClampNative(temperature);

            if (!force && !runtime.Dirty &&
                runtime.AppliedBrightness == brightness &&
                runtime.AppliedContrast == contrast &&
                runtime.AppliedTemperature == temperature &&
                runtime.AppliedUseHardwareForBrightness == useHardwareForBrightness)
            {
                return;
            }

            ApplyCore(runtime, brightness, contrast, temperature, useHardwareForBrightness);
            runtime.AppliedBrightness = brightness;
            runtime.AppliedContrast = contrast;
            runtime.AppliedTemperature = temperature;
            runtime.AppliedUseHardwareForBrightness = useHardwareForBrightness;
            runtime.Dirty = false;
        }
    }

    public void ApplyBaseline(DisplayRuntime runtime, bool force = true)
    {
        Apply(runtime, runtime.Setting.Brightness, runtime.Setting.Contrast, runtime.Setting.Temperature, false, force);
    }

    public void ApplyAllBaseline(bool force = true)
    {
        foreach (var runtime in ActiveDisplays)
        {
            ApplyBaseline(runtime, force);
        }
    }

    private void ApplyCore(DisplayRuntime runtime, int brightness, int contrast, int temperature, bool useHardwareForBrightness)
    {
        var setting = runtime.Setting;
        if (!setting.Enabled)
        {
            RestoreIdentity(runtime);
            RestoreHardwareIfTouched(runtime);
            runtime.AppliedHardwarePath = false;
            runtime.AppliedCombinedPath = false;
            return;
        }

        bool hdrActive = runtime.HdrEnabled == true;
        bool hwUsable = runtime.HardwareAvailable && !runtime.DdcFailed;
        bool hardwareRequestedForBrightness = useHardwareForBrightness || setting.Mode != DimmingMode.SoftwareOnly;
        bool usingHardware = hardwareRequestedForBrightness && hwUsable;
        bool combined = false;
        bool softwareBrightness = true;
        bool fallback = false;

        if (usingHardware && useHardwareForBrightness)
        {
            softwareBrightness = false;
        }
        else if (usingHardware && setting.Mode == DimmingMode.HardwareOnly)
        {
            softwareBrightness = false;
        }
        else if (usingHardware && setting.Mode == DimmingMode.HardwareSoftware)
        {
            combined = true;
            softwareBrightness = true;
        }
        else
        {
            softwareBrightness = true;
            if (hardwareRequestedForBrightness && !hwUsable) fallback = true;
        }

        if (usingHardware)
        {
            int target;
            if (hdrActive)
            {
                target = MapHardwareValue(runtime, brightness);
                softwareBrightness = false;
                combined = false;
            }
            else if (softwareBrightness)
            {
                int hwLogical = GammaMath.CombinedHardwareLogical(brightness);
                double fraction = (hwLogical - GammaMath.CombinedCrossover) / (double)(100 - GammaMath.CombinedCrossover);
                int min = runtime.HardwareMin;
                int max = Math.Max(min, runtime.HardwareMax);
                target = (int)Math.Round(min + fraction * (max - min));
            }
            else
            {
                target = MapHardwareValue(runtime, brightness);
            }
            if (!WriteHardware(runtime, target))
            {
                runtime.DdcFailed = true;
                runtime.HardwareFailures++;
                runtime.LastHardwareTarget = null;
                TrackHealth(runtime, _ => { });
                usingHardware = false;
                combined = false;
                softwareBrightness = true;
                fallback = true;
            }
        }

        if (!usingHardware && setting.Mode == DimmingMode.SoftwareOnly && runtime.HardwareTouched)
        {
            RestoreHardwareIfTouched(runtime);
        }

        if (setting.SoftwarePaused)
        {
            RestoreIdentity(runtime);
            runtime.AppliedHardwarePath = usingHardware;
            runtime.AppliedCombinedPath = false;
            return;
        }

        if (hdrActive)
        {
            RestoreIdentity(runtime);
            runtime.AppliedHardwarePath = usingHardware;
            runtime.AppliedCombinedPath = false;
            return;
        }

        bool enhanced = _settings.General.UseEnhancedSoftwareDimming;
        ushort[]? nightLightBase = _nightLightOn == true ? runtime.NightLightBaseRamp : null;
        ushort[] ramp;
        if (softwareBrightness)
        {
            ramp = GammaMath.BuildRamp(brightness, contrast, temperature, combined, softwareBrightnessEnabled: true, enhanced: enhanced, nightLightBase: nightLightBase);
        }
        else
        {
            ramp = GammaMath.BuildRamp(100, contrast, temperature, combined: false, softwareBrightnessEnabled: false, enhanced: enhanced, nightLightBase: nightLightBase);
        }

        if (GammaMath.IsIdentity(ramp))
        {
            RestoreIdentity(runtime);
        }
        else
        {
            SetRamp(runtime, ramp);
        }

        runtime.AppliedHardwarePath = usingHardware;
        runtime.AppliedCombinedPath = usingHardware && combined;
        if (fallback)
        {
            runtime.Dirty = false;
        }
    }

    private int MapHardwareValue(DisplayRuntime runtime, int logical)
    {
        logical = Math.Clamp(logical, 0, 100);
        int min = runtime.HardwareMin;
        int max = Math.Max(runtime.HardwareMin, runtime.HardwareMax);
        return (int)Math.Round(min + logical / 100.0 * (max - min));
    }

    private bool WriteHardware(DisplayRuntime runtime, int target)
    {
        if (!runtime.HardwareAvailable) return false;
        target = Math.Clamp(target, runtime.HardwareMin, runtime.HardwareMax);
        if (runtime.LastHardwareTarget == target) return true;

        bool ok = false;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            if (runtime.HardwareKind == "ddc")
            {
                if (runtime.PhysicalMonitors == null || runtime.PhysicalIndex < 0) return false;
                var handle = runtime.PhysicalMonitors[runtime.PhysicalIndex].hPhysicalMonitor;
                ok = runtime.HardwareUsesGetMonitorBrightness
                    ? NativeMethods.SetMonitorBrightness(handle, (uint)target)
                    : NativeMethods.SetVCPFeature(handle, (byte)NativeMethods.VCP_BRIGHTNESS, (uint)target);
            }
            else if (runtime.HardwareKind == "wmi" && !string.IsNullOrEmpty(runtime.WmiInstanceName))
            {
                ok = WmiBrightness.TrySet(runtime.WmiInstanceName, target);
            }
        }
        catch
        {
            ok = false;
        }
        sw.Stop();

        if (ok)
        {
            runtime.LastHardwareTarget = target;
            runtime.HardwareCurrent = target;
            runtime.HardwareTouched = true;
            if (runtime.HardwareKind == "ddc")
            {
                TrackHealth(runtime, h =>
                {
                    h.WriteSuccessCount++;
                    h.LastWriteUtc = DateTime.UtcNow;
                    h.ConsecutiveFailures = 0;
                });
            }
        }
        else
        {
            TrackHealth(runtime, h =>
            {
                h.WriteFailureCount++;
                h.ConsecutiveFailures++;
                h.LastWriteUtc = DateTime.UtcNow;
                h.LastError = $"Hardware brightness write failed (value {target}).";
                h.LastErrorUtc = DateTime.UtcNow;
            });
        }
        return ok;
    }

    private void SetRamp(DisplayRuntime runtime, ushort[] ramp)
    {
        if (runtime.Hdc == IntPtr.Zero)
        {
            runtime.SoftwareAvailable = false;
            runtime.ExpectedRamp = null;
            runtime.ExpectedRampIsIdentity = true;
            return;
        }
        try
        {
            if (NativeMethods.SetDeviceGammaRamp(runtime.Hdc, ramp))
            {
                runtime.ExpectedRamp = (ushort[])ramp.Clone();
                runtime.ExpectedRampIsIdentity = GammaMath.IsIdentity(ramp);
                runtime.SoftwareAvailable = true;
            }
            else
            {
                runtime.SoftwareAvailable = false;
            }
        }
        catch
        {
            runtime.SoftwareAvailable = false;
        }
    }

    private void RestoreIdentity(DisplayRuntime runtime)
    {
        if (runtime.Hdc == IntPtr.Zero)
        {
            runtime.ExpectedRamp = null;
            runtime.ExpectedRampIsIdentity = true;
            return;
        }
        if (runtime.ExpectedRamp != null && runtime.ExpectedRampIsIdentity) return;
        try
        {
            NativeMethods.SetDeviceGammaRamp(runtime.Hdc, GammaMath.IdentityRamp());
        }
        catch
        {
        }
        runtime.ExpectedRamp = null;
        runtime.ExpectedRampIsIdentity = true;
    }

    private void RestoreHardwareIfTouched(DisplayRuntime runtime)
    {
        if (!runtime.HardwareTouched || runtime.HardwareKind == "none") return;
        if (runtime.OriginalHardwareValue >= 0)
        {
            try
            {
                if (runtime.HardwareKind == "ddc" && runtime.PhysicalMonitors != null && runtime.PhysicalIndex >= 0)
                {
                    var handle = runtime.PhysicalMonitors[runtime.PhysicalIndex].hPhysicalMonitor;
                    if (runtime.HardwareUsesGetMonitorBrightness)
                        NativeMethods.SetMonitorBrightness(handle, (uint)Math.Clamp(runtime.OriginalHardwareValue, runtime.HardwareMin, runtime.HardwareMax));
                    else
                        NativeMethods.SetVCPFeature(handle, (byte)NativeMethods.VCP_BRIGHTNESS, (uint)Math.Clamp(runtime.OriginalHardwareValue, runtime.HardwareMin, runtime.HardwareMax));
                    runtime.HardwareCurrent = runtime.OriginalHardwareValue;
                }
                else if (runtime.HardwareKind == "wmi" && !string.IsNullOrEmpty(runtime.WmiInstanceName))
                {
                    WmiBrightness.TrySet(runtime.WmiInstanceName, runtime.OriginalHardwareValue);
                    runtime.HardwareCurrent = runtime.OriginalHardwareValue;
                }
            }
            catch
            {
            }
        }
        runtime.LastHardwareTarget = null;
        runtime.HardwareTouched = false;
    }

    public void RetryHardware(string displayId)
    {
        var runtime = GetDisplay(displayId);
        if (runtime == null) return;
        lock (_sync)
        {
            runtime.DdcFailed = false;
            runtime.HardwareFailures = 0;
            runtime.LastHardwareTarget = null;
            runtime.Dirty = true;
            if (runtime.HardwareKind == "ddc")
            {
                TrackHealth(runtime, h => { h.ConsecutiveFailures = 0; });
            }
            ApplyBaseline(runtime, force: true);
        }
        DisplaysChanged?.Invoke();
    }

    public bool RefreshNightLightState()
    {
        bool? current = NightLightDetector.IsOn();
        lock (_sync)
        {
            if (current == _nightLightOn) return false;
            _nightLightOn = current;
            foreach (var runtime in _active)
            {
                if (current == true)
                {
                    runtime.NightLightBaseRamp = null;
                    if (runtime.Hdc != IntPtr.Zero && (runtime.ExpectedRamp == null || runtime.ExpectedRampIsIdentity || !runtime.SoftwareAvailable))
                    {
                        try
                        {
                            var probe = new ushort[3 * 256];
                            if (NativeMethods.GetDeviceGammaRamp(runtime.Hdc, probe) && !GammaMath.IsIdentity(probe))
                            {
                                runtime.NightLightBaseRamp = probe;
                            }
                        }
                        catch
                        {
                            runtime.NightLightBaseRamp = null;
                        }
                    }
                }
                else
                {
                    runtime.NightLightBaseRamp = null;
                }
                runtime.Dirty = true;
            }
            return true;
        }
    }

    public void GuardTick()
    {
        RefreshNightLightState();
        lock (_sync)
        {
            if (_disposed) return;
            foreach (var runtime in _active)
            {
                if (!runtime.Setting.Enabled || runtime.Setting.SoftwarePaused) continue;
                if (runtime.HdrEnabled == true) continue;
                if (!runtime.SoftwareAvailable || runtime.Hdc == IntPtr.Zero) continue;
                if (runtime.ExpectedRamp == null || runtime.ExpectedRampIsIdentity) continue;
                try
                {
                    var current = new ushort[3 * 256];
                    if (NativeMethods.GetDeviceGammaRamp(runtime.Hdc, current) && !GammaMath.RampApproximatelyEquals(current, runtime.ExpectedRamp, 12))
                    {
                        NativeMethods.SetDeviceGammaRamp(runtime.Hdc, runtime.ExpectedRamp);
                    }
                }
                catch
                {
                }
            }
        }
    }

    private bool TryGetDdcHandle(DisplayRuntime runtime, out IntPtr handle)
    {
        handle = IntPtr.Zero;
        if (runtime.HardwareKind != "ddc" || runtime.PhysicalMonitors == null) return false;
        if (runtime.PhysicalIndex < 0 || runtime.PhysicalIndex >= runtime.PhysicalMonitors.Length) return false;
        handle = runtime.PhysicalMonitors[runtime.PhysicalIndex].hPhysicalMonitor;
        return true;
    }

    private void ThrottleDdc()
    {
        long now = Environment.TickCount64;
        long wait = 45 - (now - _lastDdcOperationTicks);
        if (wait > 0) Thread.Sleep((int)wait);
        _lastDdcOperationTicks = Environment.TickCount64;
    }

    private void EnsureCapabilities(DisplayRuntime runtime)
    {
        if (runtime.CapabilitiesQueried) return;
        runtime.CapabilitiesQueried = true;
        runtime.CapabilitiesString = null;
        runtime.AdvertisedVcp = null;
        if (!TryGetDdcHandle(runtime, out var handle))
        {
            TrackHealth(runtime, _ => { });
            return;
        }
        try
        {
            if (NativeMethods.GetCapabilitiesStringLength(handle, out uint len) && len > 0 && len <= 8192)
            {
                var buffer = new byte[len];
                if (NativeMethods.CapabilitiesRequestAndCapabilitiesReply(handle, buffer, len))
                {
                    int end = Array.IndexOf(buffer, (byte)0);
                    string text = Encoding.ASCII.GetString(buffer, 0, end < 0 ? buffer.Length : end).Trim();
                    if (text.Length > 0)
                    {
                        runtime.CapabilitiesString = text;
                        runtime.AdvertisedVcp = VcpCapabilities.Parse(text);
                    }
                }
            }
        }
        catch
        {
            runtime.CapabilitiesString = null;
            runtime.AdvertisedVcp = null;
        }
        TrackHealth(runtime, h =>
        {
            h.CapabilitiesAvailable = runtime.AdvertisedVcp != null;
            h.CapabilitiesSummary = runtime.CapabilitiesString is { Length: > 160 } s ? s[..160] : runtime.CapabilitiesString;
            h.AdvertisedVcpCount = runtime.AdvertisedVcp?.Count ?? 0;
        });
    }

    private VcpReadOutcome ReadVcpCore(DisplayRuntime runtime, byte code)
    {
        if (!TryGetDdcHandle(runtime, out var handle))
        {
            return new VcpReadOutcome { ErrorCode = "vcpUnavailable", Error = "DDC/CI VCP path is not available on this display." };
        }
        ThrottleDdc();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool ok = false;
        uint cur = 0, max = 0;
        try
        {
            ok = NativeMethods.GetVCPFeatureAndVCPFeatureReply(handle, code, out _, out cur, out max);
        }
        catch
        {
            ok = false;
        }
        sw.Stop();
        double ms = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
        bool timeout = !ok && ms >= 1500;
        TrackHealth(runtime, h =>
        {
            h.LastReadUtc = DateTime.UtcNow;
            h.LastReadLatencyMs = ms;
            int priorSamples = h.ReadSuccessCount + h.ReadFailureCount;
            h.AverageReadLatencyMs = priorSamples == 0 || !h.AverageReadLatencyMs.HasValue
                ? ms
                : Math.Round((h.AverageReadLatencyMs.Value * priorSamples + ms) / (priorSamples + 1), 1);
            h.MaxReadLatencyMs = Math.Max(h.MaxReadLatencyMs ?? 0, ms);
            if (ok)
            {
                h.ReadSuccessCount++;
                h.CanReadDdc = true;
                h.ConsecutiveFailures = 0;
            }
            else
            {
                h.ReadFailureCount++;
                h.ConsecutiveFailures++;
                if (timeout) h.TimeoutCount++;
                h.LastError = timeout ? $"VCP read 0x{code:X2} timed out." : $"VCP read 0x{code:X2} failed.";
                h.LastErrorUtc = DateTime.UtcNow;
            }
        });
        if (!ok)
        {
            return new VcpReadOutcome
            {
                ElapsedMs = ms,
                ErrorCode = timeout ? "vcpTimeout" : "vcpReadFailed",
                Error = timeout ? "DDC/CI VCP read timed out." : "DDC/CI VCP read failed."
            };
        }
        TrackHealth(runtime, _ => { });
        return new VcpReadOutcome { Ok = true, Current = (int)cur, Max = (int)max, ElapsedMs = ms };
    }

    public VcpReadOutcome GetVcp(DisplayRuntime runtime, byte code)
    {
        lock (_sync)
        {
            if (runtime.Setting == null) return new VcpReadOutcome { ErrorCode = "vcpUnavailable", Error = "Display is not available." };
            if (!TryGetDdcHandle(runtime, out _))
            {
                return new VcpReadOutcome { ErrorCode = "vcpUnavailable", Error = "DDC/CI VCP path is not available on this display." };
            }
            EnsureCapabilities(runtime);
            var read = ReadVcpCore(runtime, code);
            bool? advertised = runtime.AdvertisedVcp == null ? null : runtime.AdvertisedVcp.Contains(code);
            return new VcpReadOutcome
            {
                Ok = read.Ok,
                Current = read.Current,
                Max = read.Max,
                ElapsedMs = read.ElapsedMs,
                ErrorCode = read.ErrorCode,
                Error = read.Error,
                Advertised = advertised
            };
        }
    }

    public VcpListOutcome ListVcp(DisplayRuntime runtime)
    {
        lock (_sync)
        {
            if (!TryGetDdcHandle(runtime, out _))
            {
                return new VcpListOutcome { ErrorCode = "vcpListFailed", Error = "DDC/CI VCP path is not available on this display." };
            }
            EnsureCapabilities(runtime);
            var features = VcpCatalog.ListedFeatures
                .Select(f => (f, runtime.AdvertisedVcp == null ? (bool?)null : runtime.AdvertisedVcp.Contains(f.Code)))
                .ToList();
            return new VcpListOutcome
            {
                Ok = true,
                CapabilitiesAvailable = runtime.AdvertisedVcp != null,
                Features = features
            };
        }
    }

    public VcpWriteOutcome SetVcp(DisplayRuntime runtime, VcpFeatureInfo feature, int value, bool force, bool? verify)
    {
        lock (_sync)
        {
            var outcome = new VcpWriteOutcome { Value = value, Ok = false };
            if (!feature.Writable)
            {
                outcome.ErrorCode = "vcpWriteUnsupported";
                outcome.Error = $"{feature.Name} ({feature.CodeHex}) is read-only and not enabled for writes.";
                return outcome;
            }
            if (!TryGetDdcHandle(runtime, out var handle))
            {
                outcome.ErrorCode = "vcpUnavailable";
                outcome.Error = "DDC/CI VCP path is not available on this display.";
                return outcome;
            }
            EnsureCapabilities(runtime);
            outcome.Advertised = runtime.AdvertisedVcp == null ? null : runtime.AdvertisedVcp.Contains(feature.Code);
            if (outcome.Advertised == false && !force)
            {
                outcome.ErrorCode = "vcpUnsupported";
                outcome.Error = $"Monitor did not advertise {feature.Name} ({feature.CodeHex}). Re-run with --force to try anyway.";
                return outcome;
            }

            var prior = ReadVcpCore(runtime, feature.Code);
            if (!prior.Ok)
            {
                if (feature.Type == VcpCodeType.Continuous)
                {
                    outcome.ErrorCode = "vcpReadRequired";
                    outcome.Error = $"A successful read is required before writing {feature.Name}: {prior.Error}";
                    return outcome;
                }
            }
            else
            {
                outcome.PreviousValue = prior.Current;
                if (feature.Type == VcpCodeType.Continuous)
                {
                    outcome.Max = prior.Max;
                    if (value > prior.Max)
                    {
                        outcome.ErrorCode = "vcpUnsupportedValue";
                        outcome.Error = $"Value {value} exceeds the monitor-reported maximum {prior.Max} for {feature.Name}.";
                        return outcome;
                    }
                }
            }

            ThrottleDdc();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool ok;
            try
            {
                ok = NativeMethods.SetVCPFeature(handle, feature.Code, (uint)value);
            }
            catch
            {
                ok = false;
            }
            sw.Stop();
            double ms = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
            outcome.ElapsedMs = ms;
            bool timeout = !ok && ms >= 1500;
            TrackHealth(runtime, h =>
            {
                h.LastWriteUtc = DateTime.UtcNow;
                if (ok)
                {
                    h.WriteSuccessCount++;
                    h.ConsecutiveFailures = 0;
                }
                else
                {
                    h.WriteFailureCount++;
                    h.ConsecutiveFailures++;
                    if (timeout) h.TimeoutCount++;
                    h.LastError = timeout ? $"VCP write 0x{feature.Code:X2} timed out." : $"VCP write 0x{feature.Code:X2} failed.";
                    h.LastErrorUtc = DateTime.UtcNow;
                }
            });
            if (!ok)
            {
                outcome.ErrorCode = timeout ? "vcpTimeout" : "vcpWriteFailed";
                outcome.Error = timeout ? "DDC/CI VCP write timed out." : "DDC/CI VCP write failed.";
                return outcome;
            }

            runtime.LastHardwareTarget = null;
            if (feature.Code == VcpCatalog.BrightnessCode)
            {
                runtime.HardwareCurrent = Math.Clamp(value, runtime.HardwareMin, runtime.HardwareMax);
                runtime.HardwareTouched = true;
            }
            outcome.Ok = true;

            if (verify != true)
            {
                outcome.Verified = false;
                outcome.VerificationStatus = "notRequested";
                return outcome;
            }
            if (feature.VerifySkippedAfterWrite)
            {
                outcome.Verified = false;
                outcome.VerificationStatus = "skippedAfterHardwareStateChange";
                return outcome;
            }
            var readback = ReadVcpCore(runtime, feature.Code);
            if (!readback.Ok)
            {
                outcome.Ok = false;
                outcome.Verified = false;
                outcome.VerificationStatus = readback.ErrorCode == "vcpTimeout" ? "readbackTimeout" : "readbackFailed";
                outcome.ErrorCode = "vcpVerifyFailed";
                outcome.Error = "VCP write was sent but verification readback failed.";
                return outcome;
            }
            if (readback.Current == value)
            {
                outcome.Verified = true;
                outcome.VerificationStatus = "matched";
                return outcome;
            }
            outcome.Ok = false;
            outcome.Verified = false;
            outcome.VerificationStatus = "mismatch";
            outcome.ActualValue = readback.Current;
            outcome.ErrorCode = "vcpVerifyFailed";
            outcome.Error = $"VCP verification failed: monitor reported {readback.Current} after writing {value}.";
            return outcome;
        }
    }

    public DisplayDdcHealth RunHealthCheck(DisplayRuntime runtime)
    {
        lock (_sync)
        {
            DateTime now = DateTime.UtcNow;
            if (!TryGetDdcHandle(runtime, out _))
            {
                return TrackHealth(runtime, h =>
                {
                    h.LastCheckUtc = now;
                    h.ChecksRun++;
                    h.LastHealthCheckLatencyMs = null;
                    h.LastHealthCheckValue = null;
                    h.LastHealthCheckMax = null;
                });
            }
            runtime.CapabilitiesQueried = false;
            EnsureCapabilities(runtime);
            var read = ReadVcpCore(runtime, VcpCatalog.BrightnessCode);
            return TrackHealth(runtime, h =>
            {
                h.LastCheckUtc = now;
                h.ChecksRun++;
                h.LastHealthCheckLatencyMs = read.ElapsedMs;
                if (read.Ok)
                {
                    h.LastHealthCheckValue = read.Current;
                    h.LastHealthCheckMax = read.Max;
                    h.KnownGoodCount++;
                    h.CanReadDdc = true;
                }
                else
                {
                    h.LastError = read.Error;
                    h.LastErrorUtc = now;
                }
            });
        }
    }

    public void RestoreOnExit(bool restoreHardware, bool restoreSoftware)
    {
        lock (_sync)
        {
            foreach (var runtime in _active)
            {
                if (restoreSoftware)
                {
                    RestoreIdentity(runtime);
                }
                if (restoreHardware)
                {
                    RestoreHardwareIfTouched(runtime);
                }
            }
        }
    }

    public void Shutdown(bool restoreHardware, bool restoreSoftware)
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var runtime in _active)
            {
                if (restoreSoftware) RestoreIdentity(runtime);
                if (restoreHardware) RestoreHardwareIfTouched(runtime);
                ReleaseRuntime(runtime);
            }
            _active.Clear();
        }
    }

    public void Dispose()
    {
        Shutdown(restoreHardware: false, restoreSoftware: true);
    }

    private static void ReleaseRuntime(DisplayRuntime runtime)
    {
        if (runtime.PhysicalMonitors != null)
        {
            try
            {
                NativeMethods.DestroyPhysicalMonitors((uint)runtime.PhysicalMonitors.Length, runtime.PhysicalMonitors);
            }
            catch
            {
            }
            runtime.PhysicalMonitors = null;
        }
        if (runtime.Hdc != IntPtr.Zero)
        {
            try
            {
                NativeMethods.DeleteDC(runtime.Hdc);
            }
            catch
            {
            }
            runtime.Hdc = IntPtr.Zero;
        }
    }

    private sealed class RawMonitor
    {
        public IntPtr HMonitor;
        public string DeviceName = "";
        public string AdapterName = "";
        public string DeviceId = "";
        public string StableId = "";
        public string Model = "";
        public string Label = "";
        public bool IsPrimary;
        public NativeMethods.RECT Bounds;
    }

    private static List<RawMonitor> EnumerateRawMonitors()
    {
        var adapters = new List<(string DeviceName, string DeviceString)>();
        for (uint i = 0; i < 64; i++)
        {
            var dd = new NativeMethods.DISPLAY_DEVICE { cb = Marshal.SizeOf<NativeMethods.DISPLAY_DEVICE>() };
            if (!NativeMethods.EnumDisplayDevices(null, i, ref dd, 0)) break;
            adapters.Add((dd.DeviceName ?? "", dd.DeviceString ?? ""));
        }

        var raw = new List<RawMonitor>();
        NativeMethods.MonitorEnumProc callback = (IntPtr hMonitor, IntPtr hdc, ref NativeMethods.RECT rect, IntPtr data) =>
        {
            var info = new NativeMethods.MONITORINFOEX { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>() };
            if (!NativeMethods.GetMonitorInfo(hMonitor, ref info)) return true;
            string deviceName = info.szDevice ?? "";
            string adapterName = adapters.FirstOrDefault(a => string.Equals(a.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase)).DeviceString ?? "";

            string deviceId = "";
            string model = "";
            NativeMethods.DISPLAY_DEVICE? chosenMonitor = null;
            NativeMethods.DISPLAY_DEVICE? firstMonitor = null;
            for (uint monitorIndex = 0; monitorIndex < 16; monitorIndex++)
            {
                var candidate = new NativeMethods.DISPLAY_DEVICE { cb = Marshal.SizeOf<NativeMethods.DISPLAY_DEVICE>() };
                if (!NativeMethods.EnumDisplayDevices(deviceName, monitorIndex, ref candidate, NativeMethods.EDD_GET_DEVICE_INTERFACE_NAME)) break;
                firstMonitor ??= candidate;
                if ((candidate.StateFlags & NativeMethods.DISPLAY_DEVICE_ACTIVE) != 0)
                {
                    chosenMonitor = candidate;
                    break;
                }
            }
            chosenMonitor ??= firstMonitor;
            if (chosenMonitor.HasValue)
            {
                var mon = chosenMonitor.Value;
                deviceId = mon.DeviceID ?? "";
                model = ReadMonitorModelFromEdid(deviceId) ?? CleanMonitorString(mon.DeviceString);
            }
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                var fallback = new NativeMethods.DISPLAY_DEVICE { cb = Marshal.SizeOf<NativeMethods.DISPLAY_DEVICE>() };
                if (NativeMethods.EnumDisplayDevices(deviceName, 0, ref fallback, 0))
                {
                    deviceId = fallback.DeviceID ?? "";
                    if (string.IsNullOrWhiteSpace(model)) model = CleanMonitorString(fallback.DeviceString);
                }
            }
            if (string.IsNullOrWhiteSpace(deviceId)) deviceId = deviceName + "|" + adapterName;
            model = CleanMonitorString(model);
            string number = new string(deviceName.Where(char.IsDigit).ToArray());
            string displayWord = string.IsNullOrEmpty(number) ? "Display" : "Display " + number;
            string label = string.IsNullOrWhiteSpace(model) ? displayWord : $"{displayWord} ({model})";

            raw.Add(new RawMonitor
            {
                HMonitor = hMonitor,
                DeviceName = deviceName,
                AdapterName = adapterName,
                DeviceId = deviceId,
                StableId = "dd_" + Sha256Hex(deviceId)[..16],
                Model = model,
                Label = label,
                IsPrimary = (info.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0,
                Bounds = info.rcMonitor
            });
            return true;
        };
        NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        return raw;
    }

    private DisplayRuntime BuildRuntime(RawMonitor raw, List<WmiBrightness.WmiMonitorInfo> wmiMonitors, int activeCount)
    {
        var runtime = new DisplayRuntime
        {
            Id = raw.StableId,
            Identity = raw.DeviceId,
            DeviceName = raw.DeviceName,
            HMonitor = raw.HMonitor,
            Label = raw.Label,
            Model = raw.Model,
            Adapter = raw.AdapterName,
            IsPrimary = raw.IsPrimary,
            Bounds = raw.Bounds
        };

        ProbeDdc(runtime);
        if (!runtime.HardwareAvailable)
        {
            WmiBrightness.WmiMonitorInfo? match = wmiMonitors.FirstOrDefault(w => WmiBrightness.MatchesDevice(w.InstanceName, raw.DeviceId));
            if (match == null && wmiMonitors.Count == 1 && activeCount == 1)
            {
                match = wmiMonitors[0];
            }
            if (match != null)
            {
                runtime.HardwareAvailable = true;
                runtime.HardwareKind = "wmi";
                runtime.HardwareDetail = "WMI hardware brightness available";
                runtime.WmiInstanceName = match.InstanceName;
                runtime.HardwareMin = 0;
                runtime.HardwareMax = 100;
                runtime.HardwareCurrent = match.CurrentBrightness;
                runtime.OriginalHardwareValue = match.CurrentBrightness;
            }
        }
        runtime.Health = TrackHealth(runtime, _ => { });

        try
        {
            runtime.Hdc = NativeMethods.CreateDC("DISPLAY", raw.DeviceName, null, IntPtr.Zero);
            if (runtime.Hdc != IntPtr.Zero)
            {
                var probe = new ushort[3 * 256];
                runtime.SoftwareAvailable = NativeMethods.GetDeviceGammaRamp(runtime.Hdc, probe);
            }
        }
        catch
        {
            runtime.SoftwareAvailable = false;
        }

        RefreshHdrState(runtime);
        runtime.AppliedBrightness = -1;
        runtime.AppliedContrast = -1;
        runtime.AppliedTemperature = int.MinValue;
        runtime.OriginalHardwareValue = runtime.HardwareAvailable ? runtime.HardwareCurrent : -1;
        return runtime;
    }

    private static void RefreshHdrState(DisplayRuntime runtime)
    {
        var info = HdrManager.Query(runtime.DeviceName, runtime.Identity);
        runtime.HdrSupported = info.Known ? info.Supported : null;
        runtime.HdrEnabled = info.Known ? info.Enabled : null;
        runtime.HdrError = info.Error;
    }

    private void ProbeDdc(DisplayRuntime runtime)
    {
        try
        {
            if (!NativeMethods.GetNumberOfPhysicalMonitorsFromHMONITOR(runtime.HMonitor, out uint count) || count == 0) return;
            var monitors = new NativeMethods.PHYSICAL_MONITOR[count];
            if (!NativeMethods.GetPhysicalMonitorsFromHMONITOR(runtime.HMonitor, count, monitors)) return;
            runtime.PhysicalMonitors = monitors;

            for (int i = 0; i < monitors.Length; i++)
            {
                var handle = monitors[i].hPhysicalMonitor;
                if (NativeMethods.GetMonitorBrightness(handle, out uint min, out uint cur, out uint max) && max > min)
                {
                    runtime.PhysicalIndex = i;
                    runtime.HardwareAvailable = true;
                    runtime.HardwareKind = "ddc";
                    runtime.HardwareUsesGetMonitorBrightness = true;
                    runtime.HardwareMin = (int)min;
                    runtime.HardwareMax = (int)max;
                    runtime.HardwareCurrent = (int)cur;
                    runtime.OriginalHardwareValue = (int)cur;
                    runtime.HardwareDetail = $"DDC/CI available (VCP 0x10, hardware range {min}-{max})";
                    TrackHealth(runtime, h =>
                    {
                        h.LastProbeUtc = DateTime.UtcNow;
                        h.CanReadDdc = true;
                        h.KnownGoodCount++;
                        h.LastReadUtc = DateTime.UtcNow;
                    });
                    return;
                }
                if (NativeMethods.GetVCPFeatureAndVCPFeatureReply(handle, (byte)NativeMethods.VCP_BRIGHTNESS, out _, out uint curVcp, out uint maxVcp) && maxVcp > 0)
                {
                    runtime.PhysicalIndex = i;
                    runtime.HardwareAvailable = true;
                    runtime.HardwareKind = "ddc";
                    runtime.HardwareUsesGetMonitorBrightness = false;
                    runtime.HardwareMin = 0;
                    runtime.HardwareMax = (int)maxVcp;
                    runtime.HardwareCurrent = (int)curVcp;
                    runtime.OriginalHardwareValue = (int)curVcp;
                    runtime.HardwareDetail = $"DDC/CI available (VCP 0x10, hardware range 0-{maxVcp})";
                    TrackHealth(runtime, h =>
                    {
                        h.LastProbeUtc = DateTime.UtcNow;
                        h.CanReadDdc = true;
                        h.KnownGoodCount++;
                        h.LastReadUtc = DateTime.UtcNow;
                    });
                    return;
                }
            }
            runtime.HardwareDetail = "DDC/CI not supported or blocked (using software dimming)";
            TrackHealth(runtime, h => { h.LastProbeUtc = DateTime.UtcNow; });
        }
        catch
        {
            runtime.HardwareAvailable = false;
            runtime.HardwareDetail = "DDC/CI probe failed (using software dimming)";
            TrackHealth(runtime, h =>
            {
                h.LastProbeUtc = DateTime.UtcNow;
                h.LastError = "DDC/CI probe failed.";
                h.LastErrorUtc = DateTime.UtcNow;
            });
        }
    }

    private DisplayDdcHealth TrackHealth(DisplayRuntime runtime, Action<DisplayDdcHealth> mutate)
    {
        var snapshot = _healthStore.Update(runtime.Id, h =>
        {
            h.Label = runtime.Label;
            h.Model = runtime.Model;
            h.Adapter = runtime.Adapter;
            h.HardwareAvailable = runtime.HardwareAvailable;
            h.HardwareKind = runtime.HardwareKind;
            h.DdcFailed = runtime.DdcFailed;
            h.HardwareMin = runtime.HardwareMin;
            h.HardwareMax = runtime.HardwareMax;
            h.OriginalHardwareValue = runtime.HardwareAvailable ? runtime.OriginalHardwareValue : null;
            h.DdcWritePath = runtime.HardwareKind switch
            {
                "ddc" => runtime.HardwareUsesGetMonitorBrightness ? "GetMonitorBrightness / SetMonitorBrightness" : "GetVCPFeature / SetVCPFeature (0x10)",
                "wmi" => "WMI WmiMonitorBrightnessMethods",
                _ => null
            };
            h.CapabilitiesAvailable = runtime.CapabilitiesQueried ? runtime.AdvertisedVcp != null : h.CapabilitiesAvailable;
            h.AdvertisedVcpCount = runtime.CapabilitiesQueried ? (runtime.AdvertisedVcp?.Count ?? 0) : h.AdvertisedVcpCount;
            mutate(h);
        });
        runtime.Health = snapshot;
        return snapshot;
    }

    public DisplayDdcHealth GetHealth(string displayId) => _healthStore.Get(displayId);

    public void ResetHealthStatistics(string displayId)
    {
        _healthStore.ResetStatistics(displayId);
        var runtime = GetDisplay(displayId);
        if (runtime != null)
        {
            lock (_sync)
            {
                TrackHealth(runtime, _ => { });
            }
        }
    }

    private static string CleanMonitorString(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        string v = value.Trim();
        if (v.Equals("Generic PnP Monitor", StringComparison.OrdinalIgnoreCase)) return "";
        return v;
    }

    private static string? ReadMonitorModelFromEdid(string deviceId)
    {
        try
        {
            string normalized = deviceId;
            if (normalized.StartsWith(@"\\?\", StringComparison.Ordinal)) normalized = normalized[4..];
            var parts = normalized.Split('#');
            if (parts.Length < 3) return null;
            string hwid = parts[1];
            string instance = parts[2];
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{hwid}\{instance}\Device Parameters");
            if (key?.GetValue("EDID") is not byte[] edid || edid.Length < 128) return null;
            for (int offset = 54; offset <= 108; offset += 18)
            {
                if (edid[offset] == 0 && edid[offset + 1] == 0 && edid[offset + 3] == 0xFC)
                {
                    var chars = new List<char>();
                    for (int i = 5; i < 18; i++)
                    {
                        byte b = edid[offset + i];
                        if (b == 0x0A || b == 0) break;
                        if (b >= 32 && b < 127) chars.Add((char)b);
                    }
                    string name = new string(chars.ToArray()).Trim();
                    if (name.Length > 0) return name;
                }
            }
        }
        catch
        {
        }
        return null;
    }

    private static string Sha256Hex(string value)
    {
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
