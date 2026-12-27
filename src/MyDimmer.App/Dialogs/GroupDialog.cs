using MyDimmer.Core;

namespace MyDimmer.App.Dialogs;

public sealed class GroupDialog : Form
{
    private sealed class Entry
    {
        public string Id { get; init; } = "";
        public string Label { get; init; } = "";
        public override string ToString() => Label;
    }

    private readonly LinkedGroup? _existing;
    private readonly AppSettings _settings;
    private readonly TextBox _nameBox = new();
    private readonly CheckedListBox _displayList = new();
    private readonly Button _okButton = new();
    private readonly Button _cancelButton = new();

    public LinkedGroup Result { get; private set; } = new();

    public GroupDialog(LinkedGroup? existing, AppSettings settings, IReadOnlyList<DisplayRuntime> activeDisplays)
    {
        _existing = existing;
        _settings = settings;
        Text = existing == null ? "Add linked display group" : "Edit linked display group";
        Icon = UiTheme.CreateAppIcon();
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(440, 380);

        var nameLabel = new Label { Text = "Group name", AutoSize = true, Location = new Point(14, 14) };
        _nameBox.SetBounds(14, 36, 410, 28);
        _nameBox.Text = existing?.Name ?? "";
        _nameBox.PlaceholderText = "e.g. Desk, Side monitors";

        var listLabel = new Label { Text = "Displays in this group (move together as one target)", AutoSize = true, Location = new Point(14, 76) };
        _displayList.SetBounds(14, 98, 410, 200);
        _displayList.CheckOnClick = true;
        _displayList.IntegralHeight = false;

        var activeIds = activeDisplays.Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var entries = activeDisplays.Select(d => new Entry { Id = d.Id, Label = d.Label }).ToList();
        if (existing != null)
        {
            foreach (string id in existing.DisplayIds.Where(id => !activeIds.Contains(id)))
            {
                string label = settings.Displays.FirstOrDefault(d => d.Id == id)?.Label ?? id;
                entries.Add(new Entry { Id = id, Label = label + " (not connected)" });
            }
        }
        foreach (var entry in entries)
        {
            bool isChecked = existing?.DisplayIds.Contains(entry.Id, StringComparer.OrdinalIgnoreCase) == true;
            int index = _displayList.Items.Add(entry);
            _displayList.SetItemChecked(index, isChecked);
        }

        _okButton.Text = "OK";
        _okButton.SetBounds(238, 328, 90, 34);
        _okButton.Click += (_, _) => Confirm();
        _cancelButton.Text = "Cancel";
        _cancelButton.SetBounds(334, 328, 90, 34);
        _cancelButton.DialogResult = DialogResult.Cancel;

        Controls.AddRange(new Control[] { nameLabel, _nameBox, listLabel, _displayList, _okButton, _cancelButton });
        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        UiTheme.Apply(this, settings.General.Theme);
    }

    private void Confirm()
    {
        string name = _nameBox.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show(this, "Enter a group name.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _nameBox.Focus();
            return;
        }
        if (_settings.LinkedGroups.Any(g => !string.Equals(g.Id, _existing?.Id, StringComparison.OrdinalIgnoreCase) && string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "A group with that name already exists.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _nameBox.Focus();
            return;
        }
        var ids = new List<string>();
        for (int i = 0; i < _displayList.Items.Count; i++)
        {
            if (_displayList.GetItemChecked(i) && _displayList.Items[i] is Entry e) ids.Add(e.Id);
        }
        if (ids.Count == 0)
        {
            MessageBox.Show(this, "Select at least one display for the group.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Result = new LinkedGroup
        {
            Id = _existing?.Id ?? "grp_" + Guid.NewGuid().ToString("N")[..10],
            Name = name,
            DisplayIds = ids
        };
        DialogResult = DialogResult.OK;
        Close();
    }
}
