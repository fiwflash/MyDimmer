using MyDimmer.App.Controls;
using MyDimmer.Core;

namespace MyDimmer.App.Dialogs;

public sealed class ScheduleDialog : Form
{
    private readonly Schedule _source;
    private readonly ComboBox _targetCombo = new();
    private readonly CheckBox _enabledCheck = new();
    private readonly DateTimePicker _startPicker = new();
    private readonly DateTimePicker _endPicker = new();
    private readonly LevelsEditor _levelsEditor;
    private readonly Button _okButton = new();
    private readonly Button _cancelButton = new();

    public Schedule Result { get; private set; } = new();

    public ScheduleDialog(Schedule schedule, AppSettings settings, IReadOnlyList<DisplayRuntime> activeDisplays)
    {
        _source = schedule;
        _levelsEditor = new LevelsEditor(settings);
        Text = "Schedule";
        Icon = UiTheme.CreateAppIcon();
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(520, 470);

        var scopeLabel = new Label { Text = "Applies to", AutoSize = true, Location = new Point(14, 16) };
        _targetCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _targetCombo.SetBounds(14, 38, 490, 28);
        ScopeHelper.Populate(_targetCombo, ScopeHelper.Build(settings, activeDisplays, true, schedule.TargetId), schedule.TargetId);

        _enabledCheck.Text = "Schedule is on";
        _enabledCheck.AutoSize = true;
        _enabledCheck.Location = new Point(14, 78);
        _enabledCheck.Checked = schedule.Enabled;

        var timeLabel = new Label { Text = "Time window (daily, local time; end earlier than start runs overnight)", AutoSize = true, Location = new Point(14, 110) };
        _startPicker.Format = DateTimePickerFormat.Custom;
        _startPicker.CustomFormat = "HH:mm";
        _startPicker.ShowUpDown = true;
        _startPicker.SetBounds(14, 134, 100, 28);
        _startPicker.Value = DateTime.Today.AddMinutes(Math.Clamp(schedule.StartMinute, 0, 1439));
        var arrow = new Label { Text = "to", AutoSize = true, Location = new Point(122, 139) };
        _endPicker.Format = DateTimePickerFormat.Custom;
        _endPicker.CustomFormat = "HH:mm";
        _endPicker.ShowUpDown = true;
        _endPicker.SetBounds(150, 134, 100, 28);
        _endPicker.Value = DateTime.Today.AddMinutes(Math.Clamp(schedule.EndMinute, 0, 1439));

        _levelsEditor.SetBounds(14, 178, 492, 178);
        _levelsEditor.LoadLevels(schedule.Levels);

        _okButton.Text = "OK";
        _okButton.SetBounds(312, 420, 90, 34);
        _okButton.Click += (_, _) => Confirm();
        _cancelButton.Text = "Cancel";
        _cancelButton.SetBounds(408, 420, 90, 34);
        _cancelButton.DialogResult = DialogResult.Cancel;

        Controls.AddRange(new Control[] { scopeLabel, _targetCombo, _enabledCheck, timeLabel, _startPicker, arrow, _endPicker, _levelsEditor, _okButton, _cancelButton });
        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        UiTheme.Apply(this, settings.General.Theme);
    }

    private void Confirm()
    {
        if (!_levelsEditor.ValidateLevels(out string? error))
        {
            MessageBox.Show(this, error, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        int start = _startPicker.Value.Hour * 60 + _startPicker.Value.Minute;
        int end = _endPicker.Value.Hour * 60 + _endPicker.Value.Minute;
        if (start == end)
        {
            MessageBox.Show(this, "Start and end times must be different. A schedule cannot run for 24 hours.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var levels = new LevelsData();
        _levelsEditor.SaveLevels(levels);
        Result = new Schedule
        {
            Id = _source.Id,
            TargetId = ScopeHelper.SelectedId(_targetCombo) ?? Scopes.All,
            Enabled = _enabledCheck.Checked,
            StartMinute = start,
            EndMinute = end,
            Levels = levels
        };
        DialogResult = DialogResult.OK;
        Close();
    }
}
