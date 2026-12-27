using MyDimmer.App.Controls;
using MyDimmer.Core;

namespace MyDimmer.App.Dialogs;

public sealed class AppRuleDialog : Form
{
    private readonly AppRule _source;
    private readonly ComboBox _targetCombo = new();
    private readonly CheckBox _enabledCheck = new();
    private readonly TextBox _pathBox = new();
    private readonly Button _browseButton = new();
    private readonly CheckBox _fullscreenCheck = new();
    private readonly CheckBox _hostOnlyCheck = new();
    private readonly Button _detectButton = new();
    private readonly LevelsEditor _levelsEditor;
    private readonly Button _okButton = new();
    private readonly Button _cancelButton = new();

    public AppRule Result { get; private set; } = new();

    public AppRuleDialog(AppRule rule, AppSettings settings, IReadOnlyList<DisplayRuntime> activeDisplays)
    {
        _source = rule;
        _levelsEditor = new LevelsEditor(settings);
        Text = rule.FullscreenOnly ? "Fullscreen app rule" : "App rule";
        Icon = UiTheme.CreateAppIcon();
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(580, 560);

        var scopeLabel = new Label { Text = "Applies to", AutoSize = true, Location = new Point(14, 14) };
        _targetCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _targetCombo.SetBounds(14, 36, 550, 28);
        ScopeHelper.Populate(_targetCombo, ScopeHelper.Build(settings, activeDisplays, true, rule.TargetId), rule.TargetId);

        _enabledCheck.Text = "Rule is on";
        _enabledCheck.AutoSize = true;
        _enabledCheck.Location = new Point(14, 76);
        _enabledCheck.Checked = rule.Enabled;

        var pathLabel = new Label { Text = "Application executable (leave blank only for a fullscreen rule that matches any app)", AutoSize = true, Location = new Point(14, 104) };
        _pathBox.SetBounds(14, 126, 444, 28);
        _pathBox.Text = rule.ExecutablePath;
        _pathBox.PlaceholderText = @"C:\Program Files\App\app.exe";
        _browseButton.Text = "Browse...";
        _browseButton.SetBounds(464, 125, 100, 30);
        _browseButton.Click += (_, _) => Browse();

        _fullscreenCheck.Text = "Fullscreen rule — apply when this app (or any app if path is blank) is fullscreen";
        _fullscreenCheck.AutoSize = true;
        _fullscreenCheck.Location = new Point(14, 164);
        _fullscreenCheck.Checked = rule.FullscreenOnly;
        _fullscreenCheck.CheckedChanged += (_, _) => UpdateOptionState();

        _hostOnlyCheck.Text = "Only the display showing the fullscreen app (host display only)";
        _hostOnlyCheck.AutoSize = true;
        _hostOnlyCheck.Location = new Point(34, 190);
        _hostOnlyCheck.Checked = rule.HostOnly;

        _detectButton.Text = "Detect fullscreen now";
        _detectButton.SetBounds(14, 222, 170, 30);
        _detectButton.Click += (_, _) => DetectFullscreen();
        var detectHint = new Label
        {
            Text = "Fills the path with the app currently covering a display.",
            AutoSize = true,
            Location = new Point(194, 229),
            ForeColor = SystemColors.GrayText
        };

        _levelsEditor.SetBounds(14, 264, 552, 178);
        _levelsEditor.LoadLevels(rule.Levels);

        _okButton.Text = "OK";
        _okButton.SetBounds(368, 510, 90, 34);
        _okButton.Click += (_, _) => Confirm();
        _cancelButton.Text = "Cancel";
        _cancelButton.SetBounds(464, 510, 90, 34);
        _cancelButton.DialogResult = DialogResult.Cancel;

        Controls.AddRange(new Control[]
        {
            scopeLabel, _targetCombo, _enabledCheck, pathLabel, _pathBox, _browseButton,
            _fullscreenCheck, _hostOnlyCheck, _detectButton, detectHint, _levelsEditor, _okButton, _cancelButton
        });
        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        UpdateOptionState();
        UiTheme.Apply(this, settings.General.Theme);
    }

    private void UpdateOptionState()
    {
        _hostOnlyCheck.Enabled = _fullscreenCheck.Checked;
    }

    private void Browse()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose an application",
            Filter = "Applications (*.exe)|*.exe|Shortcuts (*.lnk)|*.lnk|All files (*.*)|*.*",
            CheckFileExists = true
        };
        if (File.Exists(_pathBox.Text)) dialog.InitialDirectory = Path.GetDirectoryName(_pathBox.Text);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _pathBox.Text = dialog.FileName;
        }
    }

    private void DetectFullscreen()
    {
        string? exe = FullscreenDetector.DetectFullscreenExecutable();
        if (string.IsNullOrWhiteSpace(exe))
        {
            MessageBox.Show(this, "No fullscreen application was detected. Open the game or video in fullscreen, then try again. You can also browse to the executable manually.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _pathBox.Text = exe;
        _fullscreenCheck.Checked = true;
        UpdateOptionState();
    }

    private void Confirm()
    {
        string path = _pathBox.Text.Trim().Trim('"');
        if (!_fullscreenCheck.Checked && path.Length == 0)
        {
            MessageBox.Show(this, "Choose an application executable, or turn on Fullscreen rule for a fullscreen-only rule.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!_levelsEditor.ValidateLevels(out string? error))
        {
            MessageBox.Show(this, error, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (path.Length > 0 && path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "Shortcuts (.lnk) are not resolved in this MVP. Choose the real .exe file instead.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (path.Length > 0)
        {
            path = RuleEngine.NormalizePath(path);
            if (!File.Exists(path))
            {
                var answer = MessageBox.Show(this, $"The file does not exist:\n{path}\n\nSave it anyway?", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return;
            }
        }
        var levels = new LevelsData();
        _levelsEditor.SaveLevels(levels);
        Result = new AppRule
        {
            Id = _source.Id,
            TargetId = ScopeHelper.SelectedId(_targetCombo) ?? Scopes.All,
            Enabled = _enabledCheck.Checked,
            ExecutablePath = path,
            FullscreenOnly = _fullscreenCheck.Checked,
            HostOnly = _fullscreenCheck.Checked && _hostOnlyCheck.Checked,
            Levels = levels
        };
        DialogResult = DialogResult.OK;
        Close();
    }
}
