using MyDimmer.Core;

namespace MyDimmer.App.Dialogs;

public sealed class PresetEditorDialog : Form
{
    private sealed class Entry
    {
        public PresetDisplay Data { get; init; } = null!;
        public string Label { get; init; } = "";
        public override string ToString()
        {
            if (!Data.Included) return $"{Label} · not included";
            var parts = new List<string>();
            if (Data.IncludeBrightness) parts.Add($"Brightness {Data.Brightness}%");
            if (Data.IncludeContrast) parts.Add($"Contrast {Data.Contrast}%");
            if (Data.IncludeTemperature) parts.Add($"Temperature {TemperatureMath.Label(Data.Temperature)}");
            if (Data.Hdr == HdrMode.On) parts.Add("HDR On");
            else if (Data.Hdr == HdrMode.Off) parts.Add("HDR Off");
            return $"{Label} · {(parts.Count == 0 ? "no controls selected" : string.Join(", ", parts))}";
        }
    }

    private readonly Preset _source;
    private readonly AppSettings _settings;
    private readonly bool _isNew;
    private readonly List<Entry> _entries = new();
    private readonly TextBox _nameBox = new();
    private readonly TextBox _descriptionBox = new();
    private readonly ListBox _displayList = new();
    private readonly GroupBox _editorGroup = new();
    private readonly CheckBox _includedCheck = new();
    private readonly CheckBox _brightnessCheck = new();
    private readonly NumericUpDown _brightnessNum = new();
    private readonly CheckBox _contrastCheck = new();
    private readonly NumericUpDown _contrastNum = new();
    private readonly CheckBox _tempCheck = new();
    private readonly NumericUpDown _tempNum = new();
    private readonly Label _tempLabel = new();
    private readonly Label _hdrLabel = new();
    private readonly ComboBox _hdrCombo = new();
    private readonly Button _okButton = new();
    private readonly Button _cancelButton = new();
    private bool _loading;
    private int _currentIndex = -1;

    public Preset Result { get; private set; } = new();

    public PresetEditorDialog(Preset preset, AppSettings settings, IReadOnlyList<DisplayRuntime> activeDisplays, bool isNew)
    {
        _source = preset;
        _settings = settings;
        _isNew = isNew;
        Text = isNew && string.IsNullOrEmpty(preset.Name) && preset.Displays.Count > 0
            ? "Save current as preset"
            : (preset.BuiltIn ? "Edit built-in preset" : "Preset");
        Icon = UiTheme.CreateAppIcon();
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(600, 612);

        var nameLabel = new Label { Text = "Name", AutoSize = true, Location = new Point(14, 14) };
        _nameBox.SetBounds(14, 36, 570, 28);
        _nameBox.Text = preset.Name;
        _nameBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _nameBox.PlaceholderText = "e.g. Evening, Work, Movie night";

        var descriptionLabel = new Label { Text = "Description", AutoSize = true, Location = new Point(14, 74) };
        _descriptionBox.SetBounds(14, 96, 570, 28);
        _descriptionBox.Text = preset.Description ?? "";
        _descriptionBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _descriptionBox.PlaceholderText = "Short note shown on preset cards (optional)";

        var listLabel = new Label { Text = "Display settings — select a display to edit what this preset saves", AutoSize = true, Location = new Point(14, 134) };
        _displayList.SetBounds(14, 156, 570, 100);
        _displayList.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _displayList.IntegralHeight = false;
        _displayList.SelectedIndexChanged += DisplayList_SelectedIndexChanged;

        _editorGroup.Text = "Selected display";
        _editorGroup.SetBounds(14, 268, 570, 282);
        _editorGroup.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _includedCheck.Text = "Included in this preset";
        _includedCheck.AutoSize = true;
        _includedCheck.Location = new Point(16, 28);
        _includedCheck.CheckedChanged += (_, _) => OnEditorChanged();

        _brightnessCheck.Text = "Brightness";
        _brightnessCheck.AutoSize = true;
        _brightnessCheck.Location = new Point(16, 66);
        _brightnessCheck.CheckedChanged += (_, _) => OnEditorChanged();
        _brightnessNum.SetBounds(150, 62, 80, 26);
        _brightnessNum.Minimum = 0;
        _brightnessNum.Maximum = 100;
        _brightnessNum.ValueChanged += (_, _) => OnEditorChanged();
        var percent1 = new Label { Text = "%", AutoSize = true, Location = new Point(236, 66) };

        _contrastCheck.Text = "Contrast";
        _contrastCheck.AutoSize = true;
        _contrastCheck.Location = new Point(16, 104);
        _contrastCheck.CheckedChanged += (_, _) => OnEditorChanged();
        _contrastNum.SetBounds(150, 100, 80, 26);
        _contrastNum.Minimum = 0;
        _contrastNum.Maximum = 100;
        _contrastNum.ValueChanged += (_, _) => OnEditorChanged();
        var percent2 = new Label { Text = "%", AutoSize = true, Location = new Point(236, 104) };

        _tempCheck.Text = "Temperature";
        _tempCheck.AutoSize = true;
        _tempCheck.Location = new Point(16, 142);
        _tempCheck.CheckedChanged += (_, _) => OnEditorChanged();
        _tempNum.SetBounds(150, 138, 80, 26);
        _tempNum.Minimum = -100;
        _tempNum.Maximum = 100;
        _tempNum.ValueChanged += (_, _) => OnEditorChanged();
        _tempLabel.AutoSize = true;
        _tempLabel.Location = new Point(236, 142);

        _hdrLabel.Text = "HDR";
        _hdrLabel.AutoSize = true;
        _hdrLabel.Location = new Point(16, 182);
        _hdrCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _hdrCombo.SetBounds(150, 178, 160, 26);
        _hdrCombo.Items.AddRange(new object[] { "No change", "On", "Off" });
        _hdrCombo.SelectedIndexChanged += (_, _) => OnEditorChanged();

        var hint = new Label
        {
            Text = "HDR changes Windows HDR for this display when the preset is applied.\nUnchecked controls are left unchanged. Unlimited presets — no Pro restrictions.",
            AutoSize = true,
            Location = new Point(16, 224),
            ForeColor = SystemColors.GrayText
        };

        _editorGroup.Controls.AddRange(new Control[]
        {
            _includedCheck,
            _brightnessCheck, _brightnessNum, percent1,
            _contrastCheck, _contrastNum, percent2,
            _tempCheck, _tempNum, _tempLabel,
            _hdrLabel, _hdrCombo,
            hint
        });

        _okButton.Text = "OK";
        _okButton.SetBounds(398, 564, 90, 34);
        _okButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _okButton.Click += (_, _) => Confirm();
        _cancelButton.Text = "Cancel";
        _cancelButton.SetBounds(494, 564, 90, 34);
        _cancelButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _cancelButton.DialogResult = DialogResult.Cancel;

        Controls.AddRange(new Control[] { nameLabel, _nameBox, descriptionLabel, _descriptionBox, listLabel, _displayList, _editorGroup, _okButton, _cancelButton });
        AcceptButton = _okButton;
        CancelButton = _cancelButton;

        BuildEntries(activeDisplays);
        UiTheme.Apply(this, settings.General.Theme);
        RefreshList();
        _currentIndex = _entries.Count > 0 ? Math.Clamp(_displayList.SelectedIndex, 0, _entries.Count - 1) : -1;
        LoadControlsFromCurrent();
    }

