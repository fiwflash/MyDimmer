using MyDimmer.Core;

namespace MyDimmer.App;

public sealed partial class SettingsForm
{
    private ComboBox _launchCombo = new();
    private CheckBox _startWithWindowsCheck = new();
    private CheckBox _showTrayCheck = new();
    private CheckBox _autoHideCheck = new();
    private CheckBox _briefHudCheck = new();
    private NumericUpDown _hudSecondsNum = new();
    private CheckBox _reapplyCheck = new();
    private CheckBox _restoreHardwareCheck = new();
    private CheckBox _restoreSoftwareCheck = new();
    private CheckBox _keepDiffCheck = new();
    private CheckBox _gammaGuardCheck = new();
    private CheckBox _enhancedDimmingCheck = new();
    private Label _nightLightStatusLabel = new();
    private System.Windows.Forms.Timer? _generalTimer;
    private CheckBox _enableSchedulesCheck = new();
    private CheckBox _enableRulesCheck = new();
    private CheckBox _enableTriggersCheck = new();
    private CheckBox _enableHotkeysCheck = new();
    private CheckBox _localAutomationCheck = new();
    private ComboBox _themeCombo = new();
    private TrackBar _opacitySlider = new();
    private Label _opacityValueLabel = new();
    private CheckBox _alwaysOnTopCheck = new();
    private CheckBox _showBrightnessCheck = new();
    private CheckBox _showContrastCheck = new();
    private CheckBox _showTempCheck = new();
    private CheckBox _showDisplaysCheck = new();
    private CheckBox _showPresetsCheck = new();
    private CheckBox _showStatusCheck = new();
    private bool _generalLoading;
    private bool _generalLoaded;

