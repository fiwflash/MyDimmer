using Microsoft.Win32;
using MyDimmer.Core;

namespace MyDimmer.App;

public sealed class AppHost
{
    private readonly SettingsStore _store;
    private readonly DdcHealthStore _healthStore;
    private readonly DisplayManager _displays;
    private readonly SystemEnvironment _environment;
    private readonly AutomationEngine _automation;
    private readonly HotkeyManager _hotkeys;
    private readonly PipeServer _pipe;
    private readonly CommandProcessor _commandProcessor;
    private readonly System.Windows.Forms.Timer _automationTimer = new() { Interval = 500 };
    private readonly System.Windows.Forms.Timer _guardTimer = new() { Interval = 2000 };
    private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 800 };
    private AppSettings _settings;
    private AppSettings? _persisted;
    private MainForm? _mainForm;
    private HudForm? _hud;
    private TrayIconService? _tray;
    private ContextMenuStrip? _trayMenu;
    private Icon? _appIcon;
    private ApplicationContext? _appContext;
    private bool _exiting;
    private bool _shutdownDone;
    private bool _settingsOpen;

    public event Action? UiStateChanged;

    public AppSettings Settings => _settings;
    public DisplayManager Displays => _displays;
    public DdcHealthStore HealthStore => _healthStore;
    public AutomationEngine Automation => _automation;
    public bool IsExiting => _exiting;

    public AppHost()
    {
        _store = new SettingsStore();
        _settings = _store.Load();
        _healthStore = new DdcHealthStore();
        _displays = new DisplayManager(_settings, _healthStore);
        _environment = new SystemEnvironment();
        _automation = new AutomationEngine(_settings, _displays, _environment);
        _hotkeys = new HotkeyManager();
        _hotkeys.Pressed += OnHotkeyPressed;
        _commandProcessor = new CommandProcessor(() => _settings, _displays, _automation, SaveNow, () => ShowMain(false), () => _ = Task.Delay(250).ContinueWith(_ => BeginExit()));
        _pipe = new PipeServer(_commandProcessor.Handle);
    }

    public void Run()
    {
        _appIcon = UiTheme.CreateAppIcon(SystemInformation.SmallIconSize.Width);
        _displays.DisplaysChanged += OnDisplaysChanged;
        _automation.StateChanged += OnAutomationStateChanged;

        _displays.Refresh();
        if (_displays.SettingsDirty)
        {
            _displays.SettingsDirty = false;
            SaveNowQuiet();
        }

        _mainForm = new MainForm(this);
        _ = _mainForm.Handle;
        _hud = new HudForm();
        _ = _hud.Handle;

        SetupTray();

        _automationTimer.Tick += (_, _) =>
        {
            try { _automation.Tick(); } catch { }
        };
        _guardTimer.Tick += (_, _) =>
        {
            if (_settings.General.ExtraGammaGuard) _displays.GuardTick();
        };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveNowQuiet();
        };

        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        StartupManager.SetStartWithWindows(_settings.General.StartWithWindows, Application.ExecutablePath);
        RegisterHotkeys();
        if (_settings.General.LocalAutomationEnabled) _pipe.Start();

        _mainForm.ApplyGeneralSettings();
        _mainForm.ReloadTargets();
        ApplyTrayVisibility();

        _appContext = new ApplicationContext();
        _automationTimer.Start();
        _guardTimer.Start();
        _automation.Tick(forceDisplayApply: true);

        if (!_settings.General.StartInTray)
        {
            _mainForm.ArmAutoHideFromTray(false);
            _mainForm.Show();
            _mainForm.ReloadTargets();
        }

        Application.Run(_appContext);
    }

    private void SetupTray()
    {
        _trayMenu = new ContextMenuStrip();
        _tray = new TrayIconService(_appIcon!);
        _tray.Clicked += () => ShowMain(true);
        _tray.ContextMenuRequested += () =>
        {
            RebuildTrayMenu();
            _trayMenu.Show(Cursor.Position);
        };
        _tray.WheelScrolled += TrayWheel;
    }

    private void ApplyTrayVisibility()
    {
        _tray?.SetVisible(_settings.General.ShowTrayIcon);
    }

    private void RebuildTrayMenu()
    {
        if (_trayMenu == null) return;
        _trayMenu.Items.Clear();
        var openItem = new ToolStripMenuItem("Open MyDimmer") { Font = new Font(_trayMenu.Font, FontStyle.Bold) };
        openItem.Click += (_, _) => ShowMain(true);
        _trayMenu.Items.Add(openItem);
        _trayMenu.Items.Add(new ToolStripSeparator());

        var presetsMenu = new ToolStripMenuItem("Presets");
        if (_settings.Presets.Count == 0)
        {
            presetsMenu.DropDownItems.Add(new ToolStripMenuItem("No saved presets") { Enabled = false });
        }
        else
        {
            foreach (var preset in _settings.Presets)
            {
                var item = new ToolStripMenuItem(preset.Name);
                var captured = preset;
                item.Click += (_, _) => ManualApplyPreset(captured);
                presetsMenu.DropDownItems.Add(item);
            }
        }
        _trayMenu.Items.Add(presetsMenu);

        string targetId = CurrentTargetId;
        var targets = ResolveTarget(targetId);
        var resetItem = new ToolStripMenuItem("Reset levels");
        resetItem.Click += (_, _) => ManualReset(targetId);
        _trayMenu.Items.Add(resetItem);

        var resumeItem = new ToolStripMenuItem("Resume automation") { Enabled = _automation.HasPauses(targets) };
        resumeItem.Click += (_, _) => ResumeAutomation(targetId);
        _trayMenu.Items.Add(resumeItem);

        _trayMenu.Items.Add(new ToolStripSeparator());
        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => BeginExit();
        _trayMenu.Items.Add(exitItem);
    }

    private void TrayWheel(int steps)
    {
        if (steps == 0) return;
        string targetId = CurrentTargetId;
        var targets = ResolveTarget(targetId);
        if (targets.Count == 0) return;
        int current = (int)Math.Round(targets.Average(d => _automation.GetEvaluation(d.Id)?.Brightness ?? d.Setting.Brightness));
        int next = Math.Clamp(current + steps * 5, 0, 100);
        ManualSetBrightness(targetId, next, "tray");
    }

    private string CurrentTargetId => _mainForm?.SelectedTargetId ?? _settings.LastSelectedTargetId ?? Scopes.All;

    public IReadOnlyList<DisplayRuntime> ResolveTarget(string targetId) => _displays.ResolveTarget(targetId);

    public void SetSelectedTarget(string targetId)
    {
        _settings.LastSelectedTargetId = targetId;
        RequestSave();
    }

    public void ManualSetBrightness(string targetId, int value, string dragSource = "ui")
    {
        var targets = ResolveTarget(targetId);
        if (targets.Count == 0) return;
        _automation.ManualSetBrightness(targets, value, _settings.General.KeepBrightnessDifferences);
        RequestSave();
        if (dragSource != "slider") ShowHud($"Brightness {value}%");
        NotifyUiStateChanged();
    }

    public void ManualSetContrast(string targetId, int value)
    {
        var targets = ResolveTarget(targetId);
        if (targets.Count == 0) return;
        _automation.ManualSetContrast(targets, value);
        RequestSave();
        NotifyUiStateChanged();
    }

    public void ManualSetTemperature(string targetId, int native)
    {
        var targets = ResolveTarget(targetId);
        if (targets.Count == 0) return;
        _automation.ManualSetTemperature(targets, native);
        RequestSave();
        NotifyUiStateChanged();
    }

    public void ManualReset(string targetId)
    {
        var targets = ResolveTarget(targetId);
        if (targets.Count == 0) return;
        _automation.ManualReset(targets);
        RequestSave();
        ShowHud("Reset levels");
        NotifyUiStateChanged();
    }

    public void ManualApplyPreset(Preset preset)
    {
        var result = _automation.ApplyPreset(preset);
        RequestSave();
        string message = result.HdrFailed ? $"Preset: {preset.Name} · HDR warning" : $"Preset: {preset.Name}";
        ShowHud(message);
        if (result.HdrFailed)
        {
            MessageBox.Show("Preset applied, but HDR could not be changed:\n\n" + result.HdrWarning, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        NotifyUiStateChanged();
    }

    public void ResumeAutomation(string targetId)
    {
        var targets = ResolveTarget(targetId);
        if (targets.Count == 0) return;
        _automation.ResumeAutomation(targets);
        ShowHud("Automation resumed");
        NotifyUiStateChanged();
    }

    public void AddPreset(Preset preset)
    {
        _settings.Presets.Add(preset);
        SaveNow();
        _mainForm?.ReloadPresets();
        ShowHud($"Preset saved: {preset.Name}");
        NotifyUiStateChanged();
    }

    public void OpenSettings()
    {
        if (_settingsOpen) return;
        _settingsOpen = true;
        try
        {
            using var form = new SettingsForm(this);
            if (_mainForm != null && _mainForm.Visible)
            {
                form.ShowDialog(_mainForm);
            }
            else
            {
                form.ShowDialog();
            }
        }
        finally
        {
            _settingsOpen = false;
        }
    }

    public IReadOnlyList<string> ApplySettings(AppSettings newSettings)
    {
        SettingsStore.Normalize(newSettings);
        BuiltInPresets.EnsureDisplays(newSettings);
        _settings = newSettings;
        _displays.UpdateSettings(_settings);
        _automation.UpdateSettings(_settings);
        SaveNow();
        StartupManager.SetStartWithWindows(_settings.General.StartWithWindows, Application.ExecutablePath);
        RegisterHotkeys();
        if (_settings.General.LocalAutomationEnabled) _pipe.Start(); else _pipe.Stop();
        ApplyTrayVisibility();
        _mainForm?.ApplyGeneralSettings();
        _mainForm?.ReloadTargets();
        NotifyUiStateChanged();
        return _hotkeys.RegistrationErrors;
    }

    private void RegisterHotkeys()
    {
        try
        {
            _hotkeys.RegisterAll(_settings.Hotkeys, _settings.General.EnableHotkeys);
        }
        catch
        {
        }
    }

    private void OnHotkeyPressed(HotkeyBinding binding)
    {
        var outcome = _automation.ExecuteHotkey(binding);
        if (outcome.IsError)
        {
            ShowHud(outcome.Message);
            return;
        }
        if (outcome.UiAction == "show-hide")
        {
            ToggleMain();
            return;
        }
        if (outcome.UiAction == "cycle-displays")
        {
            ShowMain(true);
            _mainForm?.CycleTarget();
            return;
        }
        if (outcome.SettingsChanged) RequestSave();
        if (!string.IsNullOrEmpty(outcome.Message)) ShowHud(outcome.Message);
        NotifyUiStateChanged();
    }

    public void ShowHud(string text)
    {
        if (!_settings.General.BriefFeedbackEnabled) return;
        RunOnUi(() => _hud?.ShowMessage(text, _settings.General.HudSeconds));
    }

    public void ShowMain(bool fromTray)
    {
        RunOnUi(() =>
        {
            if (_mainForm == null || _mainForm.IsDisposed) return;
            if (!_mainForm.Visible)
            {
                _mainForm.ArmAutoHideFromTray(fromTray);
                _mainForm.Show();
            }
            else
            {
                _mainForm.ArmAutoHideFromTray(false);
            }
            if (_mainForm.WindowState == FormWindowState.Minimized) _mainForm.WindowState = FormWindowState.Normal;
            _mainForm.ReloadTargets();
            _mainForm.Activate();
            _mainForm.BringToFront();
        });
    }

    private void ToggleMain()
    {
        RunOnUi(() =>
        {
            if (_mainForm == null || _mainForm.IsDisposed) return;
            if (_mainForm.Visible && _mainForm.WindowState != FormWindowState.Minimized)
            {
                _mainForm.Hide();
            }
            else
            {
                ShowMain(true);
            }
        });
    }

    public void BeginExit()
    {
        if (_exiting) return;
        _exiting = true;
        RunOnUi(Shutdown);
    }

    private void Shutdown()
    {
        if (_shutdownDone) return;
        _shutdownDone = true;
        bool pendingSave = _saveTimer.Enabled;
        _automationTimer.Stop();
        _guardTimer.Stop();
        _saveTimer.Stop();
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _hotkeys.Pressed -= OnHotkeyPressed;
        _hotkeys.Dispose();
        _pipe.Dispose();
        if (pendingSave)
        {
            SaveNowQuiet();
        }
        else if (_persisted != null)
        {
            try
            {
                _store.Save(_persisted);
            }
            catch
            {
            }
        }
        _displays.Shutdown(_settings.General.RestoreHardwareOnExit, _settings.General.RestoreSoftwareOnExit);
        if (_tray != null)
        {
            _tray.SetVisible(false);
            _tray.Dispose();
            _tray = null;
        }
        _hud?.Close();
        if (_mainForm != null && !_mainForm.IsDisposed) _mainForm.Close();
        _appIcon?.Dispose();
        _appContext?.ExitThread();
        Application.ExitThread();
    }

    private void OnAutomationStateChanged()
    {
        NotifyUiStateChanged();
    }

    private void OnDisplaysChanged()
    {
        NotifyUiStateChanged();
    }

    private void NotifyUiStateChanged()
    {
        if (_mainForm == null || _mainForm.IsDisposed) return;
        RunOnUi(() =>
        {
            if (_mainForm == null || _mainForm.IsDisposed) return;
            UiStateChanged?.Invoke();
        });
    }

    private void RunOnUi(Action action)
    {
        var form = _mainForm;
        if (form == null || form.IsDisposed) return;
        try
        {
            if (form.InvokeRequired)
            {
                form.BeginInvoke(action);
            }
            else
            {
                action();
            }
        }
        catch (ObjectDisposedException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
        {
            _environment.SetLocked(true);
            RunOnUi(() => _automation.Tick());
        }
        else if (e.Reason == SessionSwitchReason.SessionUnlock)
        {
            _environment.SetLocked(false);
            RunOnUi(() =>
            {
                _displays.GuardTick();
                _automation.Tick(forceDisplayApply: false);
            });
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            _environment.NotifyResume();
            RunOnUi(RefreshDisplaysAndAutomation);
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        RunOnUi(RefreshDisplaysAndAutomation);
    }

    private void RefreshDisplaysAndAutomation()
    {
        try
        {
            _displays.Refresh();
            if (_displays.SettingsDirty)
            {
                _displays.SettingsDirty = false;
                SaveNowQuiet();
            }
            _automation.Tick(forceDisplayApply: true);
            _mainForm?.ReloadTargets();
            NotifyUiStateChanged();
        }
        catch
        {
        }
    }

    public void RequestSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void SaveNow()
    {
        try
        {
            Persist(_settings);
        }
        catch (Exception ex)
        {
            ShowHud("Could not save settings: " + ex.Message);
        }
    }

    private void SaveNowQuiet()
    {
        try
        {
            Persist(_settings);
        }
        catch
        {
        }
    }

    private void Persist(AppSettings settings)
    {
        _store.Save(settings);
        _persisted = SettingsStore.Clone(settings);
    }
}
