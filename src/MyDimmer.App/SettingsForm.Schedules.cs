using MyDimmer.App.Dialogs;
using MyDimmer.Core;

namespace MyDimmer.App;

public sealed partial class SettingsForm
{
    private sealed class ScheduleListItem
    {
        public Schedule Schedule { get; init; } = null!;
        public string Text { get; init; } = "";
        public override string ToString() => Text;
    }

    private ListBox _schedulesList = new();
    private Button _scheduleEditButton = new();
    private Button _scheduleDuplicateButton = new();
    private Button _scheduleRemoveButton = new();
    private Button _scheduleUpButton = new();
    private Button _scheduleDownButton = new();

    private void InitializeSchedulesTab(TabPage page, Panel p)
    {
        p.AutoScrollMinSize = new Size(790, 592);
        AddLabel(p, "Schedules — daily local-time windows. Start is inclusive; end hands over to the next schedule.\nMost specific scope wins: individual display > linked group > All displays. Within the same scope, the first matching schedule in this list wins.", 0, 0, 770, 58, color: SystemColors.GrayText);

        _schedulesList.SetBounds(0, 66, 780, 368);
        _schedulesList.IntegralHeight = false;
        _schedulesList.SelectedIndexChanged += (_, _) => UpdateScheduleButtons();
        _schedulesList.DoubleClick += (_, _) => EditSelectedSchedule();
        p.Controls.Add(_schedulesList);

        AddButton(p, "Add schedule", 0, 446, 120, 32, (_, _) => AddSchedule());
        _scheduleEditButton = AddButton(p, "Edit", 126, 446, 90, 32, (_, _) => EditSelectedSchedule());
        _scheduleDuplicateButton = AddButton(p, "Duplicate", 222, 446, 94, 32, (_, _) => DuplicateSelectedSchedule());
        _scheduleRemoveButton = AddButton(p, "Remove", 322, 446, 90, 32, (_, _) => RemoveSelectedSchedule());
        _scheduleUpButton = AddButton(p, "Move up", 430, 446, 90, 32, (_, _) => MoveSelectedSchedule(-1));
        _scheduleDownButton = AddButton(p, "Move down", 526, 446, 96, 32, (_, _) => MoveSelectedSchedule(1));

        AddLabel(p, "Each schedule can change Brightness, Contrast, and/or Temperature, or reuse a saved preset. Unchecked controls keep following the underlying manual levels and app rules.\nWhen two schedules are active, one matching schedule owns the controls it includes; its unchecked controls do not fall through to another schedule.", 0, 490, 770, 96, color: SystemColors.GrayText);
    }

    private void RefreshSchedulesList(string? selectId = null)
    {
        selectId ??= (_schedulesList.SelectedItem as ScheduleListItem)?.Schedule.Id;
        _schedulesList.Items.Clear();
        foreach (var schedule in _draft.Schedules)
        {
            _schedulesList.Items.Add(new ScheduleListItem { Schedule = schedule, Text = ScheduleSummary(schedule) });
            if (schedule.Id == selectId) _schedulesList.SelectedIndex = _schedulesList.Items.Count - 1;
        }
        UpdateScheduleButtons();
    }

    private string ScheduleSummary(Schedule schedule)
    {
        string state = schedule.Enabled ? "[On] " : "[Off]";
        string levels = schedule.Levels.UsePreset
            ? "Preset: " + (_draft.Presets.FirstOrDefault(p => p.Id == schedule.Levels.PresetId)?.Name ?? "(missing preset)")
            : LevelsRules.DescribeLevels(schedule.Levels, _draft);
        return $"{state} {DescribeScopeDraft(schedule.TargetId)}  ·  {LevelsRules.FormatMinutes(schedule.StartMinute)}–{LevelsRules.FormatMinutes(schedule.EndMinute)}  ·  {levels}";
    }

    private void UpdateScheduleButtons()
    {
        bool selected = _schedulesList.SelectedItem is ScheduleListItem;
        _scheduleEditButton.Enabled = selected;
        _scheduleDuplicateButton.Enabled = selected;
        _scheduleRemoveButton.Enabled = selected;
        _scheduleUpButton.Enabled = selected && _schedulesList.SelectedIndex > 0;
        _scheduleDownButton.Enabled = selected && _schedulesList.SelectedIndex < _schedulesList.Items.Count - 1;
    }

    private void AddSchedule()
    {
        var schedule = new Schedule
        {
            Id = NewId("sc_"),
            TargetId = Scopes.All,
            Enabled = true,
            StartMinute = 20 * 60,
            EndMinute = 6 * 60,
            Levels = new LevelsData { IncludeBrightness = true, Brightness = 50, IncludeContrast = false, IncludeTemperature = false }
        };
        using var dialog = new ScheduleDialog(schedule, _draft, _host.Displays.ActiveDisplays);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _draft.Schedules.Add(dialog.Result);
            RefreshSchedulesList(dialog.Result.Id);
        }
    }

    private void EditSelectedSchedule()
    {
        if (_schedulesList.SelectedItem is not ScheduleListItem item) return;
        int index = _draft.Schedules.IndexOf(item.Schedule);
        using var dialog = new ScheduleDialog(CloneSchedule(item.Schedule), _draft, _host.Displays.ActiveDisplays);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            if (index >= 0) _draft.Schedules[index] = dialog.Result;
            RefreshSchedulesList(dialog.Result.Id);
        }
    }

    private void DuplicateSelectedSchedule()
    {
        if (_schedulesList.SelectedItem is not ScheduleListItem item) return;
        int index = _draft.Schedules.IndexOf(item.Schedule);
        var copy = CloneSchedule(item.Schedule);
        copy.Id = NewId("sc_");
        _draft.Schedules.Insert(index + 1, copy);
        RefreshSchedulesList(copy.Id);
    }

    private void RemoveSelectedSchedule()
    {
        if (_schedulesList.SelectedItem is not ScheduleListItem item) return;
        var answer = MessageBox.Show(this, "Remove this schedule?", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        _draft.Schedules.Remove(item.Schedule);
        RefreshSchedulesList();
    }

    private void MoveSelectedSchedule(int direction)
    {
        if (_schedulesList.SelectedItem is not ScheduleListItem item) return;
        int index = _draft.Schedules.IndexOf(item.Schedule);
        int next = index + direction;
        if (index < 0 || next < 0 || next >= _draft.Schedules.Count) return;
        (_draft.Schedules[index], _draft.Schedules[next]) = (_draft.Schedules[next], _draft.Schedules[index]);
        RefreshSchedulesList(item.Schedule.Id);
    }
}
