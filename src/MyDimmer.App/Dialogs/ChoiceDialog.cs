using MyDimmer.Core;

namespace MyDimmer.App.Dialogs;

public sealed class ChoiceDialog : Form
{
    private readonly ListBox _list = new();
    private readonly Button _okButton = new();
    private readonly Button _cancelButton = new();

    public ScopeItem? Result { get; private set; }

    public ChoiceDialog(string title, string prompt, IReadOnlyList<ScopeItem> options, string theme)
    {
        Text = title;
        Icon = UiTheme.CreateAppIcon();
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(440, 340);

        var label = new Label { Text = prompt, AutoSize = false, Location = new Point(14, 14), Size = new Size(410, 36) };
        _list.SetBounds(14, 56, 412, 220);
        _list.IntegralHeight = false;
        foreach (var option in options) _list.Items.Add(option);
        if (_list.Items.Count > 0) _list.SelectedIndex = 0;
        _list.DoubleClick += (_, _) => Confirm();

        _okButton.Text = "OK";
        _okButton.SetBounds(238, 290, 90, 34);
        _okButton.Click += (_, _) => Confirm();
        _cancelButton.Text = "Cancel";
        _cancelButton.SetBounds(334, 290, 90, 34);
        _cancelButton.DialogResult = DialogResult.Cancel;
        Controls.AddRange(new Control[] { label, _list, _okButton, _cancelButton });
        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        UiTheme.Apply(this, theme);
    }

    private void Confirm()
    {
        if (_list.SelectedItem is not ScopeItem item) return;
        Result = item;
        DialogResult = DialogResult.OK;
        Close();
    }
}
