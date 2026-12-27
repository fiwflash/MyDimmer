using System.Text.Json;
using MyDimmer.Core;

namespace MyDimmer.App;

public sealed partial class SettingsForm : Form
{
    private readonly AppHost _host;
    private readonly AppSettings _draft;
    private string _baselineJson;
    private readonly TabControl _tabs = new();
    private readonly Button _closeButton = new();
    private readonly Button _applyButton = new();
    private readonly Label _footerStatus = new();
    private readonly List<string> _tabKeys = new();
    private string _selectedTabKey = "Displays";
    private bool _closing;

    public SettingsForm(AppHost host)
    {
        _host = host;
        _draft = SettingsStore.Clone(host.Settings);
        _baselineJson = DraftJson();
        _selectedTabKey = string.IsNullOrWhiteSpace(_draft.LastSettingsTab) ? "Displays" : _draft.LastSettingsTab!;

        Text = AppInfo.Name + " Settings";
        Icon = UiTheme.CreateAppIcon();
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(80, 20);
        ClientSize = new Size(860, 740);

        _tabs.SetBounds(12, 12, 836, 666);
        _tabs.SelectedIndexChanged += (_, _) =>
        {
            if (_tabs.SelectedIndex >= 0 && _tabs.SelectedIndex < _tabKeys.Count) _selectedTabKey = _tabKeys[_tabs.SelectedIndex];
        };

        AddTab("Displays", InitializeDisplaysTab);
        AddTab("Presets", InitializePresetsTab);
        AddTab("Schedules", InitializeSchedulesTab);
        AddTab("App rules", InitializeAppRulesTab);
        AddTab("Triggers", InitializeTriggersTab);
        AddTab("Hotkeys", InitializeHotkeysTab);
        AddTab("General", InitializeGeneralTab);

        _closeButton.Text = "Close";
        _closeButton.SetBounds(538, 690, 150, 36);
        _closeButton.Click += (_, _) => RequestClose();
        _applyButton.Text = "Apply";
        _applyButton.SetBounds(698, 690, 150, 36);
        _applyButton.Click += (_, _) => ApplyDraft();

        _footerStatus.AutoEllipsis = true;
        _footerStatus.SetBounds(16, 698, 510, 22);
        _footerStatus.Text = "Changes stay as drafts until you click Apply.";
        _footerStatus.ForeColor = SystemColors.GrayText;

        Controls.AddRange(new Control[] { _tabs, _footerStatus, _closeButton, _applyButton });
        FormClosing += SettingsForm_FormClosing;
        UiTheme.Apply(this, _draft.General.Theme);

        RefreshDisplaysTab();
        RefreshPresetsList();
        RefreshSchedulesList();
        RefreshAppRulesList();
        RefreshTriggerScopeCombo();
        RefreshHotkeysList();
        LoadGeneralTab();

        int startIndex = Math.Max(0, _tabKeys.IndexOf(_selectedTabKey));
        if (_tabs.TabPages.Count > 0) _tabs.SelectedIndex = startIndex;
    }

