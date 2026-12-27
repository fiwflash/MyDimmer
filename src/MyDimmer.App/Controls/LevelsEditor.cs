using MyDimmer.Core;

namespace MyDimmer.App.Controls;

public sealed class LevelsEditor : UserControl
{
    private sealed class ModeItem
    {
        public string Text { get; init; } = "";
        public bool IsPreset { get; init; }
        public string? PresetId { get; init; }
        public override string ToString() => Text;
    }

    private readonly ComboBox _modeCombo = new();
    private readonly CheckBox _brightnessCheck = new();
    private readonly NumericUpDown _brightnessNum = new();
    private readonly CheckBox _contrastCheck = new();
    private readonly NumericUpDown _contrastNum = new();
    private readonly CheckBox _tempCheck = new();
    private readonly NumericUpDown _tempNum = new();
    private readonly Label _tempLabel = new();
    private readonly AppSettings _settings;

    public LevelsEditor(AppSettings settings)
    {
        _settings = settings;
        AutoScaleMode = AutoScaleMode.None;
        Height = 178;
        Width = 430;
        Font = new Font("Segoe UI", 9f);

        var group = new GroupBox { Text = "Levels", Dock = DockStyle.Fill };
        Controls.Add(group);

        var modeLabel = new Label { Text = "Mode", AutoSize = true, Location = new Point(12, 26) };
        _modeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _modeCombo.SetBounds(60, 22, 355, 26);
        _modeCombo.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _modeCombo.SelectedIndexChanged += (_, _) => UpdateEnabledState();

        _brightnessCheck.Text = "Brightness";
        _brightnessCheck.AutoSize = true;
        _brightnessCheck.Location = new Point(14, 60);
        _brightnessNum.SetBounds(130, 56, 70, 26);
        _brightnessNum.Minimum = 0;
        _brightnessNum.Maximum = 100;
        _brightnessNum.Value = 50;
        var percent1 = new Label { Text = "%", AutoSize = true, Location = new Point(205, 60) };
        _brightnessCheck.CheckedChanged += (_, _) => UpdateEnabledState();

        _contrastCheck.Text = "Contrast";
        _contrastCheck.AutoSize = true;
        _contrastCheck.Location = new Point(14, 92);
        _contrastNum.SetBounds(130, 88, 70, 26);
        _contrastNum.Minimum = 0;
        _contrastNum.Maximum = 100;
        _contrastNum.Value = 50;
        var percent2 = new Label { Text = "%", AutoSize = true, Location = new Point(205, 92) };
        _contrastCheck.CheckedChanged += (_, _) => UpdateEnabledState();

        _tempCheck.Text = "Temperature";
        _tempCheck.AutoSize = true;
        _tempCheck.Location = new Point(14, 124);
        _tempNum.SetBounds(130, 120, 70, 26);
        _tempNum.Minimum = -100;
        _tempNum.Maximum = 100;
        _tempNum.Value = 0;
        _tempNum.ValueChanged += (_, _) => UpdateTemperatureLabel();
        _tempLabel.AutoSize = true;
        _tempLabel.Location = new Point(208, 124);
        _tempCheck.CheckedChanged += (_, _) => UpdateEnabledState();

        group.Controls.AddRange(new Control[]
        {
            modeLabel, _modeCombo,
            _brightnessCheck, _brightnessNum, percent1,
            _contrastCheck, _contrastNum, percent2,
            _tempCheck, _tempNum, _tempLabel
        });
    }

    private void PopulateModes()
    {
        _modeCombo.Items.Clear();
        _modeCombo.Items.Add(new ModeItem { Text = "Custom levels", IsPreset = false });
        foreach (var preset in _settings.Presets)
        {
            _modeCombo.Items.Add(new ModeItem { Text = "Saved preset: " + preset.Name, IsPreset = true, PresetId = preset.Id });
        }
    }

    public void LoadLevels(LevelsData levels)
    {
        PopulateModes();
        _brightnessCheck.Checked = levels.IncludeBrightness;
        _brightnessNum.Value = Math.Clamp(levels.Brightness, 0, 100);
        _contrastCheck.Checked = levels.IncludeContrast;
        _contrastNum.Value = Math.Clamp(levels.Contrast, 0, 100);
        _tempCheck.Checked = levels.IncludeTemperature;
        _tempNum.Value = TemperatureMath.ClampNative(levels.Temperature);
        int index = 0;
        if (levels.UsePreset)
        {
            for (int i = 1; i < _modeCombo.Items.Count; i++)
            {
                if (_modeCombo.Items[i] is ModeItem m && m.PresetId == levels.PresetId)
                {
                    index = i;
                    break;
                }
            }
        }
        _modeCombo.SelectedIndex = index;
        UpdateTemperatureLabel();
        UpdateEnabledState();
    }

    public void SaveLevels(LevelsData levels)
    {
        var mode = _modeCombo.SelectedItem as ModeItem;
        levels.UsePreset = mode?.IsPreset == true;
        levels.PresetId = levels.UsePreset ? mode?.PresetId : null;
        levels.IncludeBrightness = _brightnessCheck.Checked;
        levels.Brightness = (int)_brightnessNum.Value;
        levels.IncludeContrast = _contrastCheck.Checked;
        levels.Contrast = (int)_contrastNum.Value;
        levels.IncludeTemperature = _tempCheck.Checked;
        levels.Temperature = (int)_tempNum.Value;
    }

    public bool ValidateLevels(out string? error)
    {
        error = null;
        var mode = _modeCombo.SelectedItem as ModeItem;
        if (mode?.IsPreset == true)
        {
            if (string.IsNullOrWhiteSpace(mode.PresetId) || !_settings.Presets.Any(p => p.Id == mode.PresetId))
            {
                error = "Choose an existing saved preset.";
                return false;
            }
            return true;
        }
        if (!_brightnessCheck.Checked && !_contrastCheck.Checked && !_tempCheck.Checked)
        {
            error = "Select at least one level (Brightness, Contrast, or Temperature) or choose a saved preset.";
            return false;
        }
        return true;
    }

    public void RefreshPresets(LevelsData current)
    {
        LoadLevels(current);
    }

    private void UpdateTemperatureLabel()
    {
        _tempLabel.Text = TemperatureMath.Label((int)_tempNum.Value);
    }

    private void UpdateEnabledState()
    {
        bool custom = (_modeCombo.SelectedItem as ModeItem)?.IsPreset != true;
        _brightnessCheck.Enabled = custom;
        _contrastCheck.Enabled = custom;
        _tempCheck.Enabled = custom;
        _brightnessNum.Enabled = custom && _brightnessCheck.Checked;
        _contrastNum.Enabled = custom && _contrastCheck.Checked;
        _tempNum.Enabled = custom && _tempCheck.Checked;
        _tempLabel.Enabled = custom && _tempCheck.Checked;
    }
}
