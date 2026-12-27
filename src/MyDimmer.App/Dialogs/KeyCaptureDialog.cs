using System.Windows.Forms;
using MyDimmer.Core;

namespace MyDimmer.App.Dialogs;

public sealed class KeyCaptureDialog : Form
{
    private readonly Label _hint = new();
    private readonly Label _preview = new();
    private readonly Button _cancelButton = new();

    public int CapturedModifiers { get; private set; }
    public int CapturedKey { get; private set; }

    public KeyCaptureDialog(string theme)
    {
        Text = "Record shortcut";
        Icon = UiTheme.CreateAppIcon();
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(460, 170);
        KeyPreview = true;

        _hint.Text = "Press the key combination you want to use.\nInclude at least one of Ctrl, Alt, Shift, or Win.";
        _hint.AutoSize = true;
        _hint.Location = new Point(16, 16);
        _preview.Text = "Waiting for keys...";
        _preview.Font = new Font(Font.FontFamily, 14f, FontStyle.Bold);
        _preview.AutoSize = true;
        _preview.Location = new Point(16, 76);
        _cancelButton.Text = "Cancel";
        _cancelButton.SetBounds(354, 124, 90, 32);
        _cancelButton.DialogResult = DialogResult.Cancel;
        Controls.AddRange(new Control[] { _hint, _preview, _cancelButton });
        CancelButton = _cancelButton;
        UiTheme.Apply(this, theme);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        e.SuppressKeyPress = true;
        Keys key = e.KeyCode & Keys.KeyCode;
        if (key == Keys.Escape && (Control.ModifierKeys & (Keys.Control | Keys.Alt | Keys.Shift)) == 0)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return;
        }
        if (HotkeyManager.IsModifierKey((int)key))
        {
            _preview.Text = "Modifier only — add a key";
            return;
        }
        int mods = 0;
        var modifiers = Control.ModifierKeys;
        if ((modifiers & Keys.Control) != 0) mods |= HotkeyManager.ModControl;
        if ((modifiers & Keys.Alt) != 0) mods |= HotkeyManager.ModAlt;
        if ((modifiers & Keys.Shift) != 0) mods |= HotkeyManager.ModShift;
        if ((NativeMethods.GetAsyncKeyState(0x5B) & 0x8000) != 0 || (NativeMethods.GetAsyncKeyState(0x5C) & 0x8000) != 0)
        {
            mods |= HotkeyManager.ModWin;
        }
        _preview.Text = HotkeyManager.FormatGesture(mods, (int)key);
        if (mods == 0)
        {
            _hint.Text = "Add at least one modifier: Ctrl, Alt, Shift, or Win.";
            return;
        }
        if (key == Keys.Enter)
        {
            _hint.Text = "Enter cannot be used as a global shortcut.";
            return;
        }
        if (mods == HotkeyManager.ModControl && key is Keys.C or Keys.V or Keys.X or Keys.S or Keys.A or Keys.Z or Keys.P)
        {
            _hint.Text = "Common shortcuts like Ctrl+C, Ctrl+V, and Ctrl+S are blocked.";
            return;
        }
        if (mods == HotkeyManager.ModAlt && key == Keys.F4)
        {
            _hint.Text = "Alt+F4 is reserved by Windows.";
            return;
        }
        CapturedModifiers = mods;
        CapturedKey = (int)key;
        DialogResult = DialogResult.OK;
        Close();
    }
}
