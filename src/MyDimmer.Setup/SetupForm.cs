namespace MyDimmer.Setup;

internal sealed class SetupForm : Form
{
    private static readonly Color WindowColor = Color.FromArgb(243, 244, 247);
    private static readonly Color CardColor = Color.White;
    private static readonly Color BorderColor = Color.FromArgb(224, 227, 236);
    private static readonly Color Accent = Color.FromArgb(61, 99, 245);
    private static readonly Color AccentHover = Color.FromArgb(48, 84, 224);
    private static readonly Color TextColor = Color.FromArgb(24, 28, 42);
    private static readonly Color MutedColor = Color.FromArgb(108, 116, 138);
    private static readonly Color SuccessColor = Color.FromArgb(22, 140, 86);

    private readonly TextBox _dirBox = new();
    private readonly Button _browseButton = new();
    private readonly CheckBox _desktopCheck = new();
    private readonly CheckBox _launchCheck = new();
    private readonly ProgressBar _progress = new();
    private readonly Label _status = new();
    private readonly Button _installButton = new();
    private readonly Button _cancelButton = new();
    private readonly Icon? _windowIcon;
    private readonly Icon? _headerIcon;

    private bool _installing;
    private bool _installed;
    private bool _launchAfter;
    private InstallResult? _result;

    public SetupForm(SetupOptions options)
    {
        Text = $"MyDimmer {Installer.Version} Setup";
        _windowIcon = LoadIcon(32);
        _headerIcon = LoadIcon(48);
        if (_windowIcon != null) Icon = _windowIcon;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9f);
        BackColor = WindowColor;
        ClientSize = new Size(540, 382);

