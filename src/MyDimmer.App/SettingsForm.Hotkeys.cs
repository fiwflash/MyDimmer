using MyDimmer.App.Dialogs;
using MyDimmer.Core;

namespace MyDimmer.App;

public sealed partial class SettingsForm
{
    private sealed class HotkeyListItem
    {
        public HotkeyBinding Hotkey { get; init; } = null!;
        public string Text { get; init; } = "";
        public override string ToString() => Text;
    }

    private ListBox _hotkeysList = new();
    private Button _hotkeyEditButton = new();
    private Button _hotkeyRemoveButton = new();
    private Button _hotkeyUpButton = new();
    private Button _hotkeyDownButton = new();

    private void InitializeHotkeysTab(TabPage page, Panel p)
    {
        p.AutoScrollMinSize = new Size(790, 594);
        AddLabel(p, "Global hotkeys — work anywhere while MyDimmer is running. New, edited, or removed rows take effect after Apply.\nNormal shortcuts need Ctrl, Alt, Shift, or Win. Up/down actions repeat while held; set/reset/preset actions run once. Each enabled shortcut must be unique.", 0, 0, 770, 60, color: SystemColors.GrayText);

        _hotkeysList.SetBounds(0, 70, 780, 344);
        _hotkeysList.IntegralHeight = false;
        _hotkeysList.SelectedIndexChanged += (_, _) => UpdateHotkeyButtons();
        _hotkeysList.DoubleClick += (_, _) => EditSelectedHotkey();
        p.Controls.Add(_hotkeysList);

        AddButton(p, "Add hotkey", 0, 424, 114, 32, (_, _) => AddHotkey());
        _hotkeyEditButton = AddButton(p, "Edit", 120, 424, 90, 32, (_, _) => EditSelectedHotkey());
        _hotkeyRemoveButton = AddButton(p, "Remove", 216, 424, 90, 32, (_, _) => RemoveSelectedHotkey());
        _hotkeyUpButton = AddButton(p, "Move up", 318, 424, 90, 32, (_, _) => MoveSelectedHotkey(-1));
        _hotkeyDownButton = AddButton(p, "Move down", 414, 424, 96, 32, (_, _) => MoveSelectedHotkey(1));

        AddLabel(p, "Actions: Brightness/Contrast up, down, or set · Warmer/Cooler/Set temperature · Reset levels · Apply preset · Resume automation · Show/hide MyDimmer · Cycle displays.\nTemperature values use -100 (warm) to 100 (cool) with 0 neutral. Applying a preset or changing a level manually pauses automation for the controls it changes; Resume automation releases those pauses.\nIf Windows or another app already owns a shortcut, registration fails and is reported when you click Apply.", 0, 468, 772, 116, color: SystemColors.GrayText);
    }

    private void RefreshHotkeysList(string? selectId = null)
    {
        selectId ??= (_hotkeysList.SelectedItem as HotkeyListItem)?.Hotkey.Id;
        _hotkeysList.Items.Clear();
        foreach (var hotkey in _draft.Hotkeys)
        {
            string state = hotkey.Enabled ? "[On] " : "[Off] ";
            _hotkeysList.Items.Add(new HotkeyListItem { Hotkey = hotkey, Text = state + HotkeyManager.DescribeBinding(hotkey, _draft) });
            if (hotkey.Id == selectId) _hotkeysList.SelectedIndex = _hotkeysList.Items.Count - 1;
        }
        UpdateHotkeyButtons();
    }

    private void UpdateHotkeyButtons()
    {
        bool selected = _hotkeysList.SelectedItem is HotkeyListItem;
        _hotkeyEditButton.Enabled = selected;
        _hotkeyRemoveButton.Enabled = selected;
        _hotkeyUpButton.Enabled = selected && _hotkeysList.SelectedIndex > 0;
        _hotkeyDownButton.Enabled = selected && _hotkeysList.SelectedIndex < _hotkeysList.Items.Count - 1;
    }

    private void AddHotkey()
    {
        var binding = new HotkeyBinding
        {
            Id = NewId("hk_"),
            Enabled = true,
            Modifiers = HotkeyManager.ModControl | HotkeyManager.ModAlt,
            Key = 0,
            Action = HotkeyAction.BrightnessUp,
            TargetId = Scopes.All,
            Value = 10
        };
        using var dialog = new HotkeyDialog(binding, _draft, _host.Displays.ActiveDisplays);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _draft.Hotkeys.Add(dialog.Result);
            RefreshHotkeysList(dialog.Result.Id);
        }
    }

    private void EditSelectedHotkey()
    {
        if (_hotkeysList.SelectedItem is not HotkeyListItem item) return;
        int index = _draft.Hotkeys.IndexOf(item.Hotkey);
        using var dialog = new HotkeyDialog(CloneHotkey(item.Hotkey), _draft, _host.Displays.ActiveDisplays);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            if (index >= 0) _draft.Hotkeys[index] = dialog.Result;
            RefreshHotkeysList(dialog.Result.Id);
        }
    }

    private void RemoveSelectedHotkey()
    {
        if (_hotkeysList.SelectedItem is not HotkeyListItem item) return;
        var answer = MessageBox.Show(this, "Remove this hotkey?", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        _draft.Hotkeys.Remove(item.Hotkey);
        RefreshHotkeysList();
    }

    private void MoveSelectedHotkey(int direction)
    {
        if (_hotkeysList.SelectedItem is not HotkeyListItem item) return;
        int index = _draft.Hotkeys.IndexOf(item.Hotkey);
        int next = index + direction;
        if (index < 0 || next < 0 || next >= _draft.Hotkeys.Count) return;
        (_draft.Hotkeys[index], _draft.Hotkeys[next]) = (_draft.Hotkeys[next], _draft.Hotkeys[index]);
        RefreshHotkeysList(item.Hotkey.Id);
    }
}
