using MyDimmer.App.Dialogs;
using MyDimmer.Core;

namespace MyDimmer.App;

public sealed partial class SettingsForm
{
    private sealed class TriggerScopeItem
    {
        public string TargetId { get; init; } = "";
        public string Text { get; init; } = "";
        public override string ToString() => Text;
    }

    private ComboBox _triggerScopeCombo = new();
    private Button _addTriggerScopeButton = new();
    private Button _removeTriggerScopeButton = new();
    private Label _triggerScopeInfo = new();
    private Panel _triggerRowsPanel = new();
    private bool _triggerLoading;

    private void InitializeTriggersTab(TabPage page, Panel p)
    {
        p.AutoScrollMinSize = new Size(790, 600);
        AddLabel(p, "Scope for the settings below", 0, 0, 300, 20, bold: true);
        _triggerScopeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _triggerScopeCombo.SetBounds(0, 24, 360, 28);
        _triggerScopeCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_triggerLoading) return;
            UpdateTriggerScopeButtons();
            RebuildTriggerRows();
        };
        p.Controls.Add(_triggerScopeCombo);
        _addTriggerScopeButton = AddButton(p, "Add scope...", 370, 23, 130, 30, (_, _) => AddTriggerScope());
        _removeTriggerScopeButton = AddButton(p, "Remove scope", 508, 23, 130, 30, (_, _) => RemoveTriggerScope());

        _triggerScopeInfo = AddLabel(p, "", 0, 58, 770, 36, color: SystemColors.GrayText);

        AddLabel(p, "Priority when several triggers match (the first eligible trigger wins for each display)", 0, 100, 770, 20, bold: true);
        _triggerRowsPanel.SetBounds(0, 126, 782, 250);
        p.Controls.Add(_triggerRowsPanel);

        AddLabel(p, "A trigger limits brightness only: a screen brighter than the maximum is lowered to the cap, while a lower screen stays put. Contrast and Temperature apply only when selected in the trigger.\nSaved On/Off switches take effect after Apply. Custom scopes copy the All displays values when created. Adjusting a control manually pauses the matching trigger for that control; use Resume automation in the main window, tray, or a hotkey to release it.", 0, 390, 776, 92, color: SystemColors.GrayText);
    }

    private TriggerScopeSettings? SelectedTriggerScope()
    {
        string? id = (_triggerScopeCombo.SelectedItem as TriggerScopeItem)?.TargetId;
        if (id == null) return null;
        return _draft.Triggers.Scopes.FirstOrDefault(s => string.Equals(s.TargetId, id, StringComparison.OrdinalIgnoreCase));
    }

    private void RefreshTriggerScopeCombo(string? selectId = null)
    {
        selectId ??= (_triggerScopeCombo.SelectedItem as TriggerScopeItem)?.TargetId ?? Scopes.All;
        _triggerLoading = true;
        try
        {
            _triggerScopeCombo.Items.Clear();
            foreach (var scope in _draft.Triggers.Scopes)
            {
                string text = scope.TargetId == Scopes.All ? "All displays (defaults)" : "Custom: " + DescribeScopeDraft(scope.TargetId);
                _triggerScopeCombo.Items.Add(new TriggerScopeItem { TargetId = scope.TargetId, Text = text });
            }
            int index = 0;
            int i = 0;
            foreach (TriggerScopeItem item in _triggerScopeCombo.Items)
            {
                if (string.Equals(item.TargetId, selectId, StringComparison.OrdinalIgnoreCase)) index = i;
                i++;
            }
            if (_triggerScopeCombo.Items.Count > 0) _triggerScopeCombo.SelectedIndex = index;
        }
        finally
        {
            _triggerLoading = false;
        }
        UpdateTriggerScopeButtons();
        RebuildTriggerRows();
    }

    private void UpdateTriggerScopeButtons()
    {
        var scope = SelectedTriggerScope();
        bool custom = scope != null && scope.TargetId != Scopes.All;
        _removeTriggerScopeButton.Enabled = custom;
        _triggerScopeInfo.Text = scope == null
            ? "No trigger scope selected."
            : scope.TargetId == Scopes.All
                ? "All displays supplies the default trigger settings. Use Add scope to give a display or linked group its own limits (the custom scope overrides All displays for those displays)."
                : $"Custom scope for {DescribeScopeDraft(scope.TargetId)}. These values override All displays for those displays. Click Apply to save.";
    }

    private void AddTriggerScope()
    {
        var options = ScopeHelper.Build(_draft, _host.Displays.ActiveDisplays, includeAll: false)
            .Where(o => _draft.Triggers.Scopes.All(s => !string.Equals(s.TargetId, o.Id, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (options.Count == 0)
        {
            MessageBox.Show(this, "Every active display and linked group already has a custom trigger scope.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var dialog = new ChoiceDialog("Add trigger scope", "Choose a display or linked group to configure its own trigger limits:", options, _draft.General.Theme);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result == null) return;
        var scope = _draft.Triggers.AllScope.Clone();
        scope.TargetId = dialog.Result.Id;
        _draft.Triggers.Scopes.Add(scope);
        RefreshTriggerScopeCombo(scope.TargetId);
    }

    private void RemoveTriggerScope()
    {
        var scope = SelectedTriggerScope();
        if (scope == null || scope.TargetId == Scopes.All) return;
        var answer = MessageBox.Show(this, $"Remove the custom trigger scope for {DescribeScopeDraft(scope.TargetId)}?\n\nThose displays will follow the All displays trigger settings again.", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        _draft.Triggers.Scopes.Remove(scope);
        RefreshTriggerScopeCombo(Scopes.All);
    }

    private void RebuildTriggerRows()
    {
        _triggerRowsPanel.SuspendLayout();
        _triggerRowsPanel.Controls.Clear();
        var scope = SelectedTriggerScope();
        if (scope == null)
        {
            _triggerRowsPanel.ResumeLayout();
            return;
        }
        _triggerLoading = true;
        try
        {
            var order = _draft.Triggers.PriorityOrder;
            for (int i = 0; i < order.Count; i++)
            {
                var condition = order[i];
                var config = scope.Get(condition);
                var row = new Panel { BorderStyle = BorderStyle.FixedSingle, Location = new Point(0, i * 60), Size = new Size(778, 54) };
                var onCheck = new CheckBox { Text = "On", Checked = config.Enabled, AutoSize = false, Location = new Point(8, 15), Size = new Size(48, 24) };
                var capturedConfig = config;
                onCheck.CheckedChanged += (_, _) => capturedConfig.Enabled = onCheck.Checked;
                row.Controls.Add(onCheck);

                string title = $"{TriggerName(condition)} — max {config.Brightness}% brightness";
                if (config.ContrastEnabled) title += $" · Contrast {config.Contrast}%";
                if (config.TemperatureEnabled) title += $" · {TemperatureMath.Label(config.Temperature)}";
                string detail = TriggerDetail(condition, config);
                if (config.UseHardwareBrightness) detail += " · hardware brightness when supported";

                var titleLabel = new Label { Text = title, AutoSize = false, Location = new Point(62, 7), Size = new Size(482, 20), Font = new Font(Font, FontStyle.Bold) };
                var detailLabel = new Label { Text = detail, AutoSize = false, Location = new Point(62, 28), Size = new Size(482, 19), ForeColor = SystemColors.GrayText };
                row.Controls.AddRange(new Control[] { titleLabel, detailLabel });

                int rowIndex = i;
                var up = new Button { Text = "Up", FlatStyle = FlatStyle.Flat, Location = new Point(550, 11), Size = new Size(58, 30), Enabled = i > 0 };
                up.Click += (_, _) => MoveTrigger(condition, -1);
                var down = new Button { Text = "Down", FlatStyle = FlatStyle.Flat, Location = new Point(612, 11), Size = new Size(66, 30), Enabled = i < order.Count - 1 };
                down.Click += (_, _) => MoveTrigger(condition, 1);
                var edit = new Button { Text = "Edit...", FlatStyle = FlatStyle.Flat, Location = new Point(682, 11), Size = new Size(84, 30) };
                edit.Click += (_, _) => EditTrigger(condition, scope);
                row.Controls.AddRange(new Control[] { up, down, edit });
                _triggerRowsPanel.Controls.Add(row);
            }
        }
        finally
        {
            _triggerLoading = false;
        }
        _triggerRowsPanel.ResumeLayout();
    }

    private void MoveTrigger(TriggerCondition condition, int direction)
    {
        var order = _draft.Triggers.PriorityOrder;
        int index = order.IndexOf(condition);
        int next = index + direction;
        if (index < 0 || next < 0 || next >= order.Count) return;
        (order[index], order[next]) = (order[next], order[index]);
        RebuildTriggerRows();
    }

    private void EditTrigger(TriggerCondition condition, TriggerScopeSettings scope)
    {
        using var dialog = new TriggerDialog(condition, scope.Get(condition), _draft, DescribeScopeDraft(scope.TargetId));
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        switch (condition)
        {
            case TriggerCondition.Idle: scope.Idle = dialog.Result; break;
            case TriggerCondition.Lock: scope.Lock = dialog.Result; break;
            case TriggerCondition.LowBattery: scope.LowBattery = dialog.Result; break;
            case TriggerCondition.Battery: scope.Battery = dialog.Result; break;
        }
        RebuildTriggerRows();
    }

    private static string TriggerName(TriggerCondition condition) => condition switch
    {
        TriggerCondition.Idle => "Idle",
        TriggerCondition.Lock => "Windows lock",
        TriggerCondition.LowBattery => "Low battery",
        TriggerCondition.Battery => "Battery power",
        _ => condition.ToString()
    };

    private static string TriggerDetail(TriggerCondition condition, TriggerRuleConfig config)
    {
        return condition switch
        {
            TriggerCondition.Idle => $"After {FormatDelay(config.DelaySeconds)} with no input",
            TriggerCondition.Lock => "While the Windows session is locked",
            TriggerCondition.LowBattery => $"While battery is at or below {config.ThresholdPercent}% (even while charging)",
            TriggerCondition.Battery => "While running on battery power (unplugged)",
            _ => ""
        };
    }

    private static string FormatDelay(int seconds)
    {
        if (seconds < 60) return $"{seconds} sec";
        if (seconds < 3600) return $"{seconds / 60.0:0.#} min";
        return $"{seconds / 3600.0:0.##} hr";
    }
}