        var iconBox = new PictureBox
        {
            Bounds = new Rectangle(24, 18, 48, 48),
            BackColor = WindowColor,
            SizeMode = PictureBoxSizeMode.CenterImage,
            Image = _headerIcon?.ToBitmap()
        };
        var title = new Label
        {
            Text = "MyDimmer Setup",
            Font = new Font("Segoe UI", 16f, FontStyle.Bold),
            ForeColor = TextColor,
            BackColor = WindowColor,
            AutoSize = false,
            Bounds = new Rectangle(86, 14, 420, 32),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var subtitle = new Label
        {
            Text = $"Version {Installer.Version} · Eye-friendly display dimmer",
            Font = new Font("Segoe UI", 9f),
            ForeColor = MutedColor,
            BackColor = WindowColor,
            AutoSize = false,
            Bounds = new Rectangle(87, 46, 420, 22),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var card = new Panel
        {
            Bounds = new Rectangle(20, 86, 500, 190),
            BackColor = CardColor
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(BorderColor);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };
        var folderLabel = new Label
        {
            Text = "Install folder",
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = TextColor,
            BackColor = CardColor,
            AutoSize = false,
            Bounds = new Rectangle(16, 12, 300, 22),
            TextAlign = ContentAlignment.MiddleLeft
        };
        _dirBox.Bounds = new Rectangle(16, 36, 392, 26);
        _dirBox.Font = new Font("Segoe UI", 9.25f);
        _dirBox.Text = options.InstallDir;
        _dirBox.BorderStyle = BorderStyle.FixedSingle;
        _browseButton.Text = "Browse...";
        _browseButton.Bounds = new Rectangle(414, 35, 70, 28);
        _browseButton.FlatStyle = FlatStyle.Flat;
        _browseButton.FlatAppearance.BorderColor = BorderColor;
        _browseButton.BackColor = CardColor;
        _browseButton.ForeColor = TextColor;
        _browseButton.Cursor = Cursors.Hand;
        _browseButton.Click += BrowseButton_Click;

        _desktopCheck.Text = "Create a Desktop shortcut";
        _desktopCheck.Checked = options.DesktopShortcut;
        _desktopCheck.Bounds = new Rectangle(14, 78, 360, 24);
        _desktopCheck.BackColor = CardColor;
        _desktopCheck.ForeColor = TextColor;
        _launchCheck.Text = "Launch MyDimmer after installing";
        _launchCheck.Checked = options.Launch;
        _launchCheck.Bounds = new Rectangle(14, 106, 360, 24);
        _launchCheck.BackColor = CardColor;
        _launchCheck.ForeColor = TextColor;

        var hint = new Label
        {
            Text = "Per-user install — no administrator rights needed.\nExisting settings in %LOCALAPPDATA%\\MyDimmer are kept.",
            Font = new Font("Segoe UI", 8.25f),
            ForeColor = MutedColor,
            BackColor = CardColor,
            AutoSize = false,
            Bounds = new Rectangle(16, 142, 468, 38),
            TextAlign = ContentAlignment.MiddleLeft
        };
        card.Controls.AddRange(new Control[] { folderLabel, _dirBox, _browseButton, _desktopCheck, _launchCheck, hint });

        _progress.Bounds = new Rectangle(20, 292, 500, 10);
        _progress.Minimum = 0;
        _progress.Maximum = 100;
        _progress.Style = ProgressBarStyle.Continuous;
        _progress.Visible = false;

        _status.Bounds = new Rectangle(20, 306, 500, 20);
        _status.Font = new Font("Segoe UI", 8.5f);
        _status.ForeColor = MutedColor;
        _status.BackColor = WindowColor;
        _status.AutoSize = false;
        _status.TextAlign = ContentAlignment.MiddleLeft;

        _cancelButton.Text = "Cancel";
        _cancelButton.Bounds = new Rectangle(282, 336, 92, 34);
        _cancelButton.FlatStyle = FlatStyle.Flat;
        _cancelButton.FlatAppearance.BorderColor = BorderColor;
        _cancelButton.FlatAppearance.BorderSize = 1;
        _cancelButton.BackColor = CardColor;
        _cancelButton.ForeColor = TextColor;
        _cancelButton.Font = new Font("Segoe UI", 9.5f);
        _cancelButton.Cursor = Cursors.Hand;
        _cancelButton.Click += (_, _) => Close();

        _installButton.Text = "Install";
        _installButton.Bounds = new Rectangle(384, 336, 136, 34);
        _installButton.FlatStyle = FlatStyle.Flat;
        _installButton.FlatAppearance.BorderSize = 0;
        _installButton.BackColor = Accent;
        _installButton.ForeColor = Color.White;
        _installButton.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _installButton.Cursor = Cursors.Hand;
        _installButton.Click += InstallButton_Click;
        _installButton.MouseEnter += (_, _) => { if (_installButton.Enabled) _installButton.BackColor = AccentHover; };
        _installButton.MouseLeave += (_, _) => _installButton.BackColor = Accent;

        Controls.AddRange(new Control[] { iconBox, title, subtitle, card, _progress, _status, _cancelButton, _installButton });
        AcceptButton = _installButton;
        CancelButton = _cancelButton;
        ActiveControl = _installButton;
    }

    private static Icon? LoadIcon(int size)
    {
        try
        {
            using var stream = typeof(SetupForm).Assembly.GetManifestResourceStream("MyDimmer.Setup.app.ico");
            if (stream != null) return new Icon(stream, new Size(size, size));
        }
        catch
        {
        }
        try
        {
            return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            return null;
        }
    }

    private void BrowseButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose the MyDimmer install folder",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
            SelectedPath = Directory.Exists(_dirBox.Text) ? _dirBox.Text : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _dirBox.Text = dialog.SelectedPath;
        }
    }

    private async void InstallButton_Click(object? sender, EventArgs e)
    {
        if (_installed)
        {
            if (_launchAfter && _result != null)
            {
                try
                {
                    Installer.Launch(_result.AppPath, Path.GetDirectoryName(_result.AppPath)!);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "MyDimmer is installed, but it could not be launched:\n\n" + ex.Message, "MyDimmer Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            Close();
            return;
        }
        if (_installing) return;

        string dir;
        try
        {
            dir = Path.GetFullPath(_dirBox.Text.Trim());
            Installer.ValidateInstallDir(dir);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "MyDimmer Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _dirBox.Text = dir;

        var options = new SetupOptions
        {
            InstallDir = dir,
            DesktopShortcut = _desktopCheck.Checked,
            Launch = _launchCheck.Checked
        };
        SetInputsEnabled(false);
        _installing = true;
        _progress.Visible = true;
        _progress.Value = 5;
        _status.ForeColor = MutedColor;
        _status.Text = "Preparing...";
        _installButton.Enabled = false;
        _cancelButton.Enabled = false;

        try
        {
            var result = await Task.Run(() => Installer.Install(options, ReportProgress));
            _result = result;
            _installed = true;
            _installing = false;
            _launchAfter = options.Launch;
            _progress.Value = 100;
            _status.ForeColor = SuccessColor;
            _status.Text = "MyDimmer is installed.";
            _installButton.Text = "Finish";
            _installButton.Enabled = true;
            _cancelButton.Visible = false;
            AcceptButton = _installButton;
        }
        catch (Exception ex)
        {
            _installing = false;
            _progress.Visible = false;
            _status.Text = "";
            SetInputsEnabled(true);
            _installButton.Enabled = true;
            _cancelButton.Enabled = true;
            MessageBox.Show(this, "Installation failed:\n\n" + ex.Message, "MyDimmer Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ReportProgress(int percent, string message)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(new Action(() => ReportProgress(percent, message)));
            }
            catch
            {
            }
            return;
        }
        _progress.Value = Math.Clamp(percent, 0, 100);
        _status.Text = message;
    }

    private void SetInputsEnabled(bool enabled)
    {
        _dirBox.Enabled = enabled;
        _browseButton.Enabled = enabled;
        _desktopCheck.Enabled = enabled;
        _launchCheck.Enabled = enabled;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_installing)
        {
            e.Cancel = true;
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _windowIcon?.Dispose();
            _headerIcon?.Dispose();
        }
        base.Dispose(disposing);
    }
}
