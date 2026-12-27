using MyDimmer.App.Dialogs;
using MyDimmer.Core;

namespace MyDimmer.App;

public sealed partial class SettingsForm
{
    private sealed class DisplayPickItem
    {
        public string Id { get; init; } = "";
        public string Text { get; init; } = "";
        public override string ToString() => Text;
    }

    private sealed class RememberedItem
    {
        public DisplaySetting Setting { get; init; } = null!;
        public string Text { get; init; } = "";
        public override string ToString() => Text;
    }

    private sealed class GroupItem
    {
        public LinkedGroup Group { get; init; } = null!;
        public string Text { get; init; } = "";
        public override string ToString() => Text;
    }

    private ComboBox _displayPicker = new();
    private Label _adapterLabel = new();
    private GroupBox _displayOptionsGroup = new();
    private CheckBox _displayEnabledCheck = new();
    private CheckBox _hardwareCheck = new();
    private CheckBox _softwarePausedCheck = new();
    private ComboBox _modeCombo = new();
    private Label _modeHint = new();
    private Label _hardwareStatusLabel = new();
    private Button _retryHardwareButton = new();
    private Button _resumeSoftwareButton = new();
    private Button _ddcHealthButton = new();
    private ListBox _rememberedList = new();
    private Button _forgetRememberedButton = new();
    private ListBox _groupsList = new();
    private Button _editGroupButton = new();
    private Button _removeGroupButton = new();
    private string? _selectedDisplayId;
    private bool _displayEditorLoading;

    private void InitializeDisplaysTab(TabPage page, Panel p)
    {
        p.AutoScrollMinSize = new Size(790, 615);

        _adapterLabel = AddLabel(p, "", 0, 0, 760, 22, bold: true);
        AddLabel(p, "Display", 0, 26, 200, 20, bold: true);
        _displayPicker.DropDownStyle = ComboBoxStyle.DropDownList;
        _displayPicker.SetBounds(0, 48, 430, 28);
        _displayPicker.SelectedIndexChanged += DisplayPicker_SelectedIndexChanged;
        p.Controls.Add(_displayPicker);
        AddLabel(p, "Active monitors in the current Windows display topology.\nChanges here apply when you click Apply (Retry hardware is live).", 446, 42, 320, 40, color: SystemColors.GrayText);

        _displayOptionsGroup = AddGroup(p, "Display options", 0, 86, 780, 250);
        _displayEnabledCheck = AddCheck(_displayOptionsGroup, "Brightness control enabled", 16, 28, 320, 24);
        _displayEnabledCheck.CheckedChanged += DisplayEnabledCheck_CheckedChanged;
        _hardwareCheck = AddCheck(_displayOptionsGroup, "Use hardware brightness (DDC/CI or WMI)", 16, 56, 320, 24);
        _hardwareCheck.CheckedChanged += HardwareCheck_CheckedChanged;
        _softwarePausedCheck = AddCheck(_displayOptionsGroup, "Pause software adjustments (brightness, contrast, temperature)", 340, 56, 430, 24);
        _softwarePausedCheck.CheckedChanged += SoftwarePausedCheck_CheckedChanged;

        AddLabel(_displayOptionsGroup, "Dimming options", 16, 86, 200, 20);
        _modeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _modeCombo.Items.AddRange(new object[] { "Hardware only", "Hardware + software", "Software only" });
        _modeCombo.SetBounds(16, 108, 250, 28);
        _modeCombo.SelectedIndexChanged += ModeCombo_SelectedIndexChanged;
        _displayOptionsGroup.Controls.Add(_modeCombo);

        _retryHardwareButton = AddButton(_displayOptionsGroup, "Try hardware again", 280, 107, 160, 30, RetryHardwareButton_Click);
        _resumeSoftwareButton = AddButton(_displayOptionsGroup, "Resume software", 450, 107, 160, 30, ResumeSoftwareButton_Click);
        _ddcHealthButton = AddButton(_displayOptionsGroup, "DDC health...", 620, 107, 150, 30, DdcHealthButton_Click);

        _modeHint = AddLabel(_displayOptionsGroup, "Hardware + software: 100–30% uses the hardware range; below 30% adds software dimming down to a safe gamma floor. Hardware only uses hardware for the whole 0–100% slider. Software only uses GPU gamma.", 16, 146, 740, 38, color: SystemColors.GrayText);
        _hardwareStatusLabel = AddLabel(_displayOptionsGroup, "", 16, 188, 740, 48);

        AddLabel(p, "Remembered displays", 0, 346, 300, 20, bold: true);
        _rememberedList.SetBounds(0, 368, 570, 80);
        _rememberedList.IntegralHeight = false;
        p.Controls.Add(_rememberedList);
        _forgetRememberedButton = AddButton(p, "Forget selected", 580, 368, 190, 30, ForgetRememberedButton_Click);
        AddLabel(p, "Disconnected displays keep their saved settings and preset entries so they can be restored when reconnected.", 0, 454, 760, 20, color: SystemColors.GrayText);

        AddLabel(p, "Linked display groups", 0, 482, 300, 20, bold: true);
        _groupsList.SetBounds(0, 504, 570, 84);
        _groupsList.IntegralHeight = false;
        _groupsList.SelectedIndexChanged += (_, _) => UpdateGroupButtons();
        _groupsList.DoubleClick += (_, _) => EditSelectedGroup();
        p.Controls.Add(_groupsList);
        AddButton(p, "Add group...", 580, 502, 190, 28, (_, _) => AddGroup());
        _editGroupButton = AddButton(p, "Edit group...", 580, 534, 190, 28, (_, _) => EditSelectedGroup());
        _removeGroupButton = AddButton(p, "Remove group", 580, 566, 190, 28, (_, _) => RemoveSelectedGroup());
        p.AutoScrollMinSize = new Size(790, 604);
    }

