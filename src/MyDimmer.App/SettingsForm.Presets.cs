using MyDimmer.App.Dialogs;
using MyDimmer.Core;

namespace MyDimmer.App;

public sealed partial class SettingsForm
{
    private sealed class PresetListItem
    {
        public Preset Preset { get; init; } = null!;
        public string Text { get; init; } = "";
        public override string ToString() => Text;
    }

    private CheckBox _presetsShowCheck = new();
    private ListBox _presetsList = new();
    private Button _presetEditButton = new();
    private Button _presetDuplicateButton = new();
    private Button _presetRemoveButton = new();
    private Button _presetUpButton = new();
    private Button _presetDownButton = new();

    private void InitializePresetsTab(TabPage page, Panel p)
    {
        p.AutoScrollMinSize = new Size(790, 560);
        _presetsShowCheck = AddCheck(p, "Show presets in MyDimmer", 0, 0, 360, 24, (_, _) =>
        {
            _draft.General.ShowPresets = _presetsShowCheck.Checked;
            if (_showPresetsCheck.Checked != _presetsShowCheck.Checked) _showPresetsCheck.Checked = _presetsShowCheck.Checked;
        });
        AddLabel(p, "Save display settings and recall them together. Each preset stores brightness, contrast, temperature, and HDR (No change / On / Off) per display.\nNo Pro restrictions: create as many presets as you like and use them in schedules, app rules, hotkeys, tray, and CLI.", 0, 28, 770, 46, color: SystemColors.GrayText);

        _presetsList.SetBounds(0, 82, 780, 384);
        _presetsList.IntegralHeight = false;
        _presetsList.SelectedIndexChanged += (_, _) => UpdatePresetButtons();
        _presetsList.DoubleClick += (_, _) => EditSelectedPreset();
        p.Controls.Add(_presetsList);

        AddButton(p, "Add preset", 0, 478, 114, 32, (_, _) => AddPreset());
        _presetEditButton = AddButton(p, "Edit", 120, 478, 90, 32, (_, _) => EditSelectedPreset());
        _presetDuplicateButton = AddButton(p, "Duplicate", 216, 478, 94, 32, (_, _) => DuplicateSelectedPreset());
        _presetRemoveButton = AddButton(p, "Remove", 316, 478, 90, 32, (_, _) => RemoveSelectedPreset());
        _presetUpButton = AddButton(p, "Move up", 424, 478, 90, 32, (_, _) => MoveSelectedPreset(-1));
        _presetDownButton = AddButton(p, "Move down", 520, 478, 96, 32, (_, _) => MoveSelectedPreset(1));

        AddLabel(p, "Preset order controls the order shown on main-window cards, the tray menu, and hotkey pickers. Unchecked controls are left unchanged. Built-in presets can be edited or duplicated; HDR changes Windows HDR when recalled.", 0, 522, 770, 40, color: SystemColors.GrayText);
    }

    private void RefreshPresetsList(string? selectId = null)
    {
        selectId ??= (_presetsList.SelectedItem as PresetListItem)?.Preset.Id;
        _presetsList.Items.Clear();
        foreach (var preset in _draft.Presets)
        {
            _presetsList.Items.Add(new PresetListItem { Preset = preset, Text = PresetSummary(preset) });
            if (preset.Id == selectId) _presetsList.SelectedIndex = _presetsList.Items.Count - 1;
        }
        _presetsShowCheck.Checked = _draft.General.ShowPresets;
        UpdatePresetButtons();
    }

    private string PresetSummary(Preset preset)
    {
        var included = preset.Displays.Where(d => d.Included).ToList();
        var controls = new List<string>();
        if (included.Any(d => d.IncludeBrightness)) controls.Add("Brightness");
        if (included.Any(d => d.IncludeContrast)) controls.Add("Contrast");
        if (included.Any(d => d.IncludeTemperature)) controls.Add("Temperature");
        if (included.Any(d => d.Hdr == HdrMode.On)) controls.Add("HDR On");
        else if (included.Any(d => d.Hdr == HdrMode.Off)) controls.Add("HDR Off");
        string controlText = controls.Count == 0 ? "no controls" : string.Join(", ", controls);
        string tag = preset.BuiltIn ? " [Built-in]" : "";
        return $"{preset.Name}{tag}  ·  {included.Count} display{(included.Count == 1 ? "" : "s")}  ·  {controlText}";
    }

    private void UpdatePresetButtons()
    {
        bool selected = _presetsList.SelectedItem is PresetListItem;
        _presetEditButton.Enabled = selected;
        _presetDuplicateButton.Enabled = selected;
        _presetRemoveButton.Enabled = selected;
        _presetUpButton.Enabled = selected && _presetsList.SelectedIndex > 0;
        _presetDownButton.Enabled = selected && _presetsList.SelectedIndex < _presetsList.Items.Count - 1;
    }

