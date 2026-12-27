using MyDimmer.Core;

namespace MyDimmer.App.Dialogs;

public sealed class HotkeyDialog : Form
{
    private sealed class ActionItem
    {
        public HotkeyAction Action { get; init; }
        public string Name { get; init; } = "";
        public override string ToString() => Name;
    }

    private sealed class PresetItem
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public override string ToString() => Name;
    }

    private readonly HotkeyBinding _source;
    private readonly AppSettings _settings;
    private readonly CheckBox _enabledCheck = new();
    private readonly TextBox _shortcutBox = new();
    private readonly Button _recordButton = new();
    private readonly ComboBox _actionCombo = new();
    private readonly Label _valueLabel = new();
    private readonly NumericUpDown _valueNum = new();
    private readonly Label _valueHint = new();
    private readonly Label _targetLabel = new();
    private readonly ComboBox _targetCombo = new();
    private readonly Label _presetLabel = new();
    private readonly ComboBox _presetCombo = new();
    private readonly Label _helpLabel = new();
    private readonly Button _okButton = new();
    private readonly Button _cancelButton = new();
    private int _modifiers;
    private int _key;
    private bool _loading;

    public HotkeyBinding Result { get; private set; } = new();

    public HotkeyDialog(HotkeyBinding binding, AppSettings settings, IReadOnlyList<DisplayRuntime> activeDisplays)
    {
        _source = binding;
        _settings = settings;
        _modifiers = binding.Modifiers;
        _key = binding.Key;
        Text = "Hotkey";
        Icon = UiTheme.CreateAppIcon();
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(560, 430);

        _enabledCheck.Text = "Hotkey is on";
        _enabledCheck.AutoSize = true;
        _enabledCheck.Location = new Point(14, 14);
        _enabledCheck.Checked = binding.Enabled;

        var shortcutLabel = new Label { Text = "Key combination (click Apply after saving in Settings)", AutoSize = true, Location = new Point(14, 46) };
        _shortcutBox.SetBounds(14, 68, 410, 28);
        _shortcutBox.ReadOnly = true;
        _shortcutBox.Text = HotkeyManager.FormatGesture(_modifiers, _key);
        _recordButton.Text = "Record...";
        _recordButton.SetBounds(430, 67, 116, 30);
        _recordButton.Click += (_, _) => Record();

        var actionLabel = new Label { Text = "Action", AutoSize = true, Location = new Point(14, 112) };
        _actionCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _actionCombo.SetBounds(14, 134, 250, 28);
        var valueTitle = new Label { Text = "Value", AutoSize = true, Location = new Point(278, 112) };
        _valueNum.SetBounds(278, 134, 90, 28);
        _valueNum.Minimum = -100;
        _valueNum.Maximum = 100;
        _valueHint.AutoSize = true;
        _valueHint.Location = new Point(376, 138);
        _valueHint.ForeColor = SystemColors.GrayText;

        _targetLabel.Text = "Target";
        _targetLabel.AutoSize = true;
        _targetLabel.Location = new Point(14, 174);
        _targetCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _targetCombo.SetBounds(14, 196, 532, 28);
        ScopeHelper.Populate(_targetCombo, ScopeHelper.Build(settings, activeDisplays, true, binding.TargetId), binding.TargetId);

        _presetLabel.Text = "Saved preset";
        _presetLabel.AutoSize = true;
        _presetLabel.Location = new Point(14, 174);
        _presetCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _presetCombo.SetBounds(14, 196, 532, 28);

        _helpLabel.AutoSize = false;
        _helpLabel.SetBounds(14, 238, 532, 92);
        _helpLabel.ForeColor = SystemColors.GrayText;

        _okButton.Text = "OK";
        _okButton.SetBounds(350, 382, 90, 34);
        _okButton.Click += (_, _) => Confirm();
        _cancelButton.Text = "Cancel";
        _cancelButton.SetBounds(446, 382, 90, 34);
        _cancelButton.DialogResult = DialogResult.Cancel;

        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            _actionCombo.Items.Add(new ActionItem { Action = action, Name = HotkeyManager.ActionLabel(action) });
        }
        _presetCombo.Items.Clear();
        foreach (var preset in settings.Presets)
        {
            _presetCombo.Items.Add(new PresetItem { Id = preset.Id, Name = preset.Name });
        }
        if (_presetCombo.Items.Count == 0)
        {
            _presetCombo.Items.Add(new PresetItem { Id = "", Name = "(No presets saved yet)" });
        }

        _actionCombo.SelectedIndexChanged += (_, _) => OnActionChanged();
        Controls.AddRange(new Control[]
        {
            _enabledCheck, shortcutLabel, _shortcutBox, _recordButton,
            actionLabel, _actionCombo, valueTitle, _valueNum, _valueHint,
            _targetLabel, _targetCombo, _presetLabel, _presetCombo, _helpLabel,
            _okButton, _cancelButton
        });
        AcceptButton = _okButton;
        CancelButton = _cancelButton;

        _loading = true;
        int actionIndex = 0;
        int i = 0;
        foreach (ActionItem item in _actionCombo.Items)
        {
            if (item.Action == binding.Action) actionIndex = i;
            i++;
        }
        _actionCombo.SelectedIndex = actionIndex;
        _valueNum.Value = Math.Clamp(binding.Value, (int)_valueNum.Minimum, (int)_valueNum.Maximum);
        if (!string.IsNullOrEmpty(binding.PresetId))
        {
            for (int p = 0; p < _presetCombo.Items.Count; p++)
            {
                if (_presetCombo.Items[p] is PresetItem pi && pi.Id == binding.PresetId)
                {
                    _presetCombo.SelectedIndex = p;
                    break;
                }
            }
        }
        if (_presetCombo.SelectedIndex < 0 && _presetCombo.Items.Count > 0) _presetCombo.SelectedIndex = 0;
        _loading = false;
        ConfigureForAction(binding.Action, setDefault: false);
        UiTheme.Apply(this, settings.General.Theme);
    }

    private void Record()
    {
        using var dialog = new KeyCaptureDialog(_settings.General.Theme);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _modifiers = dialog.CapturedModifiers;
            _key = dialog.CapturedKey;
            _shortcutBox.Text = HotkeyManager.FormatGesture(_modifiers, _key);
        }
    }

    private void OnActionChanged()
    {
        if (_loading) return;
        if (_actionCombo.SelectedItem is ActionItem item)
        {
            ConfigureForAction(item.Action, setDefault: true);
        }
    }

    private void ConfigureForAction(HotkeyAction action, bool setDefault)
    {
        bool needsTarget = HotkeyManager.NeedsTarget(action);
        bool needsPreset = action == HotkeyAction.ApplyPreset;
        _targetLabel.Visible = _targetCombo.Visible = needsTarget;
        _presetLabel.Visible = _presetCombo.Visible = needsPreset;

        _valueNum.Enabled = HotkeyManager.IsValueAction(action);
        if (HotkeyManager.IsValueAction(action))
        {
            (_valueNum.Minimum, _valueNum.Maximum) = action switch
            {
                HotkeyAction.BrightnessUp or HotkeyAction.BrightnessDown or HotkeyAction.ContrastUp or HotkeyAction.ContrastDown => (1, 100),
                HotkeyAction.SetBrightness or HotkeyAction.SetContrast => (0, 100),
                HotkeyAction.Warmer or HotkeyAction.Cooler or HotkeyAction.SetTemperature => (-100, 100),
                _ => (0, 100)
            };
            if (setDefault)
            {
                _valueNum.Value = Math.Clamp(HotkeyManager.DefaultValue(action), (int)_valueNum.Minimum, (int)_valueNum.Maximum);
            }
            else
            {
                _valueNum.Value = Math.Clamp(_valueNum.Value, (int)_valueNum.Minimum, (int)_valueNum.Maximum);
            }
        }
        else
        {
            _valueNum.Minimum = 0;
            _valueNum.Maximum = 0;
            _valueNum.Value = 0;
        }
        _valueHint.Text = HotkeyManager.ValueHint(action);
        _helpLabel.Text = action switch
        {
            HotkeyAction.ApplyPreset => "Recalls the preset's saved displays and included controls. Applying a preset manually pauses automation for the controls it changes on those displays.",
            HotkeyAction.BrightnessUp or HotkeyAction.BrightnessDown or HotkeyAction.ContrastUp or HotkeyAction.ContrastDown => "Repeats while the keys are held. Each press pauses automation for that control on the target displays.",
            HotkeyAction.SetBrightness or HotkeyAction.SetContrast or HotkeyAction.SetTemperature or HotkeyAction.Warmer or HotkeyAction.Cooler => "Runs once per press. Pauses automation for that control on the target displays. Temperature uses -100 (warm) to 100 (cool), with 0 neutral.",
            HotkeyAction.ResetLevels => "Resets the target displays to 100% brightness, 50% contrast, and Neutral temperature, and pauses their automation.",
            HotkeyAction.ResumeAutomation => "Clears manual pauses on the target displays so schedules, app rules, and triggers take over again.",
            HotkeyAction.ShowHideWindow => "Toggles the MyDimmer main window. Works regardless of the display selector.",
            HotkeyAction.CycleDisplays => "Opens MyDimmer and moves to the next display, linked group, or All displays.",
            _ => ""
        };
    }

    private void Confirm()
    {
        if (_key <= 0)
        {
            MessageBox.Show(this, "Record a key combination first.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (_actionCombo.SelectedItem is not ActionItem actionItem) return;
        string? presetId = null;
        if (actionItem.Action == HotkeyAction.ApplyPreset)
        {
            presetId = (_presetCombo.SelectedItem as PresetItem)?.Id;
        }
        var candidate = new HotkeyBinding
        {
            Id = _source.Id,
            Enabled = _enabledCheck.Checked,
            Modifiers = _modifiers,
            Key = _key,
            Action = actionItem.Action,
            TargetId = ScopeHelper.SelectedId(_targetCombo) ?? Scopes.All,
            Value = HotkeyManager.IsValueAction(actionItem.Action) ? (int)_valueNum.Value : 0,
            PresetId = presetId
        };
        var validation = HotkeyManager.Validate(candidate, _settings);
        if (!validation.IsValid)
        {
            MessageBox.Show(this, validation.Error, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Result = candidate;
        DialogResult = DialogResult.OK;
        Close();
    }
}