    private void RefreshDisplaysTab()
    {
        var active = _host.Displays.ActiveDisplays;
        _displayEditorLoading = true;
        try
        {
            string? previous = _selectedDisplayId;
            _displayPicker.Items.Clear();
            foreach (var runtime in active)
            {
                string hw = runtime.HardwareAvailable ? runtime.HardwareKind.ToUpperInvariant() : "software";
                _displayPicker.Items.Add(new DisplayPickItem { Id = runtime.Id, Text = $"{runtime.Label} · {hw}" + (runtime.IsPrimary ? " · Primary" : "") });
            }
            int index = active.ToList().FindIndex(d => string.Equals(d.Id, previous, StringComparison.OrdinalIgnoreCase));
            if (index < 0 && active.Count > 0) index = 0;
            _displayPicker.SelectedIndex = index;
            _selectedDisplayId = index >= 0 && index < active.Count ? active[index].Id : null;
            _adapterLabel.Text = "Connected to: " + (string.IsNullOrWhiteSpace(_host.Displays.AdapterSummary) ? "(no active display adapter detected)" : _host.Displays.AdapterSummary);
            _displayOptionsGroup.Enabled = _selectedDisplayId != null;
        }
        finally
        {
            _displayEditorLoading = false;
        }
        LoadDisplayEditor();
        RefreshRememberedList();
        RefreshGroupsList();
    }