    private void AddTab(string title, Action<TabPage, Panel> initializer)
    {
        var page = new TabPage(title) { BackColor = UiTheme.PanelBack(UiTheme.ResolveDark(_draft.General.Theme)) };
        var panel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(12), BackColor = page.BackColor };
        page.Controls.Add(panel);
        _tabs.TabPages.Add(page);
        _tabKeys.Add(title == "App rules" ? "AppRules" : title);
        initializer(page, panel);
    }

    private string DraftJson() => JsonSerializer.Serialize(_draft, SettingsStore.JsonOptions);

    private bool IsDirty() => !string.Equals(DraftJson(), _baselineJson, StringComparison.Ordinal);

    private bool ApplyDraft()
    {
        _draft.LastSettingsTab = _selectedTabKey;
        if (!ValidateDraft(out string? error))
        {
            MessageBox.Show(this, error, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        var copy = SettingsStore.Clone(_draft);
        IReadOnlyList<string> warnings;
        try
        {
            warnings = _host.ApplySettings(copy);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not apply settings:\n" + ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        _baselineJson = DraftJson();
        _footerStatus.Text = "Applied at " + DateTime.Now.ToString("HH:mm:ss") + ". You can keep editing or close Settings.";
        UiTheme.Apply(this, _draft.General.Theme);
        RefreshDisplaysTab();
        if (warnings.Count > 0)
        {
            MessageBox.Show(this, "Settings applied, but some hotkeys could not be registered:\n\n" + string.Join("\n", warnings), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return true;
    }

    private bool PromptUnsaved()
    {
        var result = MessageBox.Show(this, "Apply changes before closing Settings?", AppInfo.Name, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (result == DialogResult.Cancel) return false;
        if (result == DialogResult.Yes) return ApplyDraft();
        return true;
    }

    private void RequestClose()
    {
        if (IsDirty() && !PromptUnsaved()) return;
        _closing = true;
        Close();
    }

    private void SettingsForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_closing) return;
        if (IsDirty() && !PromptUnsaved())
        {
            e.Cancel = true;
            return;
        }
        _closing = true;
    }

    private bool ValidateDraft(out string? error)
    {
        error = null;
        if (_draft.Presets.Any(p => string.IsNullOrWhiteSpace(p.Name)))
        {
            error = "Every preset needs a name.";
            return false;
        }
        if (_draft.Presets.GroupBy(p => p.Name.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
        {
            error = "Preset names must be unique.";
            return false;
        }
        foreach (var preset in _draft.Presets)
        {
            string? presetError = ValidatePreset(preset);
            if (presetError != null)
            {
                error = $"Preset '{preset.Name}': {presetError}";
                return false;
            }
        }
        foreach (var schedule in _draft.Schedules)
        {
            if (schedule.StartMinute == schedule.EndMinute)
            {
                error = "A schedule cannot have the same start and end time.";
                return false;
            }
            string? levelsError = ValidateLevels(schedule.Levels);
            if (levelsError != null)
            {
                error = "Schedule: " + levelsError;
                return false;
            }
            if (_draft.LinkedGroups.All(g => g.Id != schedule.TargetId) && schedule.TargetId != Scopes.All && _draft.Displays.All(d => d.Id != schedule.TargetId))
            {
                error = "A schedule targets a display or group that no longer exists.";
                return false;
            }
        }
        foreach (var rule in _draft.AppRules)
        {
            if (!rule.FullscreenOnly && string.IsNullOrWhiteSpace(rule.ExecutablePath))
            {
                error = "An app rule needs an application executable, or must be a fullscreen rule.";
                return false;
            }
            string? levelsError = ValidateLevels(rule.Levels);
            if (levelsError != null)
            {
                error = "App rule: " + levelsError;
                return false;
            }
        }
        foreach (var hotkey in _draft.Hotkeys)
        {
            var validation = HotkeyManager.Validate(hotkey, _draft);
            if (!validation.IsValid)
            {
                error = $"Hotkey '{HotkeyManager.FormatGesture(hotkey.Modifiers, hotkey.Key)}': {validation.Error}";
                return false;
            }
            if (HotkeyManager.NeedsTarget(hotkey.Action) && hotkey.TargetId != Scopes.All && _draft.LinkedGroups.All(g => g.Id != hotkey.TargetId) && _draft.Displays.All(d => d.Id != hotkey.TargetId))
            {
                error = $"Hotkey '{HotkeyManager.FormatGesture(hotkey.Modifiers, hotkey.Key)}' targets a display or group that no longer exists.";
                return false;
            }
        }
        foreach (var group in _draft.LinkedGroups)
        {
            if (string.IsNullOrWhiteSpace(group.Name))
            {
                error = "Every linked display group needs a name.";
                return false;
            }
        }
        if (!_draft.General.ShowBrightness && !_draft.General.ShowContrast && !_draft.General.ShowTemperature && !_draft.General.ShowPresets)
        {
            error = "Keep at least one slider or the preset selector visible in the main window.";
            return false;
        }
        return true;
    }

    private string? ValidatePreset(Preset preset)
    {
        var included = preset.Displays.Where(d => d.Included && !string.IsNullOrWhiteSpace(d.DisplayId)).ToList();
        if (included.Count == 0) return "include at least one display.";
        if (!included.Any(d => d.IncludeBrightness || d.IncludeContrast || d.IncludeTemperature || d.Hdr != HdrMode.NoChange)) return "include at least one control (brightness, contrast, temperature, or HDR).";
        return null;
    }

    private string? ValidateLevels(LevelsData levels)
    {
        if (levels.UsePreset)
        {
            if (string.IsNullOrWhiteSpace(levels.PresetId) || _draft.Presets.All(p => p.Id != levels.PresetId)) return "the chosen saved preset no longer exists.";
            return null;
        }
        if (!levels.IncludeBrightness && !levels.IncludeContrast && !levels.IncludeTemperature) return "select at least one level (brightness, contrast, or temperature) or use a saved preset.";
        return null;
    }

    private string DescribeScopeDraft(string targetId)
    {
        if (targetId == Scopes.All) return "All displays";
        var group = _draft.LinkedGroups.FirstOrDefault(g => string.Equals(g.Id, targetId, StringComparison.OrdinalIgnoreCase));
        if (group != null) return "Group: " + group.Name;
        var display = _draft.Displays.FirstOrDefault(d => string.Equals(d.Id, targetId, StringComparison.OrdinalIgnoreCase));
        if (display != null) return string.IsNullOrWhiteSpace(display.Label) ? display.Id : display.Label;
        return targetId;
    }

    private static Preset ClonePreset(Preset preset) => new()
    {
        Id = preset.Id,
        Name = preset.Name,
        Description = preset.Description,
        BuiltIn = preset.BuiltIn,
        Icon = preset.Icon,
        Displays = preset.Displays.Select(d => new PresetDisplay
        {
            DisplayId = d.DisplayId,
            Included = d.Included,
            IncludeBrightness = d.IncludeBrightness,
            Brightness = d.Brightness,
            IncludeContrast = d.IncludeContrast,
            Contrast = d.Contrast,
            IncludeTemperature = d.IncludeTemperature,
            Temperature = d.Temperature,
            Hdr = d.Hdr
        }).ToList()
    };

    private static Schedule CloneSchedule(Schedule s) => new()
    {
        Id = s.Id,
        TargetId = s.TargetId,
        Enabled = s.Enabled,
        StartMinute = s.StartMinute,
        EndMinute = s.EndMinute,
        Levels = s.Levels.Clone()
    };

    private static AppRule CloneAppRule(AppRule r) => new()
    {
        Id = r.Id,
        TargetId = r.TargetId,
        Enabled = r.Enabled,
        ExecutablePath = r.ExecutablePath,
        FullscreenOnly = r.FullscreenOnly,
        HostOnly = r.HostOnly,
        Levels = r.Levels.Clone()
    };

    private static HotkeyBinding CloneHotkey(HotkeyBinding h) => new()
    {
        Id = h.Id,
        Enabled = h.Enabled,
        Modifiers = h.Modifiers,
        Key = h.Key,
        Action = h.Action,
        TargetId = h.TargetId,
        Value = h.Value,
        PresetId = h.PresetId
    };

    private static string NewId(string prefix) => prefix + Guid.NewGuid().ToString("N")[..12];

    private static string UniqueName(string baseName, IEnumerable<string> existing)
    {
        var set = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!set.Contains(baseName)) return baseName;
        for (int i = 1; i < 1000; i++)
        {
            string candidate = $"{baseName} ({i})";
            if (!set.Contains(candidate)) return candidate;
        }
        return baseName + " " + Guid.NewGuid().ToString("N")[..4];
    }

    private static Button AddButton(Control parent, string text, int x, int y, int w, int h, EventHandler onClick)
    {
        var button = new Button { Text = text, FlatStyle = FlatStyle.Flat };
        button.SetBounds(x, y, w, h);
        button.Click += onClick;
        parent.Controls.Add(button);
        return button;
    }

    private static Label AddLabel(Control parent, string text, int x, int y, int w, int h, bool bold = false, Color? color = null)
    {
        var label = new Label { Text = text, AutoSize = false };
        label.SetBounds(x, y, w, h);
        if (bold) label.Font = new Font(label.Font, FontStyle.Bold);
        if (color.HasValue) label.ForeColor = color.Value;
        parent.Controls.Add(label);
        return label;
    }

    private static CheckBox AddCheck(Control parent, string text, int x, int y, int w, int h, EventHandler? changed = null)
    {
        var check = new CheckBox { Text = text, AutoSize = false };
        check.SetBounds(x, y, w, h);
        if (changed != null) check.CheckedChanged += changed;
        parent.Controls.Add(check);
        return check;
    }

    private static GroupBox AddGroup(Control parent, string text, int x, int y, int w, int h)
    {
        var group = new GroupBox { Text = text };
        group.SetBounds(x, y, w, h);
        parent.Controls.Add(group);
        return group;
    }
}