    private void InitializeGeneralTab(TabPage page, Panel p)
    {
        p.AutoScrollMinSize = new Size(800, 636);
        var inner = new TabControl { Location = new Point(0, 0), Size = new Size(800, 634) };
        p.Controls.Add(inner);

        var behavior = new TabPage("Behavior") { AutoScroll = true, AutoScrollMinSize = new Size(770, 690) };
        var appearance = new TabPage("Appearance") { AutoScroll = true, AutoScrollMinSize = new Size(770, 460) };
        inner.TabPages.Add(behavior);
        inner.TabPages.Add(appearance);

        var appGroup = AddGroup(behavior, "App behavior", 10, 8, 750, 194);
        _startWithWindowsCheck = AddCheck(appGroup, "Start with Windows (current user sign-in)", 16, 26, 420, 24, GeneralControlChanged);
        AddLabel(appGroup, "Launch behavior", 16, 58, 120, 20);
        _launchCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _launchCombo.Items.AddRange(new object[] { "Show window", "Start in tray" });
        _launchCombo.SetBounds(150, 54, 240, 28);
        _launchCombo.SelectedIndexChanged += GeneralControlChanged;
        appGroup.Controls.Add(_launchCombo);
        _showTrayCheck = AddCheck(appGroup, "Show tray icon (close hides MyDimmer to the tray)", 16, 88, 520, 24, GeneralControlChanged);
        _autoHideCheck = AddCheck(appGroup, "Automatically hide when opened from tray", 36, 114, 460, 24, GeneralControlChanged);
        _briefHudCheck = AddCheck(appGroup, "Briefly show a status toast when levels change", 16, 140, 350, 24, GeneralControlChanged);
        _hudSecondsNum.SetBounds(374, 138, 64, 26);
        _hudSecondsNum.Minimum = 1;
        _hudSecondsNum.Maximum = 15;
        _hudSecondsNum.ValueChanged += GeneralControlChanged;
        appGroup.Controls.Add(_hudSecondsNum);
        AddLabel(appGroup, "seconds", 444, 142, 70, 20);

        var brightnessGroup = AddGroup(behavior, "Brightness behavior", 10, 210, 750, 196);
        _reapplyCheck = AddCheck(brightnessGroup, "Reapply saved brightness on launch", 16, 24, 520, 24, GeneralControlChanged);
        _restoreHardwareCheck = AddCheck(brightnessGroup, "Restore hardware brightness on exit (DDC/CI and WMI)", 16, 50, 620, 24, GeneralControlChanged);
        _restoreSoftwareCheck = AddCheck(brightnessGroup, "Restore software adjustments on exit (remove gamma dimming and tint)", 16, 76, 700, 24, GeneralControlChanged);
        _keepDiffCheck = AddCheck(brightnessGroup, "Keep brightness differences when adjusting display groups", 16, 102, 700, 24, GeneralControlChanged);
        _gammaGuardCheck = AddCheck(brightnessGroup, "Extra software dimming protection (Gamma Guard — reapply gamma if another app resets it)", 16, 128, 720, 24, GeneralControlChanged);
        _enhancedDimmingCheck = AddCheck(brightnessGroup, "Enhanced software dimming (deeper gamma floor for very dark rooms)", 16, 154, 720, 24, GeneralControlChanged);

        var automationGroup = AddGroup(behavior, "Automation and hotkeys", 10, 414, 750, 110);
        _enableSchedulesCheck = AddCheck(automationGroup, "Schedules", 16, 26, 200, 24, GeneralControlChanged);
        _enableRulesCheck = AddCheck(automationGroup, "App rules", 250, 26, 200, 24, GeneralControlChanged);
        _enableTriggersCheck = AddCheck(automationGroup, "Triggers", 16, 52, 200, 24, GeneralControlChanged);
        _enableHotkeysCheck = AddCheck(automationGroup, "Hotkeys", 250, 52, 200, 24, GeneralControlChanged);
        AddLabel(automationGroup, "Global switches. Saved On/Off states stay in place when a category is turned off.", 16, 80, 700, 20, color: SystemColors.GrayText);

        var advancedGroup = AddGroup(behavior, "Compatibility and privacy", 10, 532, 750, 138);
        _localAutomationCheck = AddCheck(advancedGroup, "Enable local automation (CLI through a current-user named pipe)", 16, 22, 620, 24, GeneralControlChanged);
        _nightLightStatusLabel = AddLabel(advancedGroup, "Windows Night Light: checking...", 16, 50, 712, 20, color: SystemColors.GrayText);
        AddLabel(advancedGroup, @"Night Light compatibility composes software dimming and tint on top of Windows Night Light and reapplies when Night Light turns off. No telemetry, ads, license checks, or update pings. Settings live in %LOCALAPPDATA%\MyDimmer\settings.json; CLI commands stay on this PC over a local named pipe.", 16, 74, 712, 54, color: SystemColors.GrayText);

        var themeGroup = AddGroup(appearance, "Theme and window", 10, 8, 750, 166);
        AddLabel(themeGroup, "Theme", 16, 32, 80, 20);
        _themeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _themeCombo.Items.AddRange(AppInfo.ValidThemes.Cast<object>().ToArray());
        _themeCombo.SetBounds(120, 28, 220, 28);
        _themeCombo.SelectedIndexChanged += GeneralControlChanged;
        themeGroup.Controls.Add(_themeCombo);
        AddLabel(themeGroup, "Main window opacity", 16, 72, 150, 20);
        _opacitySlider.Minimum = 40;
        _opacitySlider.Maximum = 100;
        _opacitySlider.TickStyle = TickStyle.None;
        _opacitySlider.AutoSize = false;
        _opacitySlider.SetBounds(170, 66, 300, 34);
        _opacitySlider.SmallChange = 5;
        _opacitySlider.LargeChange = 10;
        _opacitySlider.ValueChanged += GeneralControlChanged;
        themeGroup.Controls.Add(_opacitySlider);
        _opacityValueLabel.SetBounds(480, 72, 70, 20);
        themeGroup.Controls.Add(_opacityValueLabel);
        _alwaysOnTopCheck = AddCheck(themeGroup, "Always on top", 16, 114, 300, 24, GeneralControlChanged);

        var showGroup = AddGroup(appearance, "Show in MyDimmer", 10, 182, 750, 190);
        AddLabel(showGroup, "Sliders", 16, 28, 200, 20, bold: true);
        _showBrightnessCheck = AddCheck(showGroup, "Brightness", 16, 54, 240, 24, GeneralControlChanged);
        _showContrastCheck = AddCheck(showGroup, "Contrast", 16, 80, 240, 24, GeneralControlChanged);
        _showTempCheck = AddCheck(showGroup, "Temperature (warm / cool tint)", 16, 106, 280, 24, GeneralControlChanged);
        AddLabel(showGroup, "Other items", 360, 28, 200, 20, bold: true);
        _showDisplaysCheck = AddCheck(showGroup, "Displays selector", 360, 54, 260, 24, GeneralControlChanged);
        _showPresetsCheck = AddCheck(showGroup, "Presets selector", 360, 80, 260, 24, GeneralControlChanged);
        _showStatusCheck = AddCheck(showGroup, "Automation status and Resume link", 360, 106, 330, 24, GeneralControlChanged);
        AddLabel(showGroup, "Keep at least one slider or the preset selector visible. Hiding Temperature does not remove its tint — move it to Neutral first.", 16, 142, 712, 36, color: SystemColors.GrayText);

        string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name, "settings.json");
        AddLabel(appearance, "Settings file: " + settingsPath, 10, 382, 740, 20, color: SystemColors.GrayText);
        AddLabel(appearance, "Themes preview immediately, including owner-drawn tabs and the dark window title bar.", 10, 406, 740, 20, color: SystemColors.GrayText);

