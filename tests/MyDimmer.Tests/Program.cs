using MyDimmer.Core;

namespace MyDimmer.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    private static int Main()
    {
        Run("Gamma: neutral ramp is identity", TestNeutralRamp);
        Run("Gamma: combined brightness crossover at 30%", TestCombinedCrossover);
        Run("Gamma: software floor is dark but not black", TestSoftwareFloor);
        Run("Gamma: contrast changes midpoint", TestContrast);
        Run("Temperature: warm and cool channel shifts", TestTemperatureChannels);
        Run("Temperature: native and Kelvin conversions", TestTemperatureConversions);
        Run("Temperature: labels", TestTemperatureLabels);
        Run("Settings: save, load, clone, normalize", TestSettingsRoundTrip);
        Run("Schedules: daytime and overnight windows", TestScheduleWindows);
        Run("Schedules: precedence and disabled state", TestSchedulePrecedence);
        Run("Levels: custom flags and preset resolution", TestLevelsResolution);
        Run("App rules: path matching", TestPathMatching);
        Run("App rules: tier and scope precedence", TestAppRulePrecedence);
        Run("App rules: fullscreen host-only and fullscreen precedence", TestFullscreenRules);
        Run("App rules: running process tier", TestRunningTier);
        Run("Triggers: conditions and thresholds", TestTriggerConditions);
        Run("Triggers: priority and scope override", TestTriggerPriorityAndScope);
        Run("Evaluate: composition, cap, and pauses", TestEvaluateComposition);
        Run("Evaluate: globals disable automation", TestGlobalsDisableAutomation);
        Run("Hotkeys: formatting and validation", TestHotkeys);
        Run("Gamma: enhanced software dimming floor", TestEnhancedSoftwareDimming);
        Run("Gamma: compose adjustment on Night Light base ramp", TestNightLightCompose);
        Run("Night Light: registry blob decoding", TestNightLightDecode);
        Run("VCP: catalog resolution, values, and capabilities parsing", TestVcpCatalog);
        Run("DDC health: grading, store round trip, reset", TestDdcHealth);
        Run("Handoff: cooperative brightness apply, defer, handoff, expiry", TestHandoffBrightness);
        Run("Handoff: refresh-only and applied sticky value", TestHandoffBrightnessRefresh);
        Run("Handoff: temperature apply, defer, refresh, expiry", TestHandoffTemperature);
        Run("Settings: new themes and enhanced dimming normalize", TestPhase2Settings);
        Run("Presets: built-in catalog seeding, display backfill, delete respect", TestBuiltInPresets);
        Run("Presets: HDR mode resolution and automation precedence", TestPresetHdrResolution);
        Run("Settings: HDR preset fields round trip and legacy defaults", TestHdrPresetSerialization);

        Console.WriteLine();
        Console.WriteLine($"Tests passed: {_passed}, failed: {_failed}");
        return _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine("PASS  " + name);
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine("FAIL  " + name + " -> " + ex.Message);
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Equal<T>(T expected, T actual, string name)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{name}: expected {expected}, got {actual}");
    }

    private static void TestNeutralRamp()
    {
        var ramp = GammaMath.BuildRamp(100, 50, 0, combined: false);
        Assert(GammaMath.RampEquals(ramp, GammaMath.IdentityRamp()), "neutral ramp should equal identity");
        Assert(GammaMath.IsIdentity(GammaMath.BuildRamp(100, 50, 0, combined: true)), "combined 100 neutral should equal identity");
    }

    private static void TestCombinedCrossover()
    {
        Equal(30, GammaMath.CombinedHardwareLogical(10), "combined hardware clamp low");
        Equal(75, GammaMath.CombinedHardwareLogical(75), "combined hardware inside");
        Equal(100, GammaMath.CombinedHardwareLogical(140), "combined hardware clamp high");
        Assert(GammaMath.RampEquals(GammaMath.BuildRamp(30, 50, 0, true), GammaMath.IdentityRamp()), "combined 30% has no software dimming");
        Assert(!GammaMath.RampEquals(GammaMath.BuildRamp(29, 50, 0, true), GammaMath.IdentityRamp()), "combined below 30% adds software dimming");
        Assert(GammaMath.BuildRamp(29, 50, 0, true)[128] < GammaMath.IdentityRamp()[128], "combined 29% should darken midtones");
        Assert(Math.Abs(GammaMath.SoftwareScaleForBrightness(0, true) - 0.2) < 1e-9, "combined 0% scale");
        Assert(Math.Abs(GammaMath.SoftwareScaleForBrightness(15, true) - 0.6) < 1e-9, "combined 15% midpoint of software range");
        Assert(Math.Abs(GammaMath.SoftwareScaleForBrightness(50, false) - 0.6) < 1e-9, "software-only 50% scale");
    }

    private static void TestSoftwareFloor()
    {
        var ramp = GammaMath.BuildRamp(0, 50, 0, combined: false);
        var identity = GammaMath.IdentityRamp();
        Equal((ushort)32768, ramp[255], "0% software top is clamped to the Windows GDI floor");
        Assert(ramp[128] > 0, "0% must not output black everywhere");
        Assert(ramp[128] < identity[128], "0% should be darker than identity");
        Assert(ramp[128] < 7000, "0% midtone should be deeply dimmed: " + ramp[128]);
        Assert(GammaMath.IsGdiSafe(ramp), "0% ramp must satisfy GDI +/-32768 identity bounds and be monotonic");
        foreach (int brightness in new[] { 0, 5, 15, 29, 35, 50, 75, 100 })
        {
            var combined = GammaMath.BuildRamp(brightness, 50, 0, true);
            var software = GammaMath.BuildRamp(brightness, 50, 0, false);
            Assert(GammaMath.IsGdiSafe(combined), "combined ramp GDI safe at " + brightness);
            Assert(GammaMath.IsGdiSafe(software), "software ramp GDI safe at " + brightness);
            Assert(GammaMath.IsGdiSafe(GammaMath.BuildRamp(brightness, 80, -60, false)), "warm high-contrast ramp GDI safe at " + brightness);
            Assert(GammaMath.IsGdiSafe(GammaMath.BuildRamp(brightness, 20, 70, false)), "cool low-contrast ramp GDI safe at " + brightness);
        }
    }

    private static void TestContrast()
    {
        var low = GammaMath.BuildRamp(100, 0, 0, false);
        var neutral = GammaMath.BuildRamp(100, 50, 0, false);
        var high = GammaMath.BuildRamp(100, 100, 0, false);
        Assert(low[128] < neutral[128], "lower contrast should darken midpoint");
        Assert(high[128] > neutral[128], "higher contrast should lift midpoint");
        Assert(GammaMath.RampEquals(high, low) == false, "contrast extremes differ");
        for (int i = 1; i < 256; i++)
        {
            Assert(low[i] >= low[i - 1], "low contrast ramp must be monotonic");
            Assert(high[i] >= high[i - 1], "high contrast ramp must be monotonic");
        }
    }

    private static void TestTemperatureChannels()
    {
        var warm = TemperatureMath.ChannelMultipliers(-100);
        Assert(warm.R > warm.B, "warm should keep more red than blue");
        Assert(warm.B < 0.75, "warm should reduce blue noticeably");
        var cool = TemperatureMath.ChannelMultipliers(100);
        Assert(cool.B > cool.R, "cool should keep more blue than red");
        var neutral = TemperatureMath.ChannelMultipliers(0);
        Assert(neutral.R == 1 && neutral.G == 1 && neutral.B == 1, "neutral multipliers must be 1");
        var rampWarm = GammaMath.BuildRamp(100, 50, -100, false);
        var rampCool = GammaMath.BuildRamp(100, 50, 100, false);
        Assert(rampWarm[2 * 256 + 255] < rampWarm[255], "warm ramp blue max lower than red max");
        Assert(rampCool[255] < rampCool[2 * 256 + 255], "cool ramp red max lower than blue max");
    }

    private static void TestTemperatureConversions()
    {
        Equal(6500, TemperatureMath.NativeToKelvin(0), "neutral kelvin");
        Equal(2500, TemperatureMath.NativeToKelvin(-100), "warmest kelvin");
        Equal(8300, TemperatureMath.NativeToKelvin(100), "coolest kelvin");
        Equal(-100, TemperatureMath.KelvinToNative(2500), "warmest native");
        Equal(0, TemperatureMath.KelvinToNative(6500), "neutral native");
        Equal(100, TemperatureMath.KelvinToNative(8300), "coolest native");
        Equal(-50, TemperatureMath.KelvinToNative(4500), "4500K native");
        Equal(4500, TemperatureMath.NativeToKelvin(TemperatureMath.KelvinToNative(4500)), "4500 round trip");
        Equal(-100, TemperatureMath.ClampNative(-500), "clamp warm");
        Equal(100, TemperatureMath.ClampNative(500), "clamp cool");
    }

    private static void TestTemperatureLabels()
    {
        Equal("Neutral · 6,500 K", TemperatureMath.Label(0), "neutral label");
        Equal("Warm · 2,500 K", TemperatureMath.Label(-100), "warm label");
        Equal("Cool · 8,300 K", TemperatureMath.Label(100), "cool label");
    }

    private static void TestSettingsRoundTrip()
    {
        string dir = Path.Combine(Path.GetTempPath(), "MyDimmerTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(dir);
            var settings = store.Load();
            Equal(2, settings.Hotkeys.Count, "default hotkeys");
            Equal(HotkeyAction.BrightnessUp, settings.Hotkeys[0].Action, "first default action");
            Equal(HotkeyAction.BrightnessDown, settings.Hotkeys[1].Action, "second default action");
            settings.Displays.Add(new DisplaySetting { Id = "dd_test", Label = "Test", Brightness = 250, Contrast = -5, Temperature = 999 });
            settings.Presets.Add(new Preset { Id = "ps_1", Name = "Evening" });
            settings.General.HudSeconds = 100;
            SettingsStore.Normalize(settings);
            Equal(100, settings.Displays[0].Brightness, "brightness clamp");
            Equal(0, settings.Displays[0].Contrast, "contrast clamp");
            Equal(100, settings.Displays[0].Temperature, "temperature clamp");
            Equal(15, settings.General.HudSeconds, "hud clamp");
            store.Save(settings);
            Assert(File.Exists(store.FilePath), "settings file exists");
            var loaded = store.Load();
            Equal("Evening", loaded.Presets.First(p => p.Id == "ps_1").Name, "preset round trip");
            Equal(1, loaded.Displays.Count, "display round trip");
            loaded.Hotkeys.Clear();
            loaded.DefaultsInitialized = true;
            store.Save(loaded);
            Equal(0, store.Load().Hotkeys.Count, "removed hotkeys stay removed");
            var clone = SettingsStore.Clone(settings);
            clone.Presets.First(p => p.Id == "ps_1").Name = "Changed";
            Equal("Evening", settings.Presets.First(p => p.Id == "ps_1").Name, "clone is independent");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static void TestScheduleWindows()
    {
        var day = new Schedule { StartMinute = 8 * 60, EndMinute = 18 * 60 };
        Assert(!RuleEngine.IsScheduleActive(day, 7 * 60 + 59), "07:59 inactive");
        Assert(RuleEngine.IsScheduleActive(day, 8 * 60), "08:00 inclusive");
        Assert(RuleEngine.IsScheduleActive(day, 17 * 60 + 59), "17:59 active");
        Assert(!RuleEngine.IsScheduleActive(day, 18 * 60), "18:00 exclusive");
        var night = new Schedule { StartMinute = 22 * 60, EndMinute = 6 * 60 };
        Assert(RuleEngine.IsScheduleActive(night, 22 * 60), "22:00 active");
        Assert(RuleEngine.IsScheduleActive(night, 23 * 60 + 59), "23:59 active");
        Assert(RuleEngine.IsScheduleActive(night, 0), "00:00 active");
        Assert(RuleEngine.IsScheduleActive(night, 5 * 60 + 59), "05:59 active");
        Assert(!RuleEngine.IsScheduleActive(night, 6 * 60), "06:00 inactive");
        Assert(!RuleEngine.IsScheduleActive(night, 12 * 60), "12:00 inactive");
        var equal = new Schedule { StartMinute = 600, EndMinute = 600 };
        Assert(!RuleEngine.IsScheduleActive(equal, 600), "equal start/end inactive");
    }

    private static void TestSchedulePrecedence()
    {
        var settings = new AppSettings();
        settings.LinkedGroups.Add(new LinkedGroup { Id = "grp_a", Name = "Desk", DisplayIds = new() { "dd_1", "dd_2" } });
        settings.Schedules.Add(new Schedule { Id = "all", TargetId = Scopes.All, StartMinute = 0, EndMinute = 1439, Levels = new LevelsData { Brightness = 70 } });
        settings.Schedules.Add(new Schedule { Id = "group", TargetId = "grp_a", StartMinute = 0, EndMinute = 1439, Levels = new LevelsData { Brightness = 55 } });
        settings.Schedules.Add(new Schedule { Id = "display1", TargetId = "dd_1", StartMinute = 0, EndMinute = 1439, Levels = new LevelsData { Brightness = 40 } });
        var noon = new DateTime(2026, 1, 1, 12, 0, 0);
        Equal("display1", RuleEngine.FindActiveSchedule(settings, "dd_1", noon)?.Id, "display schedule beats group and all");
        Equal("group", RuleEngine.FindActiveSchedule(settings, "dd_2", noon)?.Id, "group beats all");
        Equal("all", RuleEngine.FindActiveSchedule(settings, "dd_3", noon)?.Id, "all applies outside group");
        settings.Schedules[0].StartMinute = 0;
        settings.Schedules[0].EndMinute = 0;
        Equal("group", RuleEngine.FindActiveSchedule(settings, "dd_2", noon)?.Id, "invalid schedule skipped");
        settings.Schedules.Insert(0, new Schedule { Id = "all_first", TargetId = Scopes.All, StartMinute = 0, EndMinute = 1439, Levels = new LevelsData { Brightness = 90 } });
        Equal("all_first", RuleEngine.FindActiveSchedule(settings, "dd_3", noon)?.Id, "first matching schedule within same scope wins");
        settings.Schedules.Insert(0, new Schedule { Id = "display1_second", TargetId = "dd_1", StartMinute = 0, EndMinute = 1439, Levels = new LevelsData { Brightness = 20 } });
        Equal("display1_second", RuleEngine.FindActiveSchedule(settings, "dd_1", noon)?.Id, "most specific scope still beats order");
        settings.General.EnableSchedules = false;
        Assert(RuleEngine.FindActiveSchedule(settings, "dd_1", noon) == null, "disabled schedules return none");
    }

    private static void TestLevelsResolution()
    {
        var settings = new AppSettings();
        settings.Presets.Add(new Preset
        {
            Id = "ps_1",
            Name = "Evening",
            Displays =
            {
                new PresetDisplay { DisplayId = "dd_1", Included = true, IncludeBrightness = true, Brightness = 30, IncludeContrast = false, Contrast = 90, IncludeTemperature = true, Temperature = -40 },
                new PresetDisplay { DisplayId = "dd_2", Included = false, IncludeBrightness = true, Brightness = 10 }
            }
        });
        var custom = RuleEngine.ResolveLevels(settings, new LevelsData { IncludeBrightness = true, Brightness = 75, IncludeContrast = false, IncludeTemperature = false }, "dd_1");
        Equal(75, custom.Brightness, "custom brightness");
        Assert(custom.Contrast == null && custom.Temperature == null, "unchecked controls omitted");
        var fromPreset = RuleEngine.ResolveLevels(settings, new LevelsData { UsePreset = true, PresetId = "ps_1" }, "dd_1");
        Equal(30, fromPreset.Brightness, "preset brightness");
        Assert(fromPreset.Contrast == null, "preset unchecked contrast omitted");
        Equal(-40, fromPreset.Temperature, "preset temperature");
        var excluded = RuleEngine.ResolveLevels(settings, new LevelsData { UsePreset = true, PresetId = "ps_1" }, "dd_2");
        Assert(!excluded.Any, "excluded display yields nothing");
        var missingDisplay = RuleEngine.ResolveLevels(settings, new LevelsData { UsePreset = true, PresetId = "ps_1" }, "dd_3");
        Assert(!missingDisplay.Any, "missing display in preset yields nothing");
        var missingPreset = RuleEngine.ResolveLevels(settings, new LevelsData { UsePreset = true, PresetId = "nope" }, "dd_1");
        Assert(!missingPreset.Any, "missing preset yields nothing");
    }

    private static void TestPathMatching()
    {
        Assert(RuleEngine.PathsMatch(@"C:\Program Files\App\app.exe", @"c:\program files\app\APP.EXE"), "case-insensitive full path");
        Assert(RuleEngine.PathsMatch("chrome.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe"), "bare filename matches full path");
        Assert(!RuleEngine.PathsMatch(@"C:\Other\app.exe", @"C:\Program Files\App\app.exe"), "different full path does not match");
        Assert(!RuleEngine.PathsMatch("", @"C:\App\app.exe"), "empty rule does not match");
    }

    private static SystemSnapshot Snapshot(string? foreground = null, bool fullscreen = false, string? host = null) => new()
    {
        Now = new DateTime(2026, 1, 1, 12, 0, 0),
        ForegroundExecutable = foreground,
        ForegroundIsFullscreen = fullscreen,
        FullscreenHostDisplayId = host,
        ForegroundIsShell = false,
        ProcessRunningProbe = _ => false
    };

    private static AppSettings RuleSettings()
    {
        var settings = new AppSettings();
        settings.LinkedGroups.Add(new LinkedGroup { Id = "grp_a", Name = "Desk", DisplayIds = new() { "dd_1", "dd_2" } });
        settings.AppRules.Add(new AppRule { Id = "all_chrome", TargetId = Scopes.All, ExecutablePath = @"C:\Apps\chrome.exe", Levels = new LevelsData { IncludeBrightness = true, Brightness = 70 } });
        settings.AppRules.Add(new AppRule { Id = "d1_chrome", TargetId = "dd_1", ExecutablePath = @"C:\Apps\chrome.exe", Levels = new LevelsData { IncludeBrightness = true, Brightness = 40 } });
        settings.AppRules.Add(new AppRule { Id = "grp_chrome", TargetId = "grp_a", ExecutablePath = "chrome.exe", Levels = new LevelsData { IncludeBrightness = true, Brightness = 55 } });
        return settings;
    }

    private static void TestAppRulePrecedence()
    {
        var settings = RuleSettings();
        var snap = Snapshot(@"C:\Apps\chrome.exe");
        Equal("d1_chrome", RuleEngine.FindWinningAppRule(settings, "dd_1", snap)?.Rule.Id, "display rule beats group and all");
        Equal("grp_chrome", RuleEngine.FindWinningAppRule(settings, "dd_2", snap)?.Rule.Id, "group rule beats all");
        Equal("all_chrome", RuleEngine.FindWinningAppRule(settings, "dd_3", snap)?.Rule.Id, "all rule applies to other display");
        Equal(AppRuleTier.Foreground, RuleEngine.FindWinningAppRule(settings, "dd_1", snap)?.Tier, "foreground tier");
        settings.AppRules.Insert(0, new AppRule { Id = "d1_chrome_first", TargetId = "dd_1", ExecutablePath = @"C:\Apps\chrome.exe", Levels = new LevelsData { IncludeBrightness = true, Brightness = 25 } });
        Equal("d1_chrome_first", RuleEngine.FindWinningAppRule(settings, "dd_1", snap)?.Rule.Id, "first rule wins within same scope");
        settings.General.EnableAppRules = false;
        Assert(RuleEngine.FindWinningAppRule(settings, "dd_1", snap) == null, "disabled app rules");
    }

    private static void TestFullscreenRules()
    {
        var settings = RuleSettings();
        settings.AppRules.Add(new AppRule { Id = "fs_any", TargetId = Scopes.All, FullscreenOnly = true, HostOnly = true, Levels = new LevelsData { IncludeBrightness = true, Brightness = 30 } });
        settings.AppRules.Add(new AppRule { Id = "fs_game", TargetId = Scopes.All, FullscreenOnly = true, HostOnly = false, ExecutablePath = @"C:\Games\game.exe", Levels = new LevelsData { IncludeBrightness = true, Brightness = 35 } });

        var chromeFullscreen = Snapshot(@"C:\Apps\chrome.exe", fullscreen: true, host: "dd_1");
        Equal("d1_chrome", RuleEngine.FindWinningAppRule(settings, "dd_1", chromeFullscreen)?.Rule.Id, "foreground rule beats fullscreen rule for chrome");
        Equal(AppRuleTier.Foreground, RuleEngine.FindWinningAppRule(settings, "dd_1", chromeFullscreen)?.Tier, "foreground tier beats fullscreen tier");

        var gameFullscreen = Snapshot(@"C:\Games\game.exe", fullscreen: true, host: "dd_1");
        var d1 = RuleEngine.FindWinningAppRule(settings, "dd_1", gameFullscreen);
        Equal("fs_any", d1?.Rule.Id, "host-only fullscreen rule first in order wins on host display");
        Equal(AppRuleTier.Fullscreen, d1?.Tier, "fullscreen tier");
        var d2 = RuleEngine.FindWinningAppRule(settings, "dd_2", gameFullscreen);
        Equal("fs_game", d2?.Rule.Id, "host-only fullscreen rule skipped on non-host display");

        settings.AppRules.RemoveAll(r => r.Id == "fs_any");
        var nonHost = RuleEngine.FindWinningAppRule(settings, "dd_2", gameFullscreen);
        Equal("fs_game", nonHost?.Rule.Id, "non-host fullscreen rule applies to all scope displays");

        var notFullscreen = Snapshot(@"C:\Games\game.exe", fullscreen: false, host: null);
        Assert(RuleEngine.FindWinningAppRule(settings, "dd_1", notFullscreen) == null, "fullscreen rule does not match non-fullscreen");

        var otherFullscreen = Snapshot(@"C:\Other\video.exe", fullscreen: true, host: "dd_1");
        Assert(RuleEngine.FindWinningAppRule(settings, "dd_1", otherFullscreen) == null, "specific fullscreen rule does not match another app");

        settings.AppRules.Add(new AppRule { Id = "fs_blank", TargetId = Scopes.All, FullscreenOnly = true, HostOnly = false, Levels = new LevelsData { IncludeBrightness = true, Brightness = 45 } });
        Equal("fs_blank", RuleEngine.FindWinningAppRule(settings, "dd_1", otherFullscreen)?.Rule.Id, "blank fullscreen rule matches any fullscreen app");
    }

    private static void TestRunningTier()
    {
        var settings = RuleSettings();
        settings.AppRules.Add(new AppRule { Id = "fs_any", TargetId = Scopes.All, FullscreenOnly = true, Levels = new LevelsData { IncludeBrightness = true, Brightness = 30 } });
        var snap = Snapshot(@"C:\Windows\explorer.exe");
        snap.ProcessRunningProbe = path => RuleEngine.PathsMatch(path, @"C:\Apps\chrome.exe");
        Equal("grp_chrome", RuleEngine.FindWinningAppRule(settings, "dd_2", snap)?.Rule.Id, "running app rule applies");
        Equal(AppRuleTier.Running, RuleEngine.FindWinningAppRule(settings, "dd_2", snap)?.Tier, "running tier");
        settings.General.EnableAppRules = false;
        Assert(RuleEngine.FindWinningAppRule(settings, "dd_2", snap) == null, "disabled app rules");
    }

    private static void TestTriggerConditions()
    {
        var config = new TriggerRuleConfig { Enabled = true, DelaySeconds = 300, ThresholdPercent = 20 };
        var snap = new SystemSnapshot { IdleSeconds = 299 };
        Assert(!RuleEngine.IsTriggerConditionActive(TriggerCondition.Idle, config, snap), "idle below delay");
        snap.IdleSeconds = 300;
        Assert(RuleEngine.IsTriggerConditionActive(TriggerCondition.Idle, config, snap), "idle at delay");
        snap = new SystemSnapshot { HasBattery = true, OnBattery = false, BatteryPercent = 20 };
        Assert(RuleEngine.IsTriggerConditionActive(TriggerCondition.LowBattery, config, snap), "low battery at threshold while charging");
        snap.BatteryPercent = 21;
        Assert(!RuleEngine.IsTriggerConditionActive(TriggerCondition.LowBattery, config, snap), "low battery above threshold");
        snap = new SystemSnapshot { HasBattery = false, BatteryPercent = 5 };
        Assert(!RuleEngine.IsTriggerConditionActive(TriggerCondition.LowBattery, config, snap), "low battery ignored without battery");
        Assert(!RuleEngine.IsTriggerConditionActive(TriggerCondition.Battery, config, snap), "battery ignored without battery");
        snap = new SystemSnapshot { HasBattery = true, OnBattery = true, BatteryPercent = 80 };
        Assert(RuleEngine.IsTriggerConditionActive(TriggerCondition.Battery, config, snap), "battery power active");
        snap = new SystemSnapshot { IsLocked = true };
        Assert(RuleEngine.IsTriggerConditionActive(TriggerCondition.Lock, config, snap), "lock active");
        snap.IsLocked = false;
        Assert(!RuleEngine.IsTriggerConditionActive(TriggerCondition.Lock, config, snap), "unlocked inactive");
    }

    private static AppSettings TriggerSettings()
    {
        var settings = new AppSettings();
        settings.LinkedGroups.Add(new LinkedGroup { Id = "grp_a", Name = "Desk", DisplayIds = new() { "dd_1", "dd_2" } });
        var all = settings.Triggers.AllScope;
        all.Lock.Enabled = true;
        all.Lock.Brightness = 20;
        all.Idle.Enabled = true;
        all.Idle.DelaySeconds = 300;
        all.Idle.Brightness = 15;
        all.Battery.Enabled = true;
        all.Battery.Brightness = 25;
        return settings;
    }

    private static void TestTriggerPriorityAndScope()
    {
        var settings = TriggerSettings();
        var snap = new SystemSnapshot { IsLocked = true, IdleSeconds = 500, HasBattery = true, OnBattery = true, BatteryPercent = 10 };
        var match = RuleEngine.FindActiveTrigger(settings, "dd_1", snap);
        Equal(TriggerCondition.Lock, match?.Condition, "lock has highest default priority");
        var order = settings.Triggers.PriorityOrder;
        order.Remove(TriggerCondition.Idle);
        order.Insert(0, TriggerCondition.Idle);
        Equal(TriggerCondition.Idle, RuleEngine.FindActiveTrigger(settings, "dd_1", snap)?.Condition, "reordered idle wins");
        settings.Triggers.AllScope.Idle.Enabled = false;
        Equal(TriggerCondition.Lock, RuleEngine.FindActiveTrigger(settings, "dd_1", snap)?.Condition, "disabled first condition skipped");
        settings.Triggers.AllScope.Lock.Enabled = false;
        Equal(TriggerCondition.Battery, RuleEngine.FindActiveTrigger(settings, "dd_1", snap)?.Condition, "battery power reached");
        settings.General.EnableTriggers = false;
        Assert(RuleEngine.FindActiveTrigger(settings, "dd_1", snap) == null, "disabled triggers");

        settings = TriggerSettings();
        var custom = settings.Triggers.AllScope.Clone();
        custom.TargetId = "dd_1";
        custom.Lock.Enabled = true;
        custom.Lock.Brightness = 5;
        custom.Idle.Enabled = false;
        settings.Triggers.Scopes.Add(custom);
        snap = new SystemSnapshot { IsLocked = true, IdleSeconds = 900 };
        var d1 = RuleEngine.FindActiveTrigger(settings, "dd_1", snap);
        Equal(5, d1?.Config.Brightness, "custom display scope overrides all");
        var d2 = RuleEngine.FindActiveTrigger(settings, "dd_2", snap);
        Equal(20, d2?.Config.Brightness, "other display uses all scope");

        var groupScope = settings.Triggers.AllScope.Clone();
        groupScope.TargetId = "grp_a";
        groupScope.Lock.Brightness = 12;
        settings.Triggers.Scopes.Insert(1, groupScope);
        Equal(5, RuleEngine.FindActiveTrigger(settings, "dd_1", snap)?.Config.Brightness, "display scope beats group scope");
        Equal(12, RuleEngine.FindActiveTrigger(settings, "dd_2", snap)?.Config.Brightness, "group scope beats all scope");
    }

    private static void TestEvaluateComposition()
    {
        var settings = new AppSettings();
        settings.Displays.Add(new DisplaySetting { Id = "dd_1", Brightness = 80, Contrast = 55, Temperature = 10 });
        settings.Schedules.Add(new Schedule
        {
            Id = "sched",
            TargetId = Scopes.All,
            StartMinute = 0,
            EndMinute = 1439,
            Levels = new LevelsData { IncludeBrightness = true, Brightness = 60, IncludeContrast = false }
        });
        settings.AppRules.Add(new AppRule
        {
            Id = "rule",
            TargetId = Scopes.All,
            ExecutablePath = @"C:\Apps\chrome.exe",
            Levels = new LevelsData { IncludeBrightness = true, Brightness = 40, IncludeContrast = true, Contrast = 70 }
        });
        var all = settings.Triggers.AllScope;
        all.Battery.Enabled = true;
        all.Battery.Brightness = 20;
        all.Battery.ContrastEnabled = true;
        all.Battery.Contrast = 45;
        all.Battery.TemperatureEnabled = true;
        all.Battery.Temperature = -50;
        settings.Triggers.PriorityOrder = new List<TriggerCondition> { TriggerCondition.Battery };

        var snap = new SystemSnapshot
        {
            Now = new DateTime(2026, 1, 1, 12, 0, 0),
            ForegroundExecutable = @"C:\Apps\chrome.exe",
            HasBattery = true,
            OnBattery = true,
            BatteryPercent = 70
        };
        var baseline = settings.Displays[0];
        var result = RuleEngine.EvaluateDisplay(settings, baseline, "dd_1", snap, new PauseFlags());
        Equal(20, result.Brightness, "trigger caps app rule brightness");
        Equal(45, result.Contrast, "trigger contrast overrides app rule contrast");
        Equal(-50, result.Temperature, "trigger temperature applies");
        Equal(3, result.Sources.Count, "schedule, app rule, and trigger sources");
        Equal("rule", result.AppRule?.Rule.Id, "app rule recorded");

        all.Battery.Brightness = 70;
        result = RuleEngine.EvaluateDisplay(settings, baseline, "dd_1", snap, new PauseFlags());
        Equal(40, result.Brightness, "cap above current brightness leaves app rule value");

        all.Battery.Brightness = 10;
        all.Battery.ContrastEnabled = false;
        all.Battery.TemperatureEnabled = false;
        var pauseBrightness = new PauseFlags { Brightness = true };
        result = RuleEngine.EvaluateDisplay(settings, baseline, "dd_1", snap, pauseBrightness);
        Equal(80, result.Brightness, "paused brightness uses baseline");
        Equal(70, result.Contrast, "contrast still follows app rule when only brightness paused");
        Equal(10, result.Temperature, "temperature falls back to baseline when trigger omits it");
        Assert(!result.UseHardwareForBrightness, "paused brightness disables trigger hardware override");

        all.Battery.UseHardwareBrightness = true;
        result = RuleEngine.EvaluateDisplay(settings, baseline, "dd_1", snap, new PauseFlags());
        Assert(result.UseHardwareForBrightness, "active trigger requests hardware brightness when configured");

        var pauseContrast = new PauseFlags { Contrast = true };
        result = RuleEngine.EvaluateDisplay(settings, baseline, "dd_1", snap, pauseContrast);
        Equal(55, result.Contrast, "paused contrast uses baseline");
        Equal(10, result.Brightness, "brightness still capped by trigger");

        all.Battery.Enabled = false;
        snap.ForegroundExecutable = @"C:\Apps\other.exe";
        result = RuleEngine.EvaluateDisplay(settings, baseline, "dd_1", snap, new PauseFlags());
        Equal(60, result.Brightness, "schedule brightness applies when app rule no longer matches");
        Equal(10, result.Temperature, "baseline temperature when nothing controls it");
    }

    private static void TestGlobalsDisableAutomation()
    {
        var settings = new AppSettings();
        settings.Displays.Add(new DisplaySetting { Id = "dd_1", Brightness = 90, Contrast = 50, Temperature = 0 });
        settings.Schedules.Add(new Schedule { Id = "s", TargetId = Scopes.All, StartMinute = 0, EndMinute = 1439, Levels = new LevelsData { IncludeBrightness = true, Brightness = 30 } });
        settings.AppRules.Add(new AppRule { Id = "r", TargetId = Scopes.All, ExecutablePath = "chrome.exe", Levels = new LevelsData { IncludeBrightness = true, Brightness = 40 } });
        settings.Triggers.AllScope.Lock.Enabled = true;
        settings.Triggers.AllScope.Lock.Brightness = 10;
        settings.General.EnableSchedules = false;
        settings.General.EnableAppRules = false;
        settings.General.EnableTriggers = false;
        var snap = new SystemSnapshot { Now = new DateTime(2026, 1, 1, 12, 0, 0), ForegroundExecutable = @"C:\Apps\chrome.exe", IsLocked = true };
        var result = RuleEngine.EvaluateDisplay(settings, settings.Displays[0], "dd_1", snap, new PauseFlags());
        Equal(90, result.Brightness, "all automation disabled leaves baseline");
        Equal(0, result.Sources.Count, "no sources when all disabled");
    }

    private static void TestHotkeys()
    {
        Equal("Ctrl + Alt + Page Up", HotkeyManager.FormatGesture(HotkeyManager.ModControl | HotkeyManager.ModAlt, 0x21), "gesture formatting");
        Equal("Page Down", HotkeyManager.KeyName(0x22), "page down name");
        var settings = SettingsStore.CreateDefault();
        var binding = settings.Hotkeys[0];
        Assert(HotkeyManager.Validate(binding, settings).IsValid, "default hotkey valid");
        var noMods = new HotkeyBinding { Id = "x", Enabled = true, Modifiers = 0, Key = 0x41, Action = HotkeyAction.BrightnessUp, Value = 10 };
        Assert(!HotkeyManager.Validate(noMods, settings).IsValid, "no modifier rejected");
        var modifierOnly = new HotkeyBinding { Id = "x", Enabled = true, Modifiers = HotkeyManager.ModControl, Key = 0x11, Action = HotkeyAction.BrightnessUp, Value = 10 };
        Assert(!HotkeyManager.Validate(modifierOnly, settings).IsValid, "modifier-only rejected");
        var enter = new HotkeyBinding { Id = "x", Enabled = true, Modifiers = HotkeyManager.ModAlt, Key = 0x0D, Action = HotkeyAction.BrightnessUp, Value = 10 };
        Assert(!HotkeyManager.Validate(enter, settings).IsValid, "Enter rejected");
        var copy = new HotkeyBinding { Id = "x", Enabled = true, Modifiers = HotkeyManager.ModControl, Key = 0x43, Action = HotkeyAction.BrightnessUp, Value = 10 };
        Assert(!HotkeyManager.Validate(copy, settings).IsValid, "Ctrl+C rejected");
        var step = new HotkeyBinding { Id = "x", Enabled = true, Modifiers = HotkeyManager.ModAlt | HotkeyManager.ModShift, Key = 0x41, Action = HotkeyAction.BrightnessUp, Value = 0 };
        Assert(!HotkeyManager.Validate(step, settings).IsValid, "zero step rejected");
        step.Value = 10;
        Assert(HotkeyManager.Validate(step, settings).IsValid, "valid custom hotkey");
        var duplicate = new HotkeyBinding { Id = "x", Enabled = true, Modifiers = binding.Modifiers, Key = binding.Key, Action = HotkeyAction.BrightnessDown, Value = 10 };
        Assert(!HotkeyManager.Validate(duplicate, settings).IsValid, "duplicate enabled hotkey rejected");
        duplicate.Enabled = false;
        Assert(HotkeyManager.Validate(duplicate, settings).IsValid, "disabled duplicate allowed");
        var presetHotkey = new HotkeyBinding { Id = "x", Enabled = true, Modifiers = HotkeyManager.ModAlt | HotkeyManager.ModShift, Key = 0x42, Action = HotkeyAction.ApplyPreset };
        Assert(!HotkeyManager.Validate(presetHotkey, settings).IsValid, "preset hotkey requires preset");
        settings.Presets.Add(new Preset { Id = "ps_1", Name = "Evening" });
        presetHotkey.PresetId = "ps_1";
        Assert(HotkeyManager.Validate(presetHotkey, settings).IsValid, "preset hotkey valid with preset");
        var summary = HotkeyManager.DescribeBinding(settings.Hotkeys[0], settings);
        Assert(summary.Contains("Ctrl + Alt + Page Up") && summary.Contains("Brightness up") && summary.Contains("All displays"), "binding summary: " + summary);
    }

    private static void TestEnhancedSoftwareDimming()
    {
        Assert(Math.Abs(GammaMath.SoftwareFloor(false) - 0.20) < 1e-9, "normal floor");
        Assert(Math.Abs(GammaMath.SoftwareFloor(true) - 0.08) < 1e-9, "enhanced floor");
        Assert(Math.Abs(GammaMath.SoftwareScaleForBrightness(0, false, true) - 0.08) < 1e-9, "enhanced software 0%");
        Assert(Math.Abs(GammaMath.SoftwareScaleForBrightness(50, false, true) - 0.54) < 1e-9, "enhanced software 50%");
        Assert(Math.Abs(GammaMath.SoftwareScaleForBrightness(0, true, true) - 0.08) < 1e-9, "enhanced combined 0%");
        Assert(Math.Abs(GammaMath.SoftwareScaleForBrightness(15, true, true) - (0.08 + 0.5 * 0.92)) < 1e-9, "enhanced combined 15%");
        Assert(Math.Abs(GammaMath.SoftwareScaleForBrightness(30, true, true) - 1.0) < 1e-9, "enhanced combined crossover unchanged");
        var normal = GammaMath.BuildRamp(0, 50, 0, false, enhanced: false);
        var enhanced = GammaMath.BuildRamp(0, 50, 0, false, enhanced: true);
        Assert(enhanced[128] < normal[128], "enhanced 0% midtone is darker than normal floor");
        Assert(enhanced[128] > 0, "enhanced floor is still not black");
        Assert(GammaMath.IsGdiSafe(enhanced) && GammaMath.IsGdiSafe(normal), "enhanced and normal ramps are GDI safe");
        Equal(normal[255], enhanced[255], "both floors share the Windows top-end clamp at 0%");
        Assert(GammaMath.RampEquals(GammaMath.BuildRamp(100, 50, 0, false, enhanced: true), GammaMath.IdentityRamp()), "enhanced at 100% remains identity");
    }

    private static void TestNightLightCompose()
    {
        var warmBase = GammaMath.CreateRamp(1.0, 1.0, 1.0, 0.85, 0.65);
        var dim = GammaMath.CreateRamp(0.5, 1.0, 1.0, 1.0, 1.0);
        var composed = GammaMath.ComposeOnBase(warmBase, dim);
        Assert(GammaMath.IsGdiSafe(composed), "composed ramp is GDI safe");
        Assert(composed[255] < warmBase[255], "composed red top is dimmer than Night Light base");
        Assert(composed[2 * 256 + 128] < composed[128], "composed keeps warm blue reduction in midtones");
        Assert(composed[255] > 0, "composed red is not black");
        double expectedBlueMid = warmBase[2 * 256 + 128] * (dim[2 * 256 + 128] / (128 * 257.0));
        Assert(Math.Abs(composed[2 * 256 + 128] - expectedBlueMid) <= 2, "composed blue midtone scales by adjustment");
        Assert(composed[128] < warmBase[128], "composed midtone darkened");
        Equal((ushort)32768, composed[255], "composed top is clamped to the Windows GDI floor");
        var viaBuild = GammaMath.BuildRamp(50, 50, 0, false, enhanced: false, nightLightBase: warmBase);
        var adjustment = GammaMath.BuildRamp(50, 50, 0, false);
        Assert(GammaMath.RampEquals(viaBuild, GammaMath.ComposeOnBase(warmBase, adjustment)), "BuildRamp with nightLightBase matches ComposeOnBase");
    }

    private static void TestNightLightDecode()
    {
        var on = new byte[43];
        on[18] = 0x15;
        Equal<bool?>(true, NightLightDetector.Decode(on), "0x15 length 43 is on");
        var off = new byte[41];
        off[18] = 0x13;
        Equal<bool?>(false, NightLightDetector.Decode(off), "0x13 length 41 is off");
        var legacyOn = new byte[40];
        legacyOn[18] = 0x12;
        Equal<bool?>(true, NightLightDetector.Decode(legacyOn), "0x12 legacy state is on");
        var unknown = new byte[41];
        unknown[18] = 0x10;
        Equal<bool?>(null, NightLightDetector.Decode(unknown), "unknown marker is null");
        Equal<bool?>(null, NightLightDetector.Decode(new byte[10]), "short data is null");
        Equal<bool?>(null, NightLightDetector.Decode(null), "missing data is null");
        Equal("On", NightLightDetector.Describe(true), "describe on");
        Equal("Unknown", NightLightDetector.Describe(null), "describe unknown");
    }

    private static void TestVcpCatalog()
    {
        Equal((byte)0x60, VcpCatalog.Resolve("input-source")?.Code, "input-source code");
        Equal((byte)0x60, VcpCatalog.Resolve("input")?.Code, "input alias");
        Equal((byte)0x12, VcpCatalog.Resolve("hardware-contrast")?.Code, "hardware-contrast alias");
        Equal((byte)0x14, VcpCatalog.Resolve("preset")?.Code, "preset alias");
        Equal((byte)0x14, VcpCatalog.Resolve("color")?.Code, "color alias");
        Equal((byte)0x62, VcpCatalog.Resolve("audio-volume")?.Code, "audio-volume alias");
        Equal((byte)0x8D, VcpCatalog.Resolve("audio-mute")?.Code, "audio-mute alias");
        Equal((byte)0xD6, VcpCatalog.Resolve("power")?.Code, "power alias");
        Equal((byte)0xDF, VcpCatalog.Resolve("vcp-version")?.Code, "vcp-version alias");
        Equal((byte)0x10, VcpCatalog.Resolve("0x10")?.Code, "raw 0x10");
        Equal((byte)0xC0, VcpCatalog.Resolve("0xC0")?.Code, "raw 0xC0");
        Assert(VcpCatalog.Resolve("0x99") == null, "unknown numeric code rejected");
        Assert(VcpCatalog.Resolve("factory-reset") == null, "unknown name rejected");
        Assert(VcpCatalog.ListedFeatures.All(f => f.Code != 0x10), "raw 0x10 not listed in catalog");
        Assert(VcpCatalog.ListedFeatures.Any(f => f.Code == 0x60), "input-source listed");
        Equal(11, VcpCatalog.ListedFeatures.Count(), "listed feature count");

        var input = VcpCatalog.Resolve("input-source")!;
        Assert(input.HighImpact && !input.MultiTargetAllowed && input.VerifySkippedAfterWrite, "input-source safety flags");
        Assert(VcpCatalog.TryParseValue(input, "hdmi1", out int hdmi1, out _) && hdmi1 == 0x11, "hdmi1 named value");
        Assert(VcpCatalog.TryParseValue(input, "DP2", out int dp2, out _) && dp2 == 0x10, "dp2 case-insensitive");
        Assert(VcpCatalog.TryParseValue(input, "0x0F", out int dp, out _) && dp == 0x0F, "hex value");
        Assert(VcpCatalog.TryParseValue(input, "17", out int dec, out _) && dec == 17, "decimal value");
        Assert(!VcpCatalog.TryParseValue(input, "bogus", out _, out string? inputError) && inputError != null && inputError.Contains("hdmi1"), "invalid named value message");
        var volume = VcpCatalog.Resolve("volume")!;
        Assert(!volume.HighImpact && volume.MultiTargetAllowed, "volume low-risk multi-target");
        Assert(VcpCatalog.TryParseValue(volume, "30", out int vol, out _) && vol == 30, "volume value");
        Assert(!VcpCatalog.TryParseValue(volume, "-1", out _, out _), "negative value rejected");
        Assert(!VcpCatalog.Resolve("usage-time")!.Writable, "usage-time read-only");
        Assert(!VcpCatalog.Resolve("mccs-version")!.Writable, "mccs-version read-only");
        Equal("0xA", VcpCatalog.Hex(10), "hex format");
        Equal("0x60", VcpCatalog.Hex(0x60), "hex format two digits");

        var nestedCaps = VcpCapabilities.Parse("(prot(monitor)type(lcd)model(LEMON25)cmds(01 02 03 07 0C E3 F3)vcp(02 04 05 08 10 12 14(05 08 0B 0C) 16 18 1A 52 60(11 0F ) 62 87 8D CC mswhql(1)mccs_ver(2.0)as");
        Assert(nestedCaps != null && nestedCaps.Contains(0x14) && nestedCaps.Contains(0x16) && nestedCaps.Contains(0x60) && nestedCaps.Contains(0x62) && nestedCaps.Contains(0x8D) && nestedCaps.Contains(0xCC), "nested capability block parsed after inner value list");
        Assert(nestedCaps != null && !nestedCaps.Contains(0x11) && !nestedCaps.Contains(0x0F) && !nestedCaps.Contains(0x0B) && !nestedCaps.Contains(0x07), "nested value lists are not treated as VCP codes");

        var caps = VcpCapabilities.Parse("(prot(monitor)type(LCD)vcp(10 12 60 62 0x8D)MCCS_ver(2.2))");
        Assert(caps != null && caps.Contains(0x10) && caps.Contains(0x12) && caps.Contains(0x60) && caps.Contains(0x62), "capabilities parsed");
        Assert(caps != null && !caps.Contains(0x14), "capabilities omits absent feature");
        Assert(VcpCapabilities.Parse("no vcp block here") == null, "missing vcp block yields null");
        Assert(VcpCapabilities.Parse(null) == null, "null capabilities yields null");
    }

    private static void TestDdcHealth()
    {
        var unavailable = new DisplayDdcHealth { HardwareAvailable = false };
        Equal(0, DdcHealthMath.Evaluate(unavailable).Score, "unavailable score");
        Equal("Unavailable", DdcHealthMath.Evaluate(unavailable).Grade, "unavailable grade");

        var wmi = new DisplayDdcHealth { HardwareAvailable = true, HardwareKind = "wmi" };
        Equal("WMI fallback", DdcHealthMath.Evaluate(wmi).Grade, "wmi grade");

        var healthy = new DisplayDdcHealth
        {
            HardwareAvailable = true,
            HardwareKind = "ddc",
            CanReadDdc = true,
            KnownGoodCount = 3,
            ReadSuccessCount = 20,
            ReadFailureCount = 0,
            WriteSuccessCount = 5,
            AverageReadLatencyMs = 35,
            CapabilitiesAvailable = true
        };
        var healthyResult = DdcHealthMath.Evaluate(healthy);
        Equal(100, healthyResult.Score, "healthy score");
        Equal("Excellent", healthyResult.Grade, "healthy grade");

        var poor = new DisplayDdcHealth
        {
            HardwareAvailable = true,
            HardwareKind = "ddc",
            DdcFailed = true,
            ConsecutiveFailures = 4,
            ReadSuccessCount = 2,
            ReadFailureCount = 8,
            WriteSuccessCount = 0,
            WriteFailureCount = 4,
            TimeoutCount = 3,
            AverageReadLatencyMs = 700,
            CapabilitiesAvailable = false
        };
        var poorResult = DdcHealthMath.Evaluate(poor);
        Assert(poorResult.Score < 40, "poor score is low: " + poorResult.Score);
        Equal("Poor", poorResult.Grade, "poor grade");
        Assert(DdcHealthMath.Recommendation(poor).Contains("failing"), "poor recommendation");

        string dir = Path.Combine(Path.GetTempPath(), "MyDimmerHealth_" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new DdcHealthStore(dir);
            var updated = store.Update("dd_1", h =>
            {
                h.HardwareAvailable = true;
                h.HardwareKind = "ddc";
                h.ReadSuccessCount = 5;
                h.CanReadDdc = true;
                h.KnownGoodCount = 1;
                h.LastReadLatencyMs = 42.5;
                h.CapabilitiesAvailable = true;
                h.AdvertisedVcpCount = 12;
            });
            Equal("Excellent", updated.HealthGrade, "store grade computed");
            Assert(File.Exists(store.FilePath), "health file written");
            var reloaded = new DdcHealthStore(dir).Get("dd_1");
            Equal(5, reloaded.ReadSuccessCount, "health counters persisted");
            Equal(12, reloaded.AdvertisedVcpCount, "advertised count persisted");
            reloaded.ReadSuccessCount = 99;
            Equal(5, store.Get("dd_1").ReadSuccessCount, "Get returns independent clone");
            store.ResetStatistics("dd_1");
            var reset = store.Get("dd_1");
            Equal(0, reset.ReadSuccessCount, "reset counters");
            Equal(12, reset.AdvertisedVcpCount, "reset keeps capability metadata");
            Equal("dd_1", reset.DisplayId, "reset keeps display id");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static void TestHandoffBrightness()
    {
        var t0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var state = new ExternalBrightnessState();
        var d = HandoffRules.RecordCooperativeBrightness(state, "sensor", 65, t0, blockedNow: false);
        Equal(ChangeDisposition.Applied, d, "free channel applies");
        Equal(65, state.AppliedBrightness, "applied brightness");
        Assert(state.IsFresh(t0.AddSeconds(4.9)), "fresh within 5 seconds");
        Assert(!state.IsFresh(t0.AddSeconds(5.1)), "stale after 5 seconds");
        HandoffRules.EvaluateBrightness(state, t0.AddSeconds(2), blockedNow: false);
        Equal(65, state.AppliedBrightness, "unblocked evaluation keeps applied");

        var deferred = new ExternalBrightnessState();
        var d2 = HandoffRules.RecordCooperativeBrightness(deferred, "sensor", 70, t0, blockedNow: true);
        Equal(ChangeDisposition.Deferred, d2, "blocked channel defers");
        Assert(deferred.AppliedBrightness == null, "deferred does not apply");
        Assert(deferred.PendingApply && deferred.Blocked, "deferred pending and blocked");
        HandoffRules.EvaluateBrightness(deferred, t0.AddSeconds(1), blockedNow: true);
        Assert(deferred.AppliedBrightness == null && deferred.PendingApply, "still deferred while blocked");
        HandoffRules.EvaluateBrightness(deferred, t0.AddSeconds(4), blockedNow: false);
        Equal(70, deferred.AppliedBrightness, "handoff promotes fresh pending value on release");
        Assert(!deferred.PendingApply && !deferred.Blocked, "promoted clears pending and blocked");

        var expired = new ExternalBrightnessState();
        HandoffRules.RecordCooperativeBrightness(expired, "sensor", 80, t0, blockedNow: true);
        HandoffRules.EvaluateBrightness(expired, t0.AddSeconds(6), blockedNow: false);
        Assert(expired.AppliedBrightness == null, "expired pending intent must not return after release");
        Assert(!expired.PendingApply, "expired pending cleared");

        var sticky = new ExternalBrightnessState();
        HandoffRules.RecordCooperativeBrightness(sticky, "sensor", 55, t0, blockedNow: false);
        HandoffRules.EvaluateBrightness(sticky, t0.AddSeconds(8), blockedNow: false);
        Equal(55, sticky.AppliedBrightness, "already-applied tint remains after intent expiry when unowned");
        Assert(!sticky.IsFresh(t0.AddSeconds(8)), "intent itself is not fresh");
        HandoffRules.EvaluateBrightness(sticky, t0.AddSeconds(9), blockedNow: true);
        Assert(sticky.AppliedBrightness == null, "automation/manual replaces stale applied external value");
        HandoffRules.EvaluateBrightness(sticky, t0.AddSeconds(10), blockedNow: false);
        Assert(sticky.AppliedBrightness == null, "replaced stale external tint does not return");

        var cloned = state.Clone();
        cloned.AppliedBrightness = 1;
        Equal(65, state.AppliedBrightness, "clone is independent");
    }

    private static void TestHandoffBrightnessRefresh()
    {
        var t0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var state = new ExternalBrightnessState();
        HandoffRules.RefreshBrightness(state, "sensor", 60, t0, blockedNow: false);
        Assert(state.PendingApply && !state.Blocked, "refresh while free records standby without blocking");
        HandoffRules.EvaluateBrightness(state, t0.AddSeconds(1), blockedNow: false);
        Assert(state.AppliedBrightness == null, "refresh-only does not move the display while channel is free");
        HandoffRules.EvaluateBrightness(state, t0.AddSeconds(2), blockedNow: true);
        Assert(state.Blocked && state.AppliedBrightness == null, "rule ownership marks pending refresh as blocked");
        HandoffRules.EvaluateBrightness(state, t0.AddSeconds(3), blockedNow: false);
        Equal(60, state.AppliedBrightness, "fresh refreshed intent hands off on release");

        var applied = new ExternalBrightnessState();
        HandoffRules.RecordCooperativeBrightness(applied, "sensor", 50, t0, blockedNow: false);
        HandoffRules.RefreshBrightness(applied, "sensor", 75, t0.AddSeconds(1), blockedNow: false);
        Equal(50, applied.AppliedBrightness, "refresh from same source keeps visible applied value");
        Equal(75, applied.Brightness, "refresh updates latest intent value");
        HandoffRules.EvaluateBrightness(applied, t0.AddSeconds(2), blockedNow: false);
        Equal(50, applied.AppliedBrightness, "visible value unchanged until handoff");
        HandoffRules.EvaluateBrightness(applied, t0.AddSeconds(3), blockedNow: true);
        Assert(applied.AppliedBrightness == null && applied.Blocked, "rule replaces visible external value");
        HandoffRules.EvaluateBrightness(applied, t0.AddSeconds(4), blockedNow: false);
        Equal(75, applied.AppliedBrightness, "fresh refreshed value applies on release");

        var otherSource = new ExternalBrightnessState();
        HandoffRules.RecordCooperativeBrightness(otherSource, "sensor-a", 40, t0, blockedNow: false);
        HandoffRules.RefreshBrightness(otherSource, "sensor-b", 90, t0.AddSeconds(1), blockedNow: false);
        Assert(otherSource.AppliedBrightness == null, "refresh from a different source clears previous visible value");
        Assert(!otherSource.Blocked, "different source refresh while free is standby only");
    }

    private static void TestHandoffTemperature()
    {
        var t0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var state = new ExternalTemperatureState();
        Equal(ChangeDisposition.Applied, HandoffRules.RecordCooperativeTemperature(state, "temp", -50, 4000, t0, blockedNow: false), "free temperature applies");
        Equal(-50, state.AppliedNative, "applied temperature");
        Equal(4000, state.RequestedKelvin, "requested kelvin preserved");

        var deferred = new ExternalTemperatureState();
        Equal(ChangeDisposition.Deferred, HandoffRules.RecordCooperativeTemperature(deferred, "temp", -40, 4500, t0, blockedNow: true), "owned temperature defers");
        Assert(deferred.AppliedNative == null && deferred.PendingApply && deferred.Blocked, "deferred temperature state");
        HandoffRules.EvaluateTemperature(deferred, t0.AddSeconds(4), blockedNow: false);
        Equal(-40, deferred.AppliedNative, "fresh temperature intent promotes after rule release");
        Assert(!deferred.PendingApply, "promoted temperature clears pending");

        var expired = new ExternalTemperatureState();
        HandoffRules.RecordCooperativeTemperature(expired, "temp", -60, 4000, t0, blockedNow: true);
        HandoffRules.EvaluateTemperature(expired, t0.AddSeconds(6), blockedNow: false);
        Assert(expired.AppliedNative == null, "expired temperature intent never returns");

        var sticky = new ExternalTemperatureState();
        HandoffRules.RecordCooperativeTemperature(sticky, "temp", -30, 5000, t0, blockedNow: false);
        HandoffRules.EvaluateTemperature(sticky, t0.AddSeconds(7), blockedNow: false);
        Equal(-30, sticky.AppliedNative, "applied external temperature remains visible after expiry when unowned");
        HandoffRules.EvaluateTemperature(sticky, t0.AddSeconds(8), blockedNow: true);
        Assert(sticky.AppliedNative == null, "rule or manual action replaces external tint");
        HandoffRules.EvaluateTemperature(sticky, t0.AddSeconds(9), blockedNow: false);
        Assert(sticky.AppliedNative == null, "stale replaced external tint does not return");

        var refresh = new ExternalTemperatureState();
        HandoffRules.RefreshTemperature(refresh, "temp", -20, 5500, t0, blockedNow: false);
        Assert(refresh.AppliedNative == null && refresh.PendingApply && !refresh.Blocked, "refresh temperature is standby only when free");
        HandoffRules.EvaluateTemperature(refresh, t0.AddSeconds(1), blockedNow: false);
        Assert(refresh.AppliedNative == null, "refresh temperature does not apply while free");
        HandoffRules.EvaluateTemperature(refresh, t0.AddSeconds(2), blockedNow: true);
        Assert(refresh.Blocked, "rule owns channel and blocks refresh");
        HandoffRules.EvaluateTemperature(refresh, t0.AddSeconds(3), blockedNow: false);
        Equal(-20, refresh.AppliedNative, "fresh refreshed temperature hands off after release");
    }

    private static void TestPhase2Settings()
    {
        var settings = SettingsStore.CreateDefault();
        settings.General.Theme = "Midnight";
        settings.General.UseEnhancedSoftwareDimming = true;
        SettingsStore.Normalize(settings);
        Equal("Midnight", settings.General.Theme, "Midnight theme accepted");
        Assert(settings.General.UseEnhancedSoftwareDimming, "enhanced dimming preserved");
        settings.General.Theme = "NotATheme";
        SettingsStore.Normalize(settings);
        Equal("System", settings.General.Theme, "unknown theme normalizes to System");
        foreach (string theme in AppInfo.ValidThemes)
        {
            settings.General.Theme = theme;
            SettingsStore.Normalize(settings);
            Equal(theme, settings.General.Theme, "valid theme preserved: " + theme);
        }
        var clone = SettingsStore.Clone(settings);
        Assert(clone.General.UseEnhancedSoftwareDimming, "clone keeps enhanced dimming");
        Equal("1.2", AppInfo.ApiRevision, "api revision 1.2");
        Assert(AppInfo.Capabilities.Contains("temperature-kelvin") && AppInfo.Capabilities.Contains("external-temperature") && AppInfo.Capabilities.Contains("vcp") && AppInfo.Capabilities.Contains("hdr"), "capabilities advertised");
    }

    private static void TestBuiltInPresets()
    {
        var settings = SettingsStore.CreateDefault();
        Equal(BuiltInPresets.Version, settings.BuiltInPresetsVersion, "built-in version set");
        Equal(3, settings.Presets.Count, "three built-in presets seeded");
        Equal(BuiltInPresets.Catalog.Count, settings.Presets.Count, "catalog count matches seeded presets");
        foreach (var template in BuiltInPresets.Catalog)
        {
            var preset = settings.Presets.FirstOrDefault(p => p.Id == template.Id);
            Assert(preset != null, "built-in preset exists: " + template.Id);
            Assert(preset!.BuiltIn && preset.Icon == template.Icon && preset.Description == template.Description, "built-in metadata preserved: " + template.Name);
            Equal(template.Name, preset.Name, "built-in name");
        }
        settings.Displays.Add(new DisplaySetting { Id = "dd_primary", Label = "Primary Display" });
        Assert(BuiltInPresets.EnsureDisplays(settings), "display backfilled into built-in presets");
        Equal(1, settings.Presets.First(p => p.Id == "ps_builtin_cinema").Displays.Count, "built-in display entry created");
        var eye = settings.Presets.First(p => p.Id == "ps_builtin_eye_comfort");
        Equal(65, eye.Displays[0].Brightness, "eye comfort brightness");
        Equal(45, eye.Displays[0].Contrast, "eye comfort contrast");
        Equal(-35, eye.Displays[0].Temperature, "eye comfort temperature");
        Equal(HdrMode.Off, eye.Displays[0].Hdr, "eye comfort HDR off");
        Equal(5100, TemperatureMath.NativeToKelvin(-35), "eye comfort warm kelvin");
        var cinema = settings.Presets.First(p => p.Id == "ps_builtin_cinema");
        Equal(100, cinema.Displays[0].Brightness, "cinema brightness");
        Equal(HdrMode.On, cinema.Displays[0].Hdr, "cinema HDR on");
        var gaming = settings.Presets.First(p => p.Id == "ps_builtin_gaming");
        Equal(85, gaming.Displays[0].Brightness, "gaming brightness");
        Equal(55, gaming.Displays[0].Contrast, "gaming contrast");
        Equal(5, gaming.Displays[0].Temperature, "gaming temperature");
        Equal(HdrMode.Off, gaming.Displays[0].Hdr, "gaming HDR off");

        settings.Displays.Add(new DisplaySetting { Id = "dd_new", Label = "New Display" });
        Assert(BuiltInPresets.EnsureDisplays(settings), "new display backfilled into built-ins");
        Assert(settings.Presets.All(p => p.Displays.Any(d => d.DisplayId == "dd_new")), "every built-in has the new display");
        Assert(!BuiltInPresets.EnsureDisplays(settings), "backfill is idempotent");
        Equal(1, settings.Presets.First(p => p.Id == "ps_builtin_eye_comfort").Displays.Count(d => d.DisplayId == "dd_new"), "no duplicate display entry");

        settings.Presets.RemoveAll(p => p.Id == "ps_builtin_gaming");
        SettingsStore.Normalize(settings);
        Assert(settings.Presets.All(p => p.Id != "ps_builtin_gaming"), "deleted built-in is not re-seeded");
        Equal(2, settings.Presets.Count(p => p.BuiltIn), "remaining built-ins preserved");

        var custom = new AppSettings();
        custom.Presets.Add(new Preset { Id = "ps_custom", Name = "Gaming", Icon = "sliders" });
        SettingsStore.Normalize(custom);
        Equal(4, custom.Presets.Count, "existing custom presets kept on seeding");
        Assert(custom.Presets.First(p => p.Id == "ps_builtin_gaming").Name != "Gaming", "built-in name avoids collision");
        Equal("Gaming", custom.Presets.First(p => p.Id == "ps_custom").Name, "custom preset name unchanged");
    }

    private static void TestPresetHdrResolution()
    {
        var settings = new AppSettings();
        settings.Presets.Add(new Preset
        {
            Id = "ps_hdr",
            Name = "HDR On",
            Displays =
            {
                new PresetDisplay { DisplayId = "dd_1", Included = true, IncludeBrightness = false, IncludeContrast = false, IncludeTemperature = false, Hdr = HdrMode.On }
            }
        });
        settings.Presets.Add(new Preset
        {
            Id = "ps_sdr",
            Name = "HDR Off",
            Displays =
            {
                new PresetDisplay { DisplayId = "dd_1", Included = true, Brightness = 70, Hdr = HdrMode.Off }
            }
        });
        var hdrOnly = RuleEngine.ResolveLevels(settings, new LevelsData { UsePreset = true, PresetId = "ps_hdr" }, "dd_1");
        Assert(hdrOnly.Any, "HDR-only preset resolves as an active control set");
        Equal(HdrMode.On, hdrOnly.Hdr, "preset HDR mode resolved");
        Assert(hdrOnly.Brightness == null && hdrOnly.Contrast == null && hdrOnly.Temperature == null, "unchecked levels omitted");

        var baseline = new DisplaySetting { Id = "dd_1", Brightness = 100, Contrast = 50, Temperature = 0 };
        var snapshot = new SystemSnapshot { Now = new DateTime(2026, 1, 1, 12, 0, 0) };
        settings.Schedules.Add(new Schedule
        {
            Id = "sched_media",
            TargetId = Scopes.All,
            StartMinute = 0,
            EndMinute = 1439,
            Levels = new LevelsData { UsePreset = true, PresetId = "ps_hdr" }
        });
        var eval = RuleEngine.EvaluateDisplay(settings, baseline, "dd_1", snapshot, new PauseFlags());
        Equal(HdrMode.On, eval.RuleHdr, "schedule preset drives HDR");
        Assert(eval.RuleOwnsHdr, "rule owns HDR");
        Assert(eval.Sources.Any(s => s == "HDR on"), "HDR source listed");
        Equal(100, eval.Brightness, "HDR-only preset leaves baseline brightness");

        settings.AppRules.Add(new AppRule
        {
            Id = "rule_sdr",
            TargetId = "dd_1",
            Enabled = true,
            ExecutablePath = "game.exe",
            Levels = new LevelsData { UsePreset = true, PresetId = "ps_sdr" }
        });
        var running = new SystemSnapshot
        {
            Now = snapshot.Now,
            ForegroundExecutable = "game.exe",
            ProcessRunningProbe = _ => true
        };
        var overridden = RuleEngine.EvaluateDisplay(settings, baseline, "dd_1", running, new PauseFlags());
        Equal(HdrMode.Off, overridden.RuleHdr, "app rule HDR overrides schedule HDR");
        Equal(70, overridden.Brightness, "app rule levels still apply");

        var paused = new PauseFlags { Hdr = true };
        Assert(paused.Any, "HDR pause counts as a pause");
        var pausedEval = RuleEngine.EvaluateDisplay(settings, baseline, "dd_1", snapshot, paused);
        Equal(HdrMode.NoChange, pausedEval.RuleHdr, "HDR pause blocks rule HDR");
        Assert(!pausedEval.RuleOwnsHdr, "paused rules do not own HDR");
        paused.Clear();
        Assert(!paused.Hdr && !paused.Any, "pause clear resets HDR");

        var outcome = new PresetApplyResult
        {
            Applied = 1,
            HdrResults =
            {
                new PresetHdrOutcome { DisplayId = "dd_1", Label = "Display 1", Requested = HdrMode.On, Success = false, Error = "HDR is not supported on this display." }
            }
        };
        Assert(outcome.HdrFailed, "failed HDR marks preset result");
        Assert(outcome.HdrWarning != null && outcome.HdrWarning.Contains("Display 1") && outcome.HdrWarning.Contains("not supported"), "HDR warning summary");
    }

    private static void TestHdrPresetSerialization()
    {
        var preset = new Preset
        {
            Id = "ps_hdr",
            Name = "Cinema",
            Description = "Big picture",
            BuiltIn = false,
            Icon = "play",
            Displays =
            {
                new PresetDisplay { DisplayId = "dd_1", Included = true, IncludeBrightness = true, Brightness = 100, IncludeContrast = true, Contrast = 55, IncludeTemperature = true, Temperature = -10, Hdr = HdrMode.On },
                new PresetDisplay { DisplayId = "dd_2", Included = true, Hdr = HdrMode.Off }
            }
        };
        string json = System.Text.Json.JsonSerializer.Serialize(preset, SettingsStore.JsonOptions);
        Assert(json.Contains("\"Hdr\": \"On\""), "HDR mode serialized as string");
        var roundTrip = System.Text.Json.JsonSerializer.Deserialize<Preset>(json, SettingsStore.JsonOptions)!;
        Equal(HdrMode.On, roundTrip.Displays[0].Hdr, "HDR on round trip");
        Equal(HdrMode.Off, roundTrip.Displays[1].Hdr, "HDR off round trip");
        Equal("Big picture", roundTrip.Description, "description round trip");
        Equal("play", roundTrip.Icon, "icon round trip");

        string legacy = "{\"Id\":\"ps_legacy\",\"Name\":\"Old\",\"Displays\":[{\"DisplayId\":\"dd_1\",\"Included\":true,\"IncludeBrightness\":true,\"Brightness\":80}]}";
        var oldPreset = System.Text.Json.JsonSerializer.Deserialize<Preset>(legacy, SettingsStore.JsonOptions)!;
        Equal(HdrMode.NoChange, oldPreset.Displays[0].Hdr, "legacy preset defaults to HDR no change");
        Equal("", oldPreset.Description, "legacy description default");
        Assert(!oldPreset.BuiltIn, "legacy preset not built-in");
        Equal("sliders", oldPreset.Icon, "legacy icon default");

        var settings = new AppSettings();
        settings.Presets.Add(oldPreset);
        SettingsStore.Normalize(settings);
        Equal(BuiltInPresets.Version, settings.BuiltInPresetsVersion, "legacy settings get built-in version");
        Equal(4, settings.Presets.Count, "legacy settings get built-ins alongside old presets");
        Equal(HdrMode.NoChange, settings.Presets.First(p => p.Id == "ps_legacy").Displays[0].Hdr, "normalize keeps old preset HDR no change");
    }
}
