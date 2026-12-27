using MyDimmer.App.Dialogs;
using MyDimmer.Core;

namespace MyDimmer.App;

public sealed partial class SettingsForm
{
    private sealed class RuleListItem
    {
        public AppRule Rule { get; init; } = null!;
        public string Text { get; init; } = "";
        public override string ToString() => Text;
    }

    private ListBox _rulesList = new();
    private Button _ruleEditButton = new();
    private Button _ruleDuplicateButton = new();
    private Button _ruleRemoveButton = new();
    private Button _ruleUpButton = new();
    private Button _ruleDownButton = new();

    private void InitializeAppRulesTab(TabPage page, Panel p)
    {
        p.AutoScrollMinSize = new Size(790, 580);
        AddLabel(p, "App rules — apply levels while an app is the foreground window, is running, or is fullscreen.\nMatch order per display: foreground app > fullscreen rule > running app. Within a tier: individual display > linked group > All displays; then rule order below.", 0, 0, 770, 60, color: SystemColors.GrayText);

        _rulesList.SetBounds(0, 70, 780, 382);
        _rulesList.IntegralHeight = false;
        _rulesList.SelectedIndexChanged += (_, _) => UpdateRuleButtons();
        _rulesList.DoubleClick += (_, _) => EditSelectedRule();
        p.Controls.Add(_rulesList);

        AddButton(p, "Add rule", 0, 464, 110, 32, (_, _) => AddRule());
        _ruleEditButton = AddButton(p, "Edit", 116, 464, 90, 32, (_, _) => EditSelectedRule());
        _ruleDuplicateButton = AddButton(p, "Duplicate", 212, 464, 94, 32, (_, _) => DuplicateSelectedRule());
        _ruleRemoveButton = AddButton(p, "Remove", 312, 464, 90, 32, (_, _) => RemoveSelectedRule());
        _ruleUpButton = AddButton(p, "Move up", 420, 464, 90, 32, (_, _) => MoveSelectedRule(-1));
        _ruleDownButton = AddButton(p, "Move down", 516, 464, 96, 32, (_, _) => MoveSelectedRule(1));

        AddLabel(p, "When the app closes or stops matching, active schedules or your underlying levels take over. A trigger's brightness cap still applies underneath app rules.\nManual adjustments pause the affected controls on the display until you choose Resume automation.", 0, 508, 770, 60, color: SystemColors.GrayText);
    }

    private void RefreshAppRulesList(string? selectId = null)
    {
        selectId ??= (_rulesList.SelectedItem as RuleListItem)?.Rule.Id;
        _rulesList.Items.Clear();
        foreach (var rule in _draft.AppRules)
        {
            _rulesList.Items.Add(new RuleListItem { Rule = rule, Text = RuleSummary(rule) });
            if (rule.Id == selectId) _rulesList.SelectedIndex = _rulesList.Items.Count - 1;
        }
        UpdateRuleButtons();
    }

    private string RuleSummary(AppRule rule)
    {
        string state = rule.Enabled ? "[On] " : "[Off]";
        string match;
        if (rule.FullscreenOnly)
        {
            string exe = string.IsNullOrWhiteSpace(rule.ExecutablePath) ? "any app" : System.IO.Path.GetFileName(rule.ExecutablePath);
            match = $"Fullscreen: {exe}" + (rule.HostOnly ? " · host display only" : "");
        }
        else
        {
            match = System.IO.Path.GetFileName(rule.ExecutablePath) + " (foreground / running)";
        }
        string levels = rule.Levels.UsePreset
            ? "Preset: " + (_draft.Presets.FirstOrDefault(p => p.Id == rule.Levels.PresetId)?.Name ?? "(missing preset)")
            : LevelsRules.DescribeLevels(rule.Levels, _draft);
        return $"{state} {DescribeScopeDraft(rule.TargetId)}  ·  {match}  ·  {levels}";
    }

    private void UpdateRuleButtons()
    {
        bool selected = _rulesList.SelectedItem is RuleListItem;
        _ruleEditButton.Enabled = selected;
        _ruleDuplicateButton.Enabled = selected;
        _ruleRemoveButton.Enabled = selected;
        _ruleUpButton.Enabled = selected && _rulesList.SelectedIndex > 0;
        _ruleDownButton.Enabled = selected && _rulesList.SelectedIndex < _rulesList.Items.Count - 1;
    }

    private void AddRule()
    {
        var rule = new AppRule
        {
            Id = NewId("ar_"),
            TargetId = Scopes.All,
            Enabled = true,
            FullscreenOnly = false,
            HostOnly = false,
            Levels = new LevelsData { IncludeBrightness = true, Brightness = 60, IncludeContrast = false, IncludeTemperature = false }
        };
        using var dialog = new AppRuleDialog(rule, _draft, _host.Displays.ActiveDisplays);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _draft.AppRules.Add(dialog.Result);
            RefreshAppRulesList(dialog.Result.Id);
        }
    }

    private void EditSelectedRule()
    {
        if (_rulesList.SelectedItem is not RuleListItem item) return;
        int index = _draft.AppRules.IndexOf(item.Rule);
        using var dialog = new AppRuleDialog(CloneAppRule(item.Rule), _draft, _host.Displays.ActiveDisplays);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            if (index >= 0) _draft.AppRules[index] = dialog.Result;
            RefreshAppRulesList(dialog.Result.Id);
        }
    }

    private void DuplicateSelectedRule()
    {
        if (_rulesList.SelectedItem is not RuleListItem item) return;
        int index = _draft.AppRules.IndexOf(item.Rule);
        var copy = CloneAppRule(item.Rule);
        copy.Id = NewId("ar_");
        _draft.AppRules.Insert(index + 1, copy);
        RefreshAppRulesList(copy.Id);
    }

    private void RemoveSelectedRule()
    {
        if (_rulesList.SelectedItem is not RuleListItem item) return;
        var answer = MessageBox.Show(this, "Remove this app rule?", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        _draft.AppRules.Remove(item.Rule);
        RefreshAppRulesList();
    }

    private void MoveSelectedRule(int direction)
    {
        if (_rulesList.SelectedItem is not RuleListItem item) return;
        int index = _draft.AppRules.IndexOf(item.Rule);
        int next = index + direction;
        if (index < 0 || next < 0 || next >= _draft.AppRules.Count) return;
        (_draft.AppRules[index], _draft.AppRules[next]) = (_draft.AppRules[next], _draft.AppRules[index]);
        RefreshAppRulesList(item.Rule.Id);
    }
}
