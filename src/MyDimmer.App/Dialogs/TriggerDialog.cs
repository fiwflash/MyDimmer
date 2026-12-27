using MyDimmer.Core;

namespace MyDimmer.App.Dialogs;

public sealed class TriggerDialog : Form
{
    private readonly TriggerCondition _condition;
    private readonly TriggerRuleConfig _source;
    private readonly CheckBox _enabledCheck = new();
    private readonly NumericUpDown _delayNum = new();
    private readonly Label _delayHint = new();
    private readonly NumericUpDown _thresholdNum = new();
    private readonly NumericUpDown _brightnessNum = new();
    private readonly CheckBox _contrastCheck = new();
    private readonly NumericUpDown _contrastNum = new();
    private readonly CheckBox _tempCheck = new();
    private readonly NumericUpDown _tempNum = new();
    private readonly Label _tempLabel = new();
    private readonly CheckBox _hardwareCheck = new();
    private readonly Button _okButton = new();
    private readonly Button _cancelButton = new();

    public TriggerRuleConfig Result { get; private set; } = new();

    public TriggerDialog(TriggerCondition condition, TriggerRuleConfig config, AppSettings settings, string scopeLabel)
    {
        _condition = condition;
        _source = config;
        Text = "Edit " + ConditionName(condition) + " trigger";
        Icon = UiTheme.CreateAppIcon();
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(500, 440);

        var header = new Label
        {
            Text = $"{ConditionName(condition)} trigger · Scope: {scopeLabel}",
            Font = new Font(Font, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(16, 14)
        };
        _enabledCheck.Text = "Trigger is on";
        _enabledCheck.AutoSize = true;
        _enabledCheck.Location = new Point(16, 44);
        _enabledCheck.Checked = config.Enabled;

        int y = 78;
        if (condition == TriggerCondition.Idle)
        {
            var label = new Label { Text = "Dim after (seconds of no input)", AutoSize = true, Location = new Point(16, y + 4) };
            _delayNum.SetBounds(250, y, 90, 26);
            _delayNum.Minimum = 1;
            _delayNum.Maximum = 86400;
            _delayNum.Value = Math.Clamp(config.DelaySeconds, 1, 86400);
            _delayNum.ValueChanged += (_, _) => UpdateDelayHint();
            _delayHint.AutoSize = true;
            _delayHint.Location = new Point(350, y + 4);
            Controls.AddRange(new Control[] { label, _delayNum, _delayHint });
            UpdateDelayHint();
            y += 38;
        }
        else if (condition == TriggerCondition.LowBattery)
        {
            var label = new Label { Text = "Dim at or below battery (%)", AutoSize = true, Location = new Point(16, y + 4) };
            _thresholdNum.SetBounds(250, y, 90, 26);
            _thresholdNum.Minimum = 1;
            _thresholdNum.Maximum = 100;
            _thresholdNum.Value = Math.Clamp(config.ThresholdPercent, 1, 100);
            Controls.AddRange(new Control[] { label, _thresholdNum });
            var note = new Label
            {
                Text = "Stays active at or below this level, even while charging. Requires a battery.",
                AutoSize = true,
                Location = new Point(16, y + 30),
                ForeColor = SystemColors.GrayText
            };
            Controls.Add(note);
            y += 62;
        }
        else
        {
            string noteText = condition == TriggerCondition.Lock
                ? "Active while this Windows session is locked. Unlocking ends the condition."
                : "Active while Windows reports battery power (unplugged). Plugging in ends the condition. Requires a battery.";
            var note = new Label
            {
                Text = noteText,
                AutoSize = true,
                MaximumSize = new Size(460, 0),
                Location = new Point(16, y)
            };
            Controls.Add(note);
            y += 42;
        }

        var brightnessLabel = new Label { Text = "Maximum brightness", AutoSize = true, Location = new Point(16, y + 4) };
        _brightnessNum.SetBounds(250, y, 90, 26);
        _brightnessNum.Minimum = 0;
        _brightnessNum.Maximum = 100;
        _brightnessNum.Value = Math.Clamp(config.Brightness, 0, 100);
        var brightnessPercent = new Label { Text = "%", AutoSize = true, Location = new Point(346, y + 4) };
        Controls.AddRange(new Control[] { brightnessLabel, _brightnessNum, brightnessPercent });
        var capNote = new Label
        {
            Text = "A brightness cap only lowers screens that are brighter than this. Lower screens stay where they are.",
            AutoSize = true,
            MaximumSize = new Size(460, 0),
            Location = new Point(16, y + 30),
            ForeColor = SystemColors.GrayText
        };
        Controls.Add(capNote);
        y += 66;

        _contrastCheck.Text = "Set contrast while active";
        _contrastCheck.AutoSize = true;
        _contrastCheck.Location = new Point(16, y);
        _contrastCheck.Checked = config.ContrastEnabled;
        _contrastNum.SetBounds(250, y - 3, 90, 26);
        _contrastNum.Minimum = 0;
        _contrastNum.Maximum = 100;
        _contrastNum.Value = Math.Clamp(config.Contrast, 0, 100);
        _contrastCheck.CheckedChanged += (_, _) => UpdateControlState();
        Controls.AddRange(new Control[] { _contrastCheck, _contrastNum });
        y += 38;

        _tempCheck.Text = "Set temperature while active";
        _tempCheck.AutoSize = true;
        _tempCheck.Location = new Point(16, y);
        _tempCheck.Checked = config.TemperatureEnabled;
        _tempNum.SetBounds(250, y - 3, 90, 26);
        _tempNum.Minimum = -100;
        _tempNum.Maximum = 100;
        _tempNum.Value = TemperatureMath.ClampNative(config.Temperature);
        _tempNum.ValueChanged += (_, _) => _tempLabel.Text = TemperatureMath.Label((int)_tempNum.Value);
        _tempLabel.AutoSize = true;
        _tempLabel.Location = new Point(350, y + 1);
        _tempLabel.Text = TemperatureMath.Label((int)_tempNum.Value);
        _tempCheck.CheckedChanged += (_, _) => UpdateControlState();
        Controls.AddRange(new Control[] { _tempCheck, _tempNum, _tempLabel });
        y += 40;

        _hardwareCheck.Text = "Use hardware brightness for this cap when supported";
        _hardwareCheck.AutoSize = true;
        _hardwareCheck.Location = new Point(16, y);
        _hardwareCheck.Checked = config.UseHardwareBrightness;
        Controls.Add(_hardwareCheck);

        _okButton.Text = "OK";
        _okButton.SetBounds(292, 392, 90, 34);
        _okButton.Click += (_, _) => Confirm();
        _cancelButton.Text = "Cancel";
        _cancelButton.SetBounds(388, 392, 90, 34);
        _cancelButton.DialogResult = DialogResult.Cancel;

        Controls.AddRange(new Control[] { header, _enabledCheck, _okButton, _cancelButton });
        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        UpdateControlState();
        UiTheme.Apply(this, settings.General.Theme);
    }

    private void UpdateDelayHint()
    {
        int seconds = (int)_delayNum.Value;
        if (seconds < 60) _delayHint.Text = $"= {seconds} sec";
        else if (seconds < 3600) _delayHint.Text = $"= {seconds / 60.0:0.#} min";
        else _delayHint.Text = $"= {seconds / 3600.0:0.##} hr";
    }

    private void UpdateControlState()
    {
        _contrastNum.Enabled = _contrastCheck.Checked;
        _tempNum.Enabled = _tempCheck.Checked;
        _tempLabel.Enabled = _tempCheck.Checked;
    }

    private void Confirm()
    {
        var result = _source.Clone();
        result.Enabled = _enabledCheck.Checked;
        result.Brightness = (int)_brightnessNum.Value;
        result.ContrastEnabled = _contrastCheck.Checked;
        result.Contrast = (int)_contrastNum.Value;
        result.TemperatureEnabled = _tempCheck.Checked;
        result.Temperature = (int)_tempNum.Value;
        result.UseHardwareBrightness = _hardwareCheck.Checked;
        if (_condition == TriggerCondition.Idle) result.DelaySeconds = (int)_delayNum.Value;
        if (_condition == TriggerCondition.LowBattery) result.ThresholdPercent = (int)_thresholdNum.Value;
        Result = result;
        DialogResult = DialogResult.OK;
        Close();
    }

    private static string ConditionName(TriggerCondition condition) => condition switch
    {
        TriggerCondition.Idle => "Idle",
        TriggerCondition.Lock => "Windows lock",
        TriggerCondition.LowBattery => "Low battery",
        TriggerCondition.Battery => "Battery power",
        _ => condition.ToString()
    };
}
