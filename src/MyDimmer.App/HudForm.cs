using MyDimmer.Core;

namespace MyDimmer.App;

public sealed class HudForm : Form
{
    private readonly Label _label = new();
    private readonly System.Windows.Forms.Timer _hideTimer = new();

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x00000080;
            return cp;
        }
    }

    public HudForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(28, 30, 36);
        AutoScaleMode = AutoScaleMode.None;
        Padding = new Padding(14, 8, 14, 8);

        _label.AutoSize = true;
        _label.ForeColor = Color.White;
        _label.BackColor = Color.Transparent;
        _label.Font = new Font("Segoe UI", 10f, FontStyle.Regular);
        _label.TextAlign = ContentAlignment.MiddleCenter;
        Controls.Add(_label);

        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            Hide();
        };
    }

    public void ShowMessage(string text, int seconds)
    {
        if (IsDisposed) return;
        _label.Text = text;
        using var g = CreateGraphics();
        Size textSize = TextRenderer.MeasureText(g, text, _label.Font);
        int width = Math.Max(180, textSize.Width + 36);
        int height = textSize.Height + 24;
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        Location = new Point(area.Right - width - 20, area.Bottom - height - 70);
        Size = new Size(width, height);
        if (!Visible) Show();
        BringToFront();
        _hideTimer.Stop();
        _hideTimer.Interval = Math.Clamp(seconds, 1, 15) * 1000;
        _hideTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _hideTimer.Dispose();
        base.Dispose(disposing);
    }
}