        _generalTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        _generalTimer.Tick += (_, _) => UpdateNightLightStatus();
        _generalTimer.Start();
        page.Disposed += (_, _) =>
        {
            _generalTimer?.Stop();
            _generalTimer?.Dispose();
            _generalTimer = null;
        };
    }

    private void UpdateNightLightStatus()
    {
        if (_nightLightStatusLabel.IsDisposed) return;
        var state = NightLightDetector.IsOn();
        _nightLightStatusLabel.Text = state switch
        {
            true => "Windows Night Light: On — MyDimmer composes dimming and tint on top of Night Light and reapplies when it turns off.",
            false => "Windows Night Light: Off — software dimming and tint apply normally.",
            _ => "Windows Night Light: status unavailable on this Windows build (dimming still applies normally)."
        };
        _nightLightStatusLabel.ForeColor = UiTheme.Current.MutedFore;
    }

    private void LoadGeneralTab()
    {
        _generalLoading = true;
        try
        {
            var g = _draft.General;
            _startWithWindowsCheck.Checked = g.StartWithWindows;
            _launchCombo.SelectedIndex = g.StartInTray ? 1 : 0;
            _showTrayCheck.Checked = g.ShowTrayIcon;
            _autoHideCheck.Checked = g.AutoHideFromTray;
            _briefHudCheck.Checked = g.BriefFeedbackEnabled;
            _hudSecondsNum.Value = Math.Clamp(g.HudSeconds, 1, 15);
            _reapplyCheck.Checked = g.ReapplyOnLaunch;
            _restoreHardwareCheck.Checked = g.RestoreHardwareOnExit;
            _restoreSoftwareCheck.Checked = g.RestoreSoftwareOnExit;
            _keepDiffCheck.Checked = g.KeepBrightnessDifferences;
            _gammaGuardCheck.Checked = g.ExtraGammaGuard;
            _enhancedDimmingCheck.Checked = g.UseEnhancedSoftwareDimming;
            _enableSchedulesCheck.Checked = g.EnableSchedules;
            _enableRulesCheck.Checked = g.EnableAppRules;
            _enableTriggersCheck.Checked = g.EnableTriggers;
            _enableHotkeysCheck.Checked = g.EnableHotkeys;
            _localAutomationCheck.Checked = g.LocalAutomationEnabled;
            int themeIndex = Array.IndexOf(AppInfo.ValidThemes, g.Theme);
            _themeCombo.SelectedIndex = themeIndex >= 0 ? themeIndex : 0;
            _opacitySlider.Value = Math.Clamp((int)Math.Round(g.WindowOpacity * 100), 40, 100);
            UpdateNightLightStatus();
            _opacityValueLabel.Text = $"{_opacitySlider.Value}%";
            _alwaysOnTopCheck.Checked = g.AlwaysOnTop;
            _showBrightnessCheck.Checked = g.ShowBrightness;
            _showContrastCheck.Checked = g.ShowContrast;
            _showTempCheck.Checked = g.ShowTemperature;
            _showDisplaysCheck.Checked = g.ShowDisplays;
            _showPresetsCheck.Checked = g.ShowPresets;
            _showStatusCheck.Checked = g.ShowAutomationStatus;
        }
        finally
        {
            _generalLoading = false;
            _generalLoaded = true;
        }
    }

    private void GeneralControlChanged(object? sender, EventArgs e)
    {
        if (_generalLoading || !_generalLoaded) return;
        var g = _draft.General;
        g.StartWithWindows = _startWithWindowsCheck.Checked;
        g.StartInTray = _launchCombo.SelectedIndex == 1;
        g.ShowTrayIcon = _showTrayCheck.Checked;
        g.AutoHideFromTray = _autoHideCheck.Checked;
        g.BriefFeedbackEnabled = _briefHudCheck.Checked;
        g.HudSeconds = (int)_hudSecondsNum.Value;
        g.ReapplyOnLaunch = _reapplyCheck.Checked;
        g.RestoreHardwareOnExit = _restoreHardwareCheck.Checked;
        g.RestoreSoftwareOnExit = _restoreSoftwareCheck.Checked;
        g.KeepBrightnessDifferences = _keepDiffCheck.Checked;
        g.ExtraGammaGuard = _gammaGuardCheck.Checked;
        g.UseEnhancedSoftwareDimming = _enhancedDimmingCheck.Checked;
        g.EnableSchedules = _enableSchedulesCheck.Checked;
        g.EnableAppRules = _enableRulesCheck.Checked;
        g.EnableTriggers = _enableTriggersCheck.Checked;
        g.EnableHotkeys = _enableHotkeysCheck.Checked;
        g.LocalAutomationEnabled = _localAutomationCheck.Checked;
        int selectedTheme = _themeCombo.SelectedIndex >= 0 && _themeCombo.SelectedIndex < AppInfo.ValidThemes.Length ? _themeCombo.SelectedIndex : 0;
        g.Theme = AppInfo.ValidThemes[selectedTheme];
        g.WindowOpacity = _opacitySlider.Value / 100.0;
        g.AlwaysOnTop = _alwaysOnTopCheck.Checked;
        g.ShowBrightness = _showBrightnessCheck.Checked;
        g.ShowContrast = _showContrastCheck.Checked;
        g.ShowTemperature = _showTempCheck.Checked;
        g.ShowDisplays = _showDisplaysCheck.Checked;
        g.ShowPresets = _showPresetsCheck.Checked;
        g.ShowAutomationStatus = _showStatusCheck.Checked;
        _opacityValueLabel.Text = $"{_opacitySlider.Value}%";
        if (ReferenceEquals(sender, _themeCombo))
        {
            UiTheme.Apply(this, g.Theme);
        }
    }
}