    private void DisplayPicker_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_displayEditorLoading) return;
        if (_displayPicker.SelectedItem is DisplayPickItem item)
        {
            _selectedDisplayId = item.Id;
            LoadDisplayEditor();
        }
    }

    private DisplaySetting? GetOrCreateSelectedDisplaySetting()
    {
        if (string.IsNullOrEmpty(_selectedDisplayId)) return null;
        var setting = _draft.Displays.FirstOrDefault(d => string.Equals(d.Id, _selectedDisplayId, StringComparison.OrdinalIgnoreCase));
        if (setting == null)
        {
            setting = new DisplaySetting { Id = _selectedDisplayId, Mode = DimmingMode.SoftwareOnly, Enabled = true, Brightness = 100, Contrast = 50, Temperature = 0 };
            _draft.Displays.Add(setting);
        }
        return setting;
    }

    private void LoadDisplayEditor()
    {
        var runtime = _selectedDisplayId == null ? null : _host.Displays.GetDisplay(_selectedDisplayId);
        var setting = GetOrCreateSelectedDisplaySetting();
        if (runtime == null || setting == null)
        {
            _hardwareStatusLabel.Text = "No active display selected.";
            _displayOptionsGroup.Enabled = false;
            return;
        }
        _displayEditorLoading = true;
        try
        {
            _displayOptionsGroup.Enabled = true;
            _displayEnabledCheck.Checked = setting.Enabled;
            _hardwareCheck.Checked = setting.Mode != DimmingMode.SoftwareOnly;
            _modeCombo.SelectedIndex = setting.Mode switch
            {
                DimmingMode.HardwareOnly => 0,
                DimmingMode.HardwareSoftware => 1,
                _ => 2
            };
            _softwarePausedCheck.Checked = setting.SoftwarePaused;
        }
        finally
        {
            _displayEditorLoading = false;
        }

        string status = runtime.HardwareAvailable
            ? $"{runtime.HardwareDetail}. Hardware current: {runtime.HardwareCurrent} (range {runtime.HardwareMin}–{runtime.HardwareMax})."
            : $"{runtime.HardwareDetail}.";
        if (runtime.HardwareAvailable && runtime.DdcFailed)
        {
            status += $" Hardware control failed {runtime.HardwareFailures} time(s); software fallback is active. Use Try hardware again after checking the monitor/cable.";
        }
        if (!runtime.SoftwareAvailable)
        {
            status += " Software gamma is unavailable on this display; hardware/software control may be limited.";
        }
        if (setting.Mode != DimmingMode.SoftwareOnly && !runtime.HardwareAvailable)
        {
            status += " Your hardware preference is kept, but software dimming is used until hardware becomes available.";
        }
        var health = _host.Displays.GetHealth(runtime.Id);
        status += $"  DDC health: {health.HealthGrade} ({health.HealthScore}/100).";
        _hardwareStatusLabel.Text = status;
        UpdateDisplayEditorEnabledStates(runtime, setting);
    }

    private void UpdateDisplayEditorEnabledStates()
    {
        var runtime = _selectedDisplayId == null ? null : _host.Displays.GetDisplay(_selectedDisplayId);
        var setting = GetOrCreateSelectedDisplaySetting();
        if (runtime == null || setting == null) return;
        UpdateDisplayEditorEnabledStates(runtime, setting);
    }

    private void UpdateDisplayEditorEnabledStates(DisplayRuntime runtime, DisplaySetting setting)
    {
        _displayEnabledCheck.Enabled = true;
        _hardwareCheck.Enabled = setting.Enabled && runtime.HardwareAvailable;
        _modeCombo.Enabled = setting.Enabled && runtime.HardwareAvailable && setting.Mode != DimmingMode.SoftwareOnly;
        _softwarePausedCheck.Enabled = setting.Enabled;
        _retryHardwareButton.Enabled = runtime.HardwareAvailable && runtime.DdcFailed;
        _resumeSoftwareButton.Enabled = setting.Enabled && setting.SoftwarePaused;
    }

    private void DisplayEnabledCheck_CheckedChanged(object? sender, EventArgs e)
    {
        if (_displayEditorLoading) return;
        var setting = GetOrCreateSelectedDisplaySetting();
        if (setting == null) return;
        setting.Enabled = _displayEnabledCheck.Checked;
        UpdateDisplayEditorEnabledStates();
    }

    private void HardwareCheck_CheckedChanged(object? sender, EventArgs e)
    {
        if (_displayEditorLoading) return;
        var setting = GetOrCreateSelectedDisplaySetting();
        if (setting == null) return;
        if (_hardwareCheck.Checked)
        {
            setting.Mode = setting.Mode == DimmingMode.SoftwareOnly ? DimmingMode.HardwareSoftware : setting.Mode;
        }
        else
        {
            setting.Mode = DimmingMode.SoftwareOnly;
        }
        _displayEditorLoading = true;
        _modeCombo.SelectedIndex = setting.Mode switch
        {
            DimmingMode.HardwareOnly => 0,
            DimmingMode.HardwareSoftware => 1,
            _ => 2
        };
        _displayEditorLoading = false;
        UpdateDisplayEditorEnabledStates();
    }

    private void ModeCombo_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_displayEditorLoading) return;
        var setting = GetOrCreateSelectedDisplaySetting();
        if (setting == null) return;
        setting.Mode = _modeCombo.SelectedIndex switch
        {
            0 => DimmingMode.HardwareOnly,
            1 => DimmingMode.HardwareSoftware,
            _ => DimmingMode.SoftwareOnly
        };
        _displayEditorLoading = true;
        _hardwareCheck.Checked = setting.Mode != DimmingMode.SoftwareOnly;
        _displayEditorLoading = false;
        UpdateDisplayEditorEnabledStates();
    }

    private void SoftwarePausedCheck_CheckedChanged(object? sender, EventArgs e)
    {
        if (_displayEditorLoading) return;
        var setting = GetOrCreateSelectedDisplaySetting();
        if (setting == null) return;
        setting.SoftwarePaused = _softwarePausedCheck.Checked;
        UpdateDisplayEditorEnabledStates();
    }

    private void RetryHardwareButton_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(_selectedDisplayId)) return;
        _host.Automation.RetryHardware(_selectedDisplayId);
        LoadDisplayEditor();
    }

    private void DdcHealthButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new DdcHealthDialog(_host, _draft.General.Theme, _selectedDisplayId);
        dialog.ShowDialog(this);
        LoadDisplayEditor();
    }

    private void ResumeSoftwareButton_Click(object? sender, EventArgs e)
    {
        var setting = GetOrCreateSelectedDisplaySetting();
        if (setting == null) return;
        setting.SoftwarePaused = false;
        _displayEditorLoading = true;
        _softwarePausedCheck.Checked = false;
        _displayEditorLoading = false;
        UpdateDisplayEditorEnabledStates();
    }

    private void RefreshRememberedList()
    {
        var activeIds = _host.Displays.ActiveDisplays.Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _rememberedList.Items.Clear();
        foreach (var setting in _draft.Displays.Where(d => !activeIds.Contains(d.Id)))
        {
            string label = string.IsNullOrWhiteSpace(setting.Label) ? setting.Id : setting.Label;
            string seen = setting.LastSeenUtc.HasValue ? $" · last seen {setting.LastSeenUtc.Value.ToLocalTime():yyyy-MM-dd HH:mm}" : "";
            _rememberedList.Items.Add(new RememberedItem { Setting = setting, Text = label + seen });
        }
        _forgetRememberedButton.Enabled = _rememberedList.Items.Count > 0;
    }

    private void ForgetRememberedButton_Click(object? sender, EventArgs e)
    {
        if (_rememberedList.SelectedItem is not RememberedItem item) return;
        _draft.Displays.Remove(item.Setting);
        RefreshRememberedList();
    }

    private void RefreshGroupsList()
    {
        string? selectedId = (_groupsList.SelectedItem as GroupItem)?.Group.Id;
        _groupsList.Items.Clear();
        foreach (var group in _draft.LinkedGroups)
        {
            var labels = group.DisplayIds.Select(id => _draft.Displays.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase))?.Label ?? id);
            _groupsList.Items.Add(new GroupItem { Group = group, Text = $"{group.Name} — {string.Join(", ", labels)}" });
            if (group.Id == selectedId) _groupsList.SelectedIndex = _groupsList.Items.Count - 1;
        }
        UpdateGroupButtons();
    }

    private void UpdateGroupButtons()
    {
        bool selected = _groupsList.SelectedItem is GroupItem;
        _editGroupButton.Enabled = selected;
        _removeGroupButton.Enabled = selected;
    }

    private void AddGroup()
    {
        using var dialog = new GroupDialog(null, _draft, _host.Displays.ActiveDisplays);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _draft.LinkedGroups.Add(dialog.Result);
            RefreshGroupsList();
            _groupsList.SelectedIndex = _groupsList.Items.Count - 1;
        }
    }

    private void EditSelectedGroup()
    {
        if (_groupsList.SelectedItem is not GroupItem item) return;
        using var dialog = new GroupDialog(item.Group, _draft, _host.Displays.ActiveDisplays);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            int index = _draft.LinkedGroups.IndexOf(item.Group);
            if (index >= 0) _draft.LinkedGroups[index] = dialog.Result;
            RefreshGroupsList();
            RefreshTriggerScopeCombo();
        }
    }

    private void RemoveSelectedGroup()
    {
        if (_groupsList.SelectedItem is not GroupItem item) return;
        string groupId = item.Group.Id;
        var answer = MessageBox.Show(this, $"Remove linked group '{item.Group.Name}'?\n\nSchedules, app rules, and hotkeys that target this group will be changed to All displays. Trigger overrides for the group will be removed.", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        _draft.LinkedGroups.Remove(item.Group);
        foreach (var schedule in _draft.Schedules.Where(s => s.TargetId == groupId)) schedule.TargetId = Scopes.All;
        foreach (var rule in _draft.AppRules.Where(r => r.TargetId == groupId)) rule.TargetId = Scopes.All;
        foreach (var hotkey in _draft.Hotkeys.Where(h => h.TargetId == groupId)) hotkey.TargetId = Scopes.All;
        _draft.Triggers.Scopes.RemoveAll(s => s.TargetId == groupId);
        RefreshGroupsList();
        RefreshSchedulesList();
        RefreshAppRulesList();
        RefreshHotkeysList();
        RefreshTriggerScopeCombo();
    }
}