    private void BuildEntries(IReadOnlyList<DisplayRuntime> activeDisplays)
    {
        var activeById = activeDisplays.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var pd in _source.Displays)
        {
            string label = activeById.TryGetValue(pd.DisplayId, out var runtime)
                ? runtime.Label
                : (_settings.Displays.FirstOrDefault(d => d.Id == pd.DisplayId)?.Label ?? pd.DisplayId) + " (not connected)";
            _entries.Add(new Entry { Data = ClonePresetDisplay(pd), Label = label });
        }
        if (_entries.Count == 0)
        {
            foreach (var runtime in activeDisplays)
            {
                _entries.Add(new Entry
                {
                    Label = runtime.Label,
                    Data = new PresetDisplay
                    {
                        DisplayId = runtime.Id,
                        Included = true,
                        IncludeBrightness = true,
                        Brightness = runtime.Setting.Brightness,
                        IncludeContrast = false,
                        Contrast = runtime.Setting.Contrast,
                        IncludeTemperature = false,
                        Temperature = runtime.Setting.Temperature
                    }
                });
            }
        }
        if (_entries.Count == 0)
        {
            _entries.Add(new Entry
            {
                Label = "No active displays",
                Data = new PresetDisplay { DisplayId = "", Included = false }
            });
        }
    }

    private static PresetDisplay ClonePresetDisplay(PresetDisplay pd) => new()
    {
        DisplayId = pd.DisplayId,
        Included = pd.Included,
        IncludeBrightness = pd.IncludeBrightness,
        Brightness = pd.Brightness,
        IncludeContrast = pd.IncludeContrast,
        Contrast = pd.Contrast,
        IncludeTemperature = pd.IncludeTemperature,
        Temperature = pd.Temperature,
        Hdr = pd.Hdr
    };

    private void RefreshList()
    {
        _loading = true;
        int selected = _currentIndex;
        _displayList.Items.Clear();
        foreach (var entry in _entries) _displayList.Items.Add(entry);
        if (_entries.Count > 0)
        {
            _displayList.SelectedIndex = Math.Clamp(selected < 0 ? 0 : selected, 0, _entries.Count - 1);
        }
        _loading = false;
    }

    private void RefreshCurrentListItem()
    {
        if (_currentIndex < 0 || _currentIndex >= _entries.Count) return;
        _loading = true;
        int selected = _currentIndex;
        _displayList.Items[selected] = _entries[selected];
        _displayList.SelectedIndex = selected;
        _loading = false;
    }

    private void DisplayList_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_loading) return;
        int next = _displayList.SelectedIndex;
        if (next == _currentIndex) return;
        LoadCurrentFromControls();
        _currentIndex = next;
        LoadControlsFromCurrent();
    }

    private void OnEditorChanged()
    {
        if (_loading || _currentIndex < 0) return;
        _tempLabel.Text = TemperatureMath.Label((int)_tempNum.Value);
        LoadCurrentFromControls();
        RefreshCurrentListItem();
        UpdateEditorEnabled();
    }

    private void LoadControlsFromCurrent()
    {
        _loading = true;
        try
        {
            if (_currentIndex < 0 || _currentIndex >= _entries.Count)
            {
                _editorGroup.Enabled = false;
                return;
            }
            _editorGroup.Enabled = true;
            var data = _entries[_currentIndex].Data;
            _includedCheck.Checked = data.Included;
            _brightnessCheck.Checked = data.IncludeBrightness;
            _brightnessNum.Value = Math.Clamp(data.Brightness, 0, 100);
            _contrastCheck.Checked = data.IncludeContrast;
            _contrastNum.Value = Math.Clamp(data.Contrast, 0, 100);
            _tempCheck.Checked = data.IncludeTemperature;
            _tempNum.Value = TemperatureMath.ClampNative(data.Temperature);
            _tempLabel.Text = TemperatureMath.Label((int)_tempNum.Value);
            _hdrCombo.SelectedIndex = data.Hdr switch { HdrMode.On => 1, HdrMode.Off => 2, _ => 0 };
        }
        finally
        {
            _loading = false;
        }
        UpdateEditorEnabled();
    }

    private void LoadCurrentFromControls()
    {
        if (_currentIndex < 0 || _currentIndex >= _entries.Count) return;
        var data = _entries[_currentIndex].Data;
        data.Included = _includedCheck.Checked;
        data.IncludeBrightness = _brightnessCheck.Checked;
        data.Brightness = (int)_brightnessNum.Value;
        data.IncludeContrast = _contrastCheck.Checked;
        data.Contrast = (int)_contrastNum.Value;
        data.IncludeTemperature = _tempCheck.Checked;
        data.Temperature = (int)_tempNum.Value;
        data.Hdr = _hdrCombo.SelectedIndex switch { 1 => HdrMode.On, 2 => HdrMode.Off, _ => HdrMode.NoChange };
    }

    private void UpdateEditorEnabled()
    {
        bool included = _currentIndex >= 0 && _includedCheck.Checked;
        _brightnessCheck.Enabled = included;
        _contrastCheck.Enabled = included;
        _tempCheck.Enabled = included;
        _brightnessNum.Enabled = included && _brightnessCheck.Checked;
        _contrastNum.Enabled = included && _contrastCheck.Checked;
        _tempNum.Enabled = included && _tempCheck.Checked;
        _hdrLabel.Enabled = included;
        _hdrCombo.Enabled = included;
    }

    private void Confirm()
    {
        LoadCurrentFromControls();
        string name = _nameBox.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show(this, "Enter a name for the preset.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _nameBox.Focus();
            return;
        }
        if (_settings.Presets.Any(p => !string.Equals(p.Id, _source.Id, StringComparison.OrdinalIgnoreCase) && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "A preset with that name already exists.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _nameBox.Focus();
            return;
        }
        var includedEntries = _entries.Where(e => e.Data.Included && !string.IsNullOrWhiteSpace(e.Data.DisplayId)).ToList();
        if (includedEntries.Count == 0)
        {
            MessageBox.Show(this, "Include at least one display in the preset.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!includedEntries.Any(e => e.Data.IncludeBrightness || e.Data.IncludeContrast || e.Data.IncludeTemperature || e.Data.Hdr != HdrMode.NoChange))
        {
            MessageBox.Show(this, "Include at least one control (Brightness, Contrast, Temperature, or HDR) for an included display.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Result = new Preset
        {
            Id = _source.Id,
            Name = name,
            Description = _descriptionBox.Text.Trim(),
            BuiltIn = _source.BuiltIn,
            Icon = _source.Icon,
            Displays = _entries.Select(e => ClonePresetDisplay(e.Data)).ToList()
        };
        DialogResult = DialogResult.OK;
        Close();
    }
}