    private void AddPreset()
    {
        if (_host.Displays.ActiveDisplays.Count == 0)
        {
            MessageBox.Show(this, "No active displays are available. Presets need at least one display.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var initial = new Preset { Id = NewId("ps_"), Name = "", Icon = "sliders" };
        foreach (var d in _host.Displays.ActiveDisplays)
        {
            var setting = _draft.Displays.FirstOrDefault(s => s.Id == d.Id);
            initial.Displays.Add(new PresetDisplay
            {
                DisplayId = d.Id,
                Included = true,
                IncludeBrightness = true,
                Brightness = setting?.Brightness ?? 100,
                IncludeContrast = false,
                Contrast = setting?.Contrast ?? 50,
                IncludeTemperature = false,
                Temperature = setting?.Temperature ?? 0
            });
        }
        using var dialog = new PresetEditorDialog(initial, _draft, _host.Displays.ActiveDisplays, isNew: true);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _draft.Presets.Add(dialog.Result);
            RefreshPresetsList(dialog.Result.Id);
            RefreshPresetReferenceUi();
        }
    }

    private void EditSelectedPreset()
    {
        if (_presetsList.SelectedItem is not PresetListItem item) return;
        int index = _draft.Presets.IndexOf(item.Preset);
        using var dialog = new PresetEditorDialog(ClonePreset(item.Preset), _draft, _host.Displays.ActiveDisplays, isNew: false);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            if (index >= 0) _draft.Presets[index] = dialog.Result;
            RefreshPresetsList(dialog.Result.Id);
            RefreshPresetReferenceUi();
        }
    }

    private void DuplicateSelectedPreset()
    {
        if (_presetsList.SelectedItem is not PresetListItem item) return;
        int index = _draft.Presets.IndexOf(item.Preset);
        var copy = ClonePreset(item.Preset);
        copy.Id = NewId("ps_");
        copy.Name = UniqueName(item.Preset.Name + " copy", _draft.Presets.Select(p => p.Name));
        _draft.Presets.Insert(index + 1, copy);
        RefreshPresetsList(copy.Id);
    }

    private void RemoveSelectedPreset()
    {
        if (_presetsList.SelectedItem is not PresetListItem item) return;
        var refs = PresetReferences(item.Preset.Id);
        if (refs.Count > 0)
        {
            MessageBox.Show(this, $"'{item.Preset.Name}' is still used by:\n\n• {string.Join("\n• ", refs)}\n\nReplace or remove those references in Schedules, App rules, or Hotkeys first.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var answer = MessageBox.Show(this, $"Remove preset '{item.Preset.Name}'?", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        _draft.Presets.Remove(item.Preset);
        RefreshPresetsList();
    }

    private List<string> PresetReferences(string presetId)
    {
        var refs = new List<string>();
        foreach (var schedule in _draft.Schedules.Where(s => s.Levels.UsePreset && s.Levels.PresetId == presetId))
        {
            refs.Add($"Schedule ({DescribeScopeDraft(schedule.TargetId)} · {LevelsRules.FormatMinutes(schedule.StartMinute)}–{LevelsRules.FormatMinutes(schedule.EndMinute)})");
        }
        foreach (var rule in _draft.AppRules.Where(r => r.Levels.UsePreset && r.Levels.PresetId == presetId))
        {
            string name = rule.FullscreenOnly ? "Fullscreen rule" : System.IO.Path.GetFileName(rule.ExecutablePath);
            refs.Add($"App rule ({DescribeScopeDraft(rule.TargetId)} · {name})");
        }
        foreach (var hotkey in _draft.Hotkeys.Where(h => h.Action == HotkeyAction.ApplyPreset && h.PresetId == presetId))
        {
            refs.Add($"Hotkey ({HotkeyManager.FormatGesture(hotkey.Modifiers, hotkey.Key)})");
        }
        return refs;
    }

    private void RefreshPresetReferenceUi()
    {
        RefreshSchedulesList();
        RefreshAppRulesList();
        RefreshHotkeysList();
    }

    private void MoveSelectedPreset(int direction)
    {
        if (_presetsList.SelectedItem is not PresetListItem item) return;
        int index = _draft.Presets.IndexOf(item.Preset);
        int next = index + direction;
        if (index < 0 || next < 0 || next >= _draft.Presets.Count) return;
        (_draft.Presets[index], _draft.Presets[next]) = (_draft.Presets[next], _draft.Presets[index]);
        RefreshPresetsList(item.Preset.Id);
    }
}
