using MyDimmer.App.Controls;
using MyDimmer.App.Dialogs;
using MyDimmer.Core;

namespace MyDimmer.App;

public sealed class MainForm : Form
{
    private sealed class TargetItem
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public override string ToString() => Name;
    }

    private const int FormWidth = 460;
    private const int SideMargin = 18;
    private const int ContentWidth = FormWidth - SideMargin * 2;
    private const int CardPadding = 16;

    private readonly AppHost _host;
    private readonly Label _titleLabel = new();
    private readonly Label _subtitleLabel = new();
    private readonly PillButton _settingsButton = new();
    private readonly CardPanel _displayCard = new();
    private readonly Label _displayHeaderLabel = new();
    private readonly ModernDropdown _displaySelector = new();
    private readonly StatusChip _hdrChip = new();
    private readonly CardPanel _presetCard = new();
    private readonly Label _presetHeaderLabel = new();
    private readonly PillButton _saveCurrentButton = new();
    private readonly FlowLayoutPanel _presetFlow = new();
    private readonly CardPanel _adjustCard = new();
    private readonly Label _brightnessLabel = new();
    private readonly Label _brightnessValueLabel = new();
    private readonly ModernSlider _brightnessSlider = new();
    private readonly Label _contrastLabel = new();
    private readonly Label _contrastValueLabel = new();
    private readonly ModernSlider _contrastSlider = new();
    private readonly Label _tempLabel = new();
    private readonly Label _tempValueLabel = new();
    private readonly ModernSlider _tempSlider = new();
    private readonly Label _statusLabel = new();
    private readonly PillButton _resumeButton = new();
    private readonly PillButton _resetButton = new();
    private readonly Label _autoSaveLabel = new();
    private readonly ToolTip _toolTip = new();

    private bool _updating;
    private bool _dragBrightness;
    private bool _dragContrast;
    private bool _dragTemp;
    private bool _autoHideArmed;

    public string SelectedTargetId => (_displaySelector.SelectedItem as TargetItem)?.Id ?? Scopes.All;

    public MainForm(AppHost host)
    {
        _host = host;
        Text = AppInfo.Name;
        Icon = UiTheme.CreateAppIcon();
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Color.FromArgb(243, 244, 247);
        DoubleBuffered = true;
        ClientSize = new Size(FormWidth, 620);

        _titleLabel.Text = AppInfo.Name;
        _titleLabel.Font = new Font("Segoe UI", 15f, FontStyle.Bold);
        _titleLabel.AutoSize = false;
        _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _subtitleLabel.Text = "Eye-friendly presets and instant control";
        _subtitleLabel.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular);
        _subtitleLabel.AutoSize = false;
        _subtitleLabel.TextAlign = ContentAlignment.MiddleLeft;

        _settingsButton.Text = "Settings";
        _settingsButton.Variant = ButtonVariant.Secondary;
        _settingsButton.Click += (_, _) => _host.OpenSettings();

        _displayCard.CornerRadius = 16;
        _displayHeaderLabel.Text = "DISPLAY";
        _displayHeaderLabel.Font = new Font("Segoe UI", 7.75f, FontStyle.Bold);
        _displayHeaderLabel.AutoSize = false;
        _displayHeaderLabel.TextAlign = ContentAlignment.MiddleLeft;
        _displaySelector.SelectedIndexChanged += DisplaySelector_SelectedIndexChanged;
        _hdrChip.Text = "HDR —";
        _hdrChip.Tone = ChipTone.Neutral;
        _hdrChip.Size = new Size(94, 30);
        _displayCard.Controls.AddRange(new Control[] { _displayHeaderLabel, _displaySelector, _hdrChip });

        _presetCard.CornerRadius = 16;
        _presetHeaderLabel.Text = "PRESETS";
        _presetHeaderLabel.Font = new Font("Segoe UI", 7.75f, FontStyle.Bold);
        _presetHeaderLabel.AutoSize = false;
        _presetHeaderLabel.TextAlign = ContentAlignment.MiddleLeft;
        _saveCurrentButton.Text = "Save current";
        _saveCurrentButton.Variant = ButtonVariant.Ghost;
        _saveCurrentButton.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        _saveCurrentButton.Click += (_, _) => SaveCurrentAsPreset();
        _presetFlow.FlowDirection = FlowDirection.TopDown;
        _presetFlow.WrapContents = false;
        _presetFlow.AutoScroll = false;
        _presetFlow.Margin = new Padding(0);
        _presetFlow.Padding = new Padding(0);
        _presetFlow.TabStop = false;
        _presetCard.Controls.AddRange(new Control[] { _presetHeaderLabel, _saveCurrentButton, _presetFlow });

        _adjustCard.CornerRadius = 16;
        ConfigureSliderRow(_brightnessLabel, _brightnessValueLabel, _brightnessSlider, 0, 100, 100, false);
        ConfigureSliderRow(_contrastLabel, _contrastValueLabel, _contrastSlider, 0, 100, 50, false);
        ConfigureSliderRow(_tempLabel, _tempValueLabel, _tempSlider, -100, 100, 0, true);
        _brightnessSlider.ValueChanged += (_, _) => { if (!_updating) ApplySliderBrightness(); };
        _contrastSlider.ValueChanged += (_, _) => { if (!_updating) ApplySliderContrast(); };
        _tempSlider.ValueChanged += (_, _) => { if (!_updating) ApplySliderTemperature(); };
        _brightnessSlider.DragStarted += (_, _) => _dragBrightness = true;
        _brightnessSlider.DragEnded += (_, _) => { _dragBrightness = false; UpdateFromState(true); };
        _contrastSlider.DragStarted += (_, _) => _dragContrast = true;
        _contrastSlider.DragEnded += (_, _) => { _dragContrast = false; UpdateFromState(true); };
        _tempSlider.DragStarted += (_, _) => _dragTemp = true;
        _tempSlider.DragEnded += (_, _) => { _dragTemp = false; UpdateFromState(true); };
        _adjustCard.Controls.AddRange(new Control[]
        {
            _brightnessLabel, _brightnessValueLabel, _brightnessSlider,
            _contrastLabel, _contrastValueLabel, _contrastSlider,
            _tempLabel, _tempValueLabel, _tempSlider
        });

        _statusLabel.AutoEllipsis = true;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular);
        _resumeButton.Text = "Resume";
        _resumeButton.Variant = ButtonVariant.Secondary;
        _resumeButton.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        _resumeButton.Visible = false;
        _resumeButton.Click += (_, _) => _host.ResumeAutomation(SelectedTargetId);

        _resetButton.Text = "Reset levels";
        _resetButton.Variant = ButtonVariant.Secondary;
        _resetButton.Click += (_, _) => _host.ManualReset(SelectedTargetId);
        _autoSaveLabel.Text = "Changes save automatically";
        _autoSaveLabel.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular);
        _autoSaveLabel.AutoSize = false;
        _autoSaveLabel.TextAlign = ContentAlignment.MiddleRight;

        Controls.AddRange(new Control[]
        {
            _titleLabel, _subtitleLabel, _settingsButton,
            _displayCard, _presetCard, _adjustCard,
            _statusLabel, _resumeButton, _resetButton, _autoSaveLabel
        });

        _host.UiStateChanged += OnHostStateChanged;
        Deactivate += (_, _) =>
        {
            if (_autoHideArmed && _host.Settings.General.AutoHideFromTray && Visible)
            {
                _autoHideArmed = false;
                BeginInvoke(new Action(Hide));
            }
        };
        FormClosed += (_, _) => _host.UiStateChanged -= OnHostStateChanged;
    }

    private void ConfigureSliderRow(Label label, Label valueLabel, ModernSlider slider, int min, int max, int value, bool temperature)
    {
        label.Text = temperature ? "Temperature" : label == _brightnessLabel ? "Brightness" : "Contrast";
        label.Font = new Font("Segoe UI", 9.75f, FontStyle.Bold);
        label.AutoSize = false;
        label.TextAlign = ContentAlignment.MiddleLeft;
        valueLabel.AutoSize = false;
        valueLabel.Font = new Font("Segoe UI", 9.75f, FontStyle.Bold);
        valueLabel.TextAlign = ContentAlignment.MiddleRight;
        slider.Minimum = min;
        slider.Maximum = max;
        slider.Value = value;
        slider.SmallChange = 1;
        slider.WheelStep = 5;
        slider.TemperatureGradient = temperature;
        slider.ShowCenterMark = temperature;
    }

    public void ReloadTargets()
    {
        string previous = _host.Settings.LastSelectedTargetId ?? Scopes.All;
        var items = new List<TargetItem> { new() { Id = Scopes.All, Name = "All displays" } };
        foreach (var d in _host.Displays.ActiveDisplays)
        {
            items.Add(new TargetItem { Id = d.Id, Name = d.Label + (d.IsPrimary ? " · Primary" : "") });
        }
        foreach (var g in _host.Settings.LinkedGroups)
        {
            items.Add(new TargetItem { Id = g.Id, Name = "Group: " + g.Name });
        }
        _updating = true;
        _displaySelector.ClearItems();
        foreach (var item in items) _displaySelector.AddItem(item);
        int index = items.FindIndex(i => string.Equals(i.Id, previous, StringComparison.OrdinalIgnoreCase));
        _displaySelector.SelectedIndex = index >= 0 ? index : 0;
        _updating = false;
        ReloadPresets();
        UpdateFromState(true);
    }

    public void ReloadPresets()
    {
        _updating = true;
        try
        {
            foreach (Control control in _presetFlow.Controls.Cast<Control>().ToList())
            {
                _presetFlow.Controls.Remove(control);
                control.Dispose();
            }
            var presets = _host.Settings.Presets;
            if (presets.Count == 0)
            {
                var empty = new Label
                {
                    Text = "No presets yet. Tune your levels and choose Save current.",
                    Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
                    AutoSize = false,
                    Size = new Size(380, 48),
                    TextAlign = ContentAlignment.MiddleLeft,
                    Margin = new Padding(0)
                };
                _presetFlow.Controls.Add(empty);
            }
            foreach (var preset in presets)
            {
                var card = new PresetCard(preset)
                {
                    Subtitle = string.IsNullOrWhiteSpace(preset.Description) ? BuildPresetSummary(preset) : preset.Description,
                    Badge = PresetHdrBadge(preset),
                    BadgeTone = PresetHdrTone(preset),
                    Margin = new Padding(0, 0, 0, 6)
                };
                var captured = preset;
                card.Click += (_, _) => _host.ManualApplyPreset(captured);
                string tip = preset.Name + (string.IsNullOrWhiteSpace(preset.Description) ? "" : "\n" + preset.Description) + "\n" + BuildPresetSummary(preset);
                _toolTip.SetToolTip(card, tip);
                _presetFlow.Controls.Add(card);
            }
        }
        finally
        {
            _updating = false;
        }
        ApplyPaletteColors();
        LayoutDynamic();
    }

    private string BuildPresetSummary(Preset preset)
    {
        var entry = preset.Displays.FirstOrDefault(d => d.Included && string.Equals(d.DisplayId, SelectedTargetId, StringComparison.OrdinalIgnoreCase))
                    ?? preset.Displays.FirstOrDefault(d => d.Included);
        if (entry == null) return "No displays included";
        var parts = new List<string>();
        if (entry.IncludeBrightness) parts.Add($"{entry.Brightness}%");
        if (entry.IncludeContrast) parts.Add($"C {entry.Contrast}%");
        if (entry.IncludeTemperature) parts.Add(TemperatureMath.Label(entry.Temperature));
        if (entry.Hdr == HdrMode.On) parts.Add("HDR on");
        else if (entry.Hdr == HdrMode.Off) parts.Add("HDR off");
        return parts.Count == 0 ? "No controls" : string.Join(" · ", parts);
    }

    private static string PresetHdrBadge(Preset preset)
    {
        var included = preset.Displays.Where(d => d.Included).ToList();
        if (included.Any(d => d.Hdr == HdrMode.On)) return "HDR On";
        if (included.Any(d => d.Hdr == HdrMode.Off)) return "HDR Off";
        return "";
    }

    private static ChipTone PresetHdrTone(Preset preset)
    {
        var included = preset.Displays.Where(d => d.Included).ToList();
        if (included.Any(d => d.Hdr == HdrMode.On)) return ChipTone.Accent;
        return ChipTone.Neutral;
    }

    public void SelectTarget(string id)
    {
        for (int i = 0; i < _displaySelector.Count; i++)
        {
            if (_displaySelector.ItemAt(i) is TargetItem item && string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase))
            {
                if (_displaySelector.SelectedIndex != i)
                {
                    _updating = true;
                    _displaySelector.SelectedIndex = i;
                    _updating = false;
                }
                UpdateFromState(true);
                return;
            }
        }
    }

    public void CycleTarget()
    {
        if (_displaySelector.Count == 0) return;
        _displaySelector.SelectedIndex = (_displaySelector.SelectedIndex + 1) % _displaySelector.Count;
    }

    public void ArmAutoHideFromTray(bool armed)
    {
        _autoHideArmed = armed;
    }

    public void ApplyGeneralSettings()
    {
        var g = _host.Settings.General;
        Opacity = Math.Clamp(g.WindowOpacity, 0.4, 1.0);
        TopMost = g.AlwaysOnTop;
        _displayCard.Visible = g.ShowDisplays;
        _presetCard.Visible = g.ShowPresets;
        _brightnessLabel.Visible = _brightnessValueLabel.Visible = _brightnessSlider.Visible = g.ShowBrightness;
        _contrastLabel.Visible = _contrastValueLabel.Visible = _contrastSlider.Visible = g.ShowContrast;
        _tempLabel.Visible = _tempValueLabel.Visible = _tempSlider.Visible = g.ShowTemperature;
        _adjustCard.Visible = g.ShowBrightness || g.ShowContrast || g.ShowTemperature;
        _statusLabel.Visible = g.ShowAutomationStatus;
        _resumeButton.Visible = g.ShowAutomationStatus && _host.Automation.HasPauses(_host.ResolveTarget(SelectedTargetId));
        UiTheme.Apply(this, g.Theme);
        ApplyPaletteColors();
        LayoutDynamic();
    }

    private void ApplyPaletteColors()
    {
        var palette = UiTheme.Current;
        _titleLabel.BackColor = palette.WindowBack;
        _titleLabel.ForeColor = palette.Fore;
        _subtitleLabel.BackColor = palette.WindowBack;
        _subtitleLabel.ForeColor = palette.MutedFore;
        _settingsButton.BackColor = palette.WindowBack;
        _statusLabel.BackColor = palette.WindowBack;
        _statusLabel.ForeColor = palette.MutedFore;
        _resumeButton.BackColor = palette.WindowBack;
        _resetButton.BackColor = palette.WindowBack;
        _autoSaveLabel.BackColor = palette.WindowBack;
        _autoSaveLabel.ForeColor = palette.MutedFore;
        foreach (var label in new[] { _displayHeaderLabel, _presetHeaderLabel, _brightnessLabel, _brightnessValueLabel, _contrastLabel, _contrastValueLabel, _tempLabel, _tempValueLabel })
        {
            label.BackColor = palette.PanelBack;
            label.ForeColor = palette.Fore;
        }
        _displayHeaderLabel.ForeColor = palette.MutedFore;
        _presetHeaderLabel.ForeColor = palette.MutedFore;
        _brightnessValueLabel.ForeColor = palette.Accent;
        _contrastValueLabel.ForeColor = palette.Accent;
        _tempValueLabel.ForeColor = palette.Accent;
        _presetFlow.BackColor = palette.PanelBack;
        _saveCurrentButton.BackColor = palette.PanelBack;
        foreach (Control control in _presetFlow.Controls)
        {
            if (control is Label label)
            {
                label.BackColor = palette.PanelBack;
                label.ForeColor = palette.MutedFore;
            }
        }
    }

    private void LayoutDynamic()
    {
        var palette = UiTheme.Current;
        _titleLabel.SetBounds(SideMargin, 14, 240, 28);
        _subtitleLabel.SetBounds(SideMargin + 1, 40, 270, 18);
        _settingsButton.SetBounds(FormWidth - SideMargin - 92, 16, 92, 34);

        int innerWidth = ContentWidth - CardPadding * 2;
        int y = 66;
        if (_displayCard.Visible)
        {
            _displayCard.SetBounds(SideMargin, y, ContentWidth, 82);
            _displayHeaderLabel.SetBounds(CardPadding, 10, 200, 16);
            int chipWidth = Math.Max(94, _hdrChip.Width);
            _displaySelector.SetBounds(CardPadding, 30, innerWidth - chipWidth - 8, 38);
            _hdrChip.SetBounds(ContentWidth - CardPadding - chipWidth, 34, chipWidth, 30);
            y += 82 + 10;
        }

        if (_presetCard.Visible)
        {
            _presetHeaderLabel.SetBounds(CardPadding, 11, 180, 22);
            _saveCurrentButton.SetBounds(ContentWidth - CardPadding - 98, 8, 98, 28);
            int count = _presetFlow.Controls.Count;
            bool scroll = count > 3;
            _presetFlow.AutoScroll = scroll;
            int flowHeight = count == 0 ? 48 : Math.Min(3, count) * 62;
            _presetFlow.SetBounds(CardPadding, 42, innerWidth, flowHeight);
            int cardWidth = innerWidth - (scroll ? SystemInformation.VerticalScrollBarWidth + 2 : 2);
            foreach (Control control in _presetFlow.Controls)
            {
                if (control is PresetCard card)
                {
                    card.Width = cardWidth;
                    card.Height = 56;
                }
                else if (control is Label label)
                {
                    label.Width = cardWidth;
                }
            }
            int presetHeight = 42 + flowHeight + 12;
            _presetCard.SetBounds(SideMargin, y, ContentWidth, presetHeight);
            y += presetHeight + 10;
        }

        if (_adjustCard.Visible)
        {
            int rows = (_brightnessSlider.Visible ? 1 : 0) + (_contrastSlider.Visible ? 1 : 0) + (_tempSlider.Visible ? 1 : 0);
            int cardHeight = 10 + rows * 52 + 8;
            _adjustCard.SetBounds(SideMargin, y, ContentWidth, cardHeight);
            int rowTop = 10;
            if (_brightnessSlider.Visible) LayoutSliderRow(_brightnessLabel, _brightnessValueLabel, _brightnessSlider, rowTop, innerWidth);
            if (_brightnessSlider.Visible) rowTop += 52;
            if (_contrastSlider.Visible) LayoutSliderRow(_contrastLabel, _contrastValueLabel, _contrastSlider, rowTop, innerWidth);
            if (_contrastSlider.Visible) rowTop += 52;
            if (_tempSlider.Visible) LayoutSliderRow(_tempLabel, _tempValueLabel, _tempSlider, rowTop, innerWidth);
            y += cardHeight + 10;
        }

        if (_statusLabel.Visible)
        {
            bool resumeVisible = _resumeButton.Visible;
            _statusLabel.SetBounds(SideMargin, y + 2, resumeVisible ? ContentWidth - 114 : ContentWidth, 26);
            _resumeButton.SetBounds(FormWidth - SideMargin - 106, y, 106, 28);
            y += 36;
        }
        else
        {
            y += 2;
        }
        _resetButton.SetBounds(SideMargin, y, 126, 34);
        _autoSaveLabel.SetBounds(FormWidth - SideMargin - 200, y, 200, 34);
        ClientSize = new Size(FormWidth, y + 34 + 16);
    }

    private static void LayoutSliderRow(Label label, Label valueLabel, ModernSlider slider, int rowTop, int innerWidth)
    {
        label.SetBounds(CardPadding, rowTop + 1, 180, 22);
        valueLabel.SetBounds(CardPadding + innerWidth - 220, rowTop + 1, 220, 22);
        slider.SetBounds(CardPadding - 8, rowTop + 23, innerWidth + 16, 28);
    }

    private void DisplaySelector_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_updating) return;
        if (_displaySelector.SelectedItem is TargetItem item)
        {
            _host.SetSelectedTarget(item.Id);
            UpdateFromState(true);
        }
    }

    private void SaveCurrentAsPreset()
    {
        var active = _host.Displays.ActiveDisplays;
        if (active.Count == 0)
        {
            MessageBox.Show(this, "No active displays to save.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var preset = new Preset { Id = "ps_" + Guid.NewGuid().ToString("N")[..12], Name = "", Icon = "sliders" };
        foreach (var d in active)
        {
            var ev = _host.Automation.GetEvaluation(d.Id);
            preset.Displays.Add(new PresetDisplay
            {
                DisplayId = d.Id,
                Included = true,
                IncludeBrightness = true,
                Brightness = ev?.Brightness ?? d.Setting.Brightness,
                IncludeContrast = true,
                Contrast = ev?.Contrast ?? d.Setting.Contrast,
                IncludeTemperature = true,
                Temperature = ev?.Temperature ?? d.Setting.Temperature,
                Hdr = HdrMode.NoChange
            });
        }
        using var dialog = new PresetEditorDialog(preset, _host.Settings, _host.Displays.ActiveDisplays, isNew: true);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _host.AddPreset(dialog.Result);
        }
    }

    private void OnHostStateChanged()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(() => UpdateFromState())); } catch { }
            return;
        }
        UpdateFromState();
    }

    public void UpdateFromState(bool force = false)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => UpdateFromState(force)));
            return;
        }
        var targets = _host.ResolveTarget(SelectedTargetId);
        if (targets.Count == 0)
        {
            Text = AppInfo.Name + " · No active displays";
            _statusLabel.Text = "No active displays detected";
            _resumeButton.Visible = false;
            _hdrChip.Text = "HDR —";
            _hdrChip.Tone = ChipTone.Neutral;
            LayoutDynamic();
            return;
        }
        _updating = true;
        try
        {
            int brightness = targets.Count == 1
                ? (_host.Automation.GetEvaluation(targets[0].Id)?.Brightness ?? targets[0].Setting.Brightness)
                : (int)Math.Round(targets.Average(d => _host.Automation.GetEvaluation(d.Id)?.Brightness ?? d.Setting.Brightness));
            if (!_dragBrightness || force)
            {
                _brightnessSlider.Value = Math.Clamp(brightness, 0, 100);
            }
            _brightnessValueLabel.Text = targets.Count == 1 ? $"{brightness}%" : $"{brightness}% avg";

            int contrast = targets.Count == 1
                ? (_host.Automation.GetEvaluation(targets[0].Id)?.Contrast ?? targets[0].Setting.Contrast)
                : (int)Math.Round(targets.Average(d => _host.Automation.GetEvaluation(d.Id)?.Contrast ?? d.Setting.Contrast));
            if (!_dragContrast || force)
            {
                _contrastSlider.Value = Math.Clamp(contrast, 0, 100);
            }
            _contrastValueLabel.Text = contrast == 50 ? "Neutral · 50%" : $"{contrast}%";

            int temp = targets.Count == 1
                ? (_host.Automation.GetEvaluation(targets[0].Id)?.Temperature ?? targets[0].Setting.Temperature)
                : (int)Math.Round(targets.Average(d => _host.Automation.GetEvaluation(d.Id)?.Temperature ?? d.Setting.Temperature));
            if (!_dragTemp || force)
            {
                _tempSlider.Value = Math.Clamp(temp, -100, 100);
            }
            _tempValueLabel.Text = TemperatureMath.Label(temp);
        }
        finally
        {
            _updating = false;
        }

        UpdateHdrChip(targets);
        string status = _host.Automation.BuildStatus(targets);
        _statusLabel.Text = status;
        _toolTip.SetToolTip(_statusLabel, status);
        bool pauses = _host.Automation.HasPauses(targets);
        _resumeButton.Visible = _host.Settings.General.ShowAutomationStatus && pauses;
        LayoutDynamic();
        Text = AppInfo.Name + " · " + _host.Displays.DescribeScope(SelectedTargetId);
    }

    private void UpdateHdrChip(IReadOnlyList<DisplayRuntime> targets)
    {
        int supported = targets.Count(d => d.HdrSupported == true);
        int enabled = targets.Count(d => d.HdrSupported == true && d.HdrEnabled == true);
        int disabled = targets.Count(d => d.HdrSupported == true && d.HdrEnabled == false);
        int unsupported = targets.Count(d => d.HdrSupported == false);
        if (supported == 0 && unsupported == targets.Count)
        {
            _hdrChip.Text = "HDR unavailable";
            _hdrChip.Tone = ChipTone.Neutral;
            _hdrChip.Width = 112;
            _toolTip.SetToolTip(_hdrChip, "Windows HDR is not supported on this display.");
            LayoutDynamic();
            return;
        }
        if (enabled > 0 && disabled == 0) _hdrChip.Text = "HDR On";
        else if (disabled > 0 && enabled == 0) _hdrChip.Text = "HDR Off";
        else if (enabled > 0 && disabled > 0) _hdrChip.Text = "HDR Mixed";
        else _hdrChip.Text = "HDR —";
        _hdrChip.Tone = _hdrChip.Text == "HDR On" ? ChipTone.Accent : _hdrChip.Text == "HDR Mixed" ? ChipTone.Warning : ChipTone.Neutral;
        int chipWidth = _hdrChip.Text.Length > 8 ? 112 : 94;
        if (_hdrChip.Width != chipWidth)
        {
            _hdrChip.Width = chipWidth;
            LayoutDynamic();
        }
        string tip;
        if (_hdrChip.Text == "HDR On") tip = "Windows HDR is on. Hardware brightness works; software dimming and tint are paused while HDR is on.";
        else if (_hdrChip.Text == "HDR Off") tip = "Windows HDR is off for the selected display.";
        else if (_hdrChip.Text == "HDR Mixed") tip = "HDR is on for some selected displays and off for others.";
        else tip = targets.FirstOrDefault(d => !string.IsNullOrEmpty(d.HdrError))?.HdrError ?? "HDR state is unavailable.";
        _toolTip.SetToolTip(_hdrChip, tip);
    }

    private void ApplySliderBrightness()
    {
        var targets = _host.ResolveTarget(SelectedTargetId);
        if (targets.Count == 0) return;
        _brightnessValueLabel.Text = targets.Count == 1 ? $"{_brightnessSlider.Value}%" : $"{_brightnessSlider.Value}% avg";
        _host.ManualSetBrightness(SelectedTargetId, _brightnessSlider.Value, dragSource: "slider");
    }

    private void ApplySliderContrast()
    {
        var targets = _host.ResolveTarget(SelectedTargetId);
        if (targets.Count == 0) return;
        _contrastValueLabel.Text = _contrastSlider.Value == 50 ? "Neutral · 50%" : $"{_contrastSlider.Value}%";
        _host.ManualSetContrast(SelectedTargetId, _contrastSlider.Value);
    }

    private void ApplySliderTemperature()
    {
        var targets = _host.ResolveTarget(SelectedTargetId);
        if (targets.Count == 0) return;
        _tempValueLabel.Text = TemperatureMath.Label(_tempSlider.Value);
        _host.ManualSetTemperature(SelectedTargetId, _tempSlider.Value);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_host.IsExiting && e.CloseReason == CloseReason.UserClosing && _host.Settings.General.ShowTrayIcon)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
        if (!_host.IsExiting && e.CloseReason == CloseReason.UserClosing)
        {
            _host.BeginExit();
        }
    }
}
