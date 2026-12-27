using System.ComponentModel;
using System.Drawing.Drawing2D;
using MyDimmer.Core;

namespace MyDimmer.App.Controls;

public interface IThemedControl
{
    void ApplyTheme(ThemePalette palette);
}

public sealed class CardPanel : Panel, IThemedControl
{
    private ThemePalette _palette = UiTheme.Current;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get; set; } = 16;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool DrawBorder { get; set; } = true;

    public CardPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _palette = palette;
        BackColor = palette.WindowBack;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Color parent = Parent?.BackColor ?? _palette.WindowBack;
        if (parent == Color.Transparent) parent = _palette.WindowBack;
        using var brush = new SolidBrush(parent);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = UiTheme.RoundedRect(rect, CornerRadius);
        using var fill = new SolidBrush(_palette.PanelBack);
        e.Graphics.FillPath(fill, path);
        if (DrawBorder)
        {
            using var pen = new Pen(UiTheme.Blend(_palette.Border, _palette.PanelBack, 0.45));
            e.Graphics.DrawPath(pen, path);
        }
    }
}

public enum ButtonVariant
{
    Primary,
    Secondary,
    Ghost,
    Danger
}

public sealed class PillButton : Control, IThemedControl
{
    private ThemePalette _palette = UiTheme.Current;
    private bool _hover;
    private bool _pressed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ButtonVariant Variant { get; set; } = ButtonVariant.Secondary;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get; set; } = 10;

    public PillButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.StandardClick | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        Size = new Size(96, 34);
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _palette = palette;
        ForeColor = palette.Fore;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new SolidBrush(UiTheme.SurfaceFor(this, _palette));
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color surface = UiTheme.SurfaceFor(this, _palette);
        Color back;
        Color fore;
        Color border;
        switch (Variant)
        {
            case ButtonVariant.Primary:
                back = _pressed ? UiTheme.Blend(_palette.Accent, Color.Black, 0.85) : _hover ? _palette.AccentHover : _palette.Accent;
                fore = Color.White;
                border = back;
                break;
            case ButtonVariant.Ghost:
                back = _hover || _pressed ? _palette.ButtonHover : surface;
                fore = _hover ? _palette.Fore : _palette.MutedFore;
                border = _hover ? _palette.Border : surface;
                break;
            case ButtonVariant.Danger:
                back = _pressed ? UiTheme.Blend(_palette.Danger, Color.Black, 0.85) : _palette.Danger;
                fore = Color.White;
                border = back;
                break;
            default:
                back = _hover || _pressed ? _palette.ButtonHover : _palette.ButtonBack;
                fore = _palette.Fore;
                border = _palette.Border;
                break;
        }
        if (!Enabled)
        {
            back = UiTheme.Blend(back, surface, 0.45);
            fore = UiTheme.Blend(fore, surface, 0.45);
            border = UiTheme.Blend(border, surface, 0.35);
        }
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = UiTheme.RoundedRect(rect, CornerRadius);
        using var fill = new SolidBrush(back);
        e.Graphics.FillPath(fill, path);
        if (Variant != ButtonVariant.Ghost)
        {
            using var pen = new Pen(border);
            e.Graphics.DrawPath(pen, path);
        }
        var textRect = new Rectangle(8, 0, Math.Max(0, Width - 16), Height);
        TextRenderer.DrawText(e.Graphics, Text, Font, textRect, fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues)
        {
            using var focusPen = new Pen(UiTheme.Blend(_palette.Accent, back, 0.65)) { DashStyle = DashStyle.Dot };
            var focusRect = Rectangle.Inflate(rect, -3, -3);
            using var focusPath = UiTheme.RoundedRect(focusRect, Math.Max(2, CornerRadius - 2));
            e.Graphics.DrawPath(focusPen, focusPath);
        }
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled)
        {
            Focus();
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool click = _pressed && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location);
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
        if (click && Enabled) OnClick(EventArgs.Empty);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture && _pressed)
        {
            _pressed = false;
            Invalidate();
        }
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Enabled && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
        {
            e.Handled = true;
            OnClick(EventArgs.Empty);
            return;
        }
        base.OnKeyDown(e);
    }
}

public enum ChipTone
{
    Neutral,
    Accent,
    Success,
    Warning,
    Danger
}

public sealed class StatusChip : Control, IThemedControl
{
    private ThemePalette _palette = UiTheme.Current;
    private ChipTone _tone = ChipTone.Neutral;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ChipTone Tone
    {
        get => _tone;
        set
        {
            if (_tone == value) return;
            _tone = value;
            Invalidate();
        }
    }

    public StatusChip()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        TabStop = false;
        Height = 30;
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _palette = palette;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new SolidBrush(UiTheme.SurfaceFor(this, _palette));
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color toneColor = _tone switch
        {
            ChipTone.Accent => _palette.Accent,
            ChipTone.Success => UiTheme.SuccessColor,
            ChipTone.Warning => UiTheme.WarmColor,
            ChipTone.Danger => _palette.Danger,
            _ => _palette.MutedFore
        };
        Color back = _tone == ChipTone.Neutral
            ? _palette.ButtonBack
            : UiTheme.Blend(toneColor, _palette.PanelBack, 0.16);
        Color border = _tone == ChipTone.Neutral
            ? UiTheme.Blend(_palette.Border, _palette.PanelBack, 0.45)
            : UiTheme.Blend(toneColor, _palette.PanelBack, 0.32);
        Color fore = _tone == ChipTone.Neutral ? _palette.MutedFore : toneColor;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = UiTheme.RoundedRect(rect, Math.Max(4, Height / 2));
        using var fill = new SolidBrush(back);
        e.Graphics.FillPath(fill, path);
        using var pen = new Pen(border);
        e.Graphics.DrawPath(pen, path);
        using var dotBrush = new SolidBrush(fore);
        int dotSize = 6;
        int dotX = 11;
        int dotY = (Height - dotSize) / 2;
        e.Graphics.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);
        var textRect = new Rectangle(dotX + dotSize + 6, 0, Math.Max(0, Width - (dotX + dotSize + 6) - 8), Height);
        TextRenderer.DrawText(e.Graphics, Text, Font, textRect, fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }
}

public sealed class ModernSlider : Control, IThemedControl
{
    private ThemePalette _palette = UiTheme.Current;
    private int _minimum;
    private int _maximum = 100;
    private int _value = 100;
    private bool _dragging;
    private bool _hover;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool TemperatureGradient { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowCenterMark { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SmallChange { get; set; } = 1;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int WheelStep { get; set; } = 5;

    public event EventHandler? ValueChanged;
    public event EventHandler? DragStarted;
    public event EventHandler? DragEnded;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Minimum
    {
        get => _minimum;
        set
        {
            if (_maximum < value) _maximum = value;
            _minimum = value;
            if (_value < _minimum) _value = _minimum;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum
    {
        get => _maximum;
        set
        {
            if (_minimum > value) _minimum = value;
            _maximum = value;
            if (_value > _maximum) _value = _maximum;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            int clamped = Math.Clamp(value, _minimum, _maximum);
            if (_value == clamped) return;
            _value = clamped;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ModernSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Height = 30;
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _palette = palette;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new SolidBrush(UiTheme.SurfaceFor(this, _palette));
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    private float TrackLeft => 10f;
    private float TrackRight => Math.Max(TrackLeft + 1f, Width - 10f);
    private float ThumbX => TrackLeft + (float)((Value - Minimum) / (double)Math.Max(1, Maximum - Minimum)) * (TrackRight - TrackLeft);
    private float CenterY => Height / 2f;

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color surface = UiTheme.SurfaceFor(this, _palette);
        float left = TrackLeft;
        float right = TrackRight;
        float cy = CenterY;
        float trackH = 6f;
        var trackRect = new RectangleF(left, cy - trackH / 2f, right - left, trackH);
        using (var trackPath = UiTheme.RoundedRect(Rectangle.Round(trackRect), 4))
        {
            if (TemperatureGradient)
            {
                using var gradient = new LinearGradientBrush(new RectangleF(left, cy - trackH / 2f, Math.Max(1f, right - left), trackH),
                    UiTheme.WarmColor, UiTheme.CoolColor, LinearGradientMode.Horizontal);
                var blend = new ColorBlend(3)
                {
                    Colors = new[] { UiTheme.WarmColor, UiTheme.Blend(_palette.Border, _palette.Fore, 0.55), UiTheme.CoolColor },
                    Positions = new[] { 0f, 0.5f, 1f }
                };
                gradient.InterpolationColors = blend;
                e.Graphics.FillPath(gradient, trackPath);
                if (!Enabled)
                {
                    using var disabledBrush = new SolidBrush(UiTheme.Blend(surface, _palette.PanelBack, 0.55));
                    e.Graphics.FillPath(disabledBrush, trackPath);
                }
            }
            else
            {
                Color baseTrack = Enabled ? UiTheme.Blend(_palette.Border, _palette.PanelBack, 0.72) : UiTheme.Blend(_palette.Border, _palette.PanelBack, 0.35);
                using var baseBrush = new SolidBrush(baseTrack);
                e.Graphics.FillPath(baseBrush, trackPath);
                float fillRight = Math.Clamp(ThumbX, left + trackH, right);
                var fillRect = new RectangleF(left, cy - trackH / 2f, Math.Max(trackH, fillRight - left), trackH);
                using var fillPath = UiTheme.RoundedRect(Rectangle.Round(fillRect), 4);
                Color accent = Enabled ? _palette.Accent : UiTheme.Blend(_palette.Accent, surface, 0.45);
                using var fillBrush = new LinearGradientBrush(fillRect, UiTheme.Blend(accent, surface, 0.72), accent, LinearGradientMode.Horizontal);
                e.Graphics.FillPath(fillBrush, fillPath);
            }
        }
        if (ShowCenterMark)
        {
            float mid = (left + right) / 2f;
            using var markPen = new Pen(UiTheme.Blend(_palette.Fore, surface, 0.55), 1.2f);
            e.Graphics.DrawLine(markPen, mid, cy - 6f, mid, cy + 6f);
        }

        float tx = Math.Clamp(ThumbX, left, right);
        float radius = _dragging ? 9.5f : _hover ? 9f : 8f;
        using (var shadow = new SolidBrush(Color.FromArgb(45, 0, 0, 0)))
        {
            e.Graphics.FillEllipse(shadow, tx - radius + 0.5f, cy - radius + 1.5f, radius * 2f, radius * 2f);
        }
        Color thumbFill = Enabled ? (_palette.Dark ? Color.FromArgb(248, 250, 252) : Color.White) : UiTheme.Blend(surface, _palette.ButtonBack, 0.6);
        using (var thumbBrush = new SolidBrush(thumbFill))
        {
            e.Graphics.FillEllipse(thumbBrush, tx - radius, cy - radius, radius * 2f, radius * 2f);
        }
        Color ring = Enabled ? _palette.Accent : UiTheme.Blend(_palette.Accent, surface, 0.45);
        using (var ringPen = new Pen(ring, _dragging || Focused ? 3.2f : 2.6f))
        {
            e.Graphics.DrawEllipse(ringPen, tx - radius + 1.3f, cy - radius + 1.3f, radius * 2f - 2.6f, radius * 2f - 2.6f);
        }
        if (Focused && ShowFocusCues)
        {
            using var focusPen = new Pen(UiTheme.Blend(_palette.Accent, surface, 0.6)) { DashStyle = DashStyle.Dot };
            e.Graphics.DrawEllipse(focusPen, tx - radius - 3f, cy - radius - 3f, radius * 2f + 6f, radius * 2f + 6f);
        }
    }

    private void SetValueFromX(int x)
    {
        float ratio = (x - TrackLeft) / Math.Max(1f, TrackRight - TrackLeft);
        ratio = Math.Clamp(ratio, 0f, 1f);
        Value = Minimum + (int)Math.Round(ratio * (Maximum - Minimum));
    }

    private void EndDrag()
    {
        if (!_dragging) return;
        _dragging = false;
        if (Capture) Capture = false;
        Invalidate();
        DragEnded?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled) return;
        Focus();
        _dragging = true;
        Capture = true;
        DragStarted?.Invoke(this, EventArgs.Empty);
        SetValueFromX(e.X);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging && Enabled)
        {
            SetValueFromX(e.X);
            return;
        }
        bool hover = ClientRectangle.Contains(e.Location) && Enabled;
        if (hover != _hover)
        {
            _hover = hover;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && _dragging)
        {
            if (Enabled) SetValueFromX(e.X);
            EndDrag();
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture && _dragging) EndDrag();
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!Enabled) return;
        int delta = e.Delta > 0 ? WheelStep : -WheelStep;
        Value = Math.Clamp(Value + delta, Minimum, Maximum);
        base.OnMouseWheel(e);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End || base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Enabled)
        {
            int next = Value;
            switch (e.KeyCode)
            {
                case Keys.Left:
                case Keys.Down:
                    next -= SmallChange;
                    break;
                case Keys.Right:
                case Keys.Up:
                    next += SmallChange;
                    break;
                case Keys.PageDown:
                    next -= Math.Max(1, (Maximum - Minimum) / 10);
                    break;
                case Keys.PageUp:
                    next += Math.Max(1, (Maximum - Minimum) / 10);
                    break;
                case Keys.Home:
                    next = Minimum;
                    break;
                case Keys.End:
                    next = Maximum;
                    break;
                default:
                    base.OnKeyDown(e);
                    return;
            }
            e.Handled = true;
            Value = Math.Clamp(next, Minimum, Maximum);
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }
}

public sealed class ModernDropdown : Control, IThemedControl
{
    private ThemePalette _palette = UiTheme.Current;
    private readonly List<object> _items = new();
    private int _selectedIndex = -1;
    private bool _hover;
    private bool _open;
    private ContextMenuStrip? _menu;
    private readonly Font _menuRegularFont = new("Segoe UI", 9.5f, FontStyle.Regular);
    private readonly Font _menuBoldFont = new("Segoe UI", 9.5f, FontStyle.Bold);

    public event EventHandler? SelectedIndexChanged;

    public int Count => _items.Count;
    public object? SelectedItem => _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;
    public object? ItemAt(int index) => index >= 0 && index < _items.Count ? _items[index] : null;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int next = value < 0 || value >= _items.Count ? -1 : value;
            if (_selectedIndex == next) return;
            _selectedIndex = next;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ModernDropdown()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 10f, FontStyle.Regular);
        Height = 38;
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _palette = palette;
        Invalidate();
    }

    public void ClearItems()
    {
        if (_menu != null) _menu.Close();
        _items.Clear();
        _selectedIndex = -1;
        Invalidate();
    }

    public void AddItem(object item)
    {
        _items.Add(item);
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new SolidBrush(UiTheme.SurfaceFor(this, _palette));
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = UiTheme.RoundedRect(rect, 11);
        using var fill = new SolidBrush(_palette.InputBack);
        e.Graphics.FillPath(fill, path);
        Color borderColor = _hover || _open || Focused ? _palette.Accent : UiTheme.Blend(_palette.Border, _palette.PanelBack, 0.7);
        using var pen = new Pen(borderColor, _hover || _open || Focused ? 1.4f : 1f);
        e.Graphics.DrawPath(pen, path);
        string text = SelectedItem?.ToString() ?? "";
        Color fore = SelectedItem == null ? _palette.MutedFore : _palette.Fore;
        var textRect = new Rectangle(14, 0, Math.Max(0, Width - 44), Height);
        TextRenderer.DrawText(e.Graphics, text, Font, textRect, fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        float cx = Width - 20f;
        float cy = Height / 2f;
        using var chevronPen = new Pen(_palette.MutedFore, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        e.Graphics.DrawLines(chevronPen, new[] { new PointF(cx - 4f, cy - 2f), new PointF(cx, cy + 2.5f), new PointF(cx + 4f, cy - 2f) });
        if (Focused && ShowFocusCues)
        {
            using var focusPen = new Pen(UiTheme.Blend(_palette.Accent, _palette.InputBack, 0.65)) { DashStyle = DashStyle.Dot };
            using var focusPath = UiTheme.RoundedRect(Rectangle.Inflate(rect, -3, -3), 8);
            e.Graphics.DrawPath(focusPen, focusPath);
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && Enabled)
        {
            Focus();
            OpenMenu();
        }
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Enter or Keys.Space or Keys.Down or Keys.Up || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Enabled && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || (e.Alt && e.KeyCode == Keys.Down)))
        {
            e.Handled = true;
            OpenMenu();
            return;
        }
        if (Enabled && Count > 0 && e.KeyCode == Keys.Down && !_open)
        {
            e.Handled = true;
            SelectedIndex = (_selectedIndex + 1 + Count) % Count;
            return;
        }
        if (Enabled && Count > 0 && e.KeyCode == Keys.Up && !_open)
        {
            e.Handled = true;
            SelectedIndex = (_selectedIndex - 1 + Count) % Count;
            return;
        }
        base.OnKeyDown(e);
    }

    private void OpenMenu()
    {
        if (_menu != null)
        {
            _menu.Close();
            return;
        }
        if (_items.Count == 0) return;
        var menu = new ContextMenuStrip
        {
            BackColor = _palette.PanelBack,
            ForeColor = _palette.Fore,
            Renderer = new ThemedMenuRenderer(_palette),
            ShowCheckMargin = true,
            ShowImageMargin = false,
            Padding = new Padding(4, 4, 4, 4),
            DropShadowEnabled = true
        };
        for (int i = 0; i < _items.Count; i++)
        {
            int index = i;
            var item = new ToolStripMenuItem(_items[i]?.ToString() ?? "")
            {
                Checked = i == _selectedIndex,
                ForeColor = _palette.Fore,
                BackColor = _palette.PanelBack,
                Font = i == _selectedIndex ? _menuBoldFont : _menuRegularFont,
                Padding = new Padding(4, 4, 4, 4)
            };
            item.Click += (_, _) => SelectedIndex = index;
            menu.Items.Add(item);
        }
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_menu, menu))
            {
                _menu = null;
                _open = false;
                Invalidate();
            }
        };
        _menu = menu;
        _open = true;
        Invalidate();
        menu.Show(this, new Point(0, Height + 4));
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _menu?.Dispose();
            _menuRegularFont.Dispose();
            _menuBoldFont.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class ThemedMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly ThemePalette _palette;

        public ThemedMenuRenderer(ThemePalette palette) : base(new ThemedColorTable(palette))
        {
            _palette = palette;
            RoundedEdges = true;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var brush = new SolidBrush(_palette.PanelBack);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(UiTheme.Blend(_palette.Border, _palette.PanelBack, 0.7f));
            var rect = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            e.Graphics.DrawRectangle(pen, rect);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(4, e.Item.Bounds.Top, e.Item.Bounds.Width - 8, e.Item.Bounds.Height);
            if (e.Item.Selected)
            {
                using var path = UiTheme.RoundedRect(bounds, 6);
                using var brush = new SolidBrush(_palette.Accent);
                e.Graphics.FillPath(brush, path);
            }
            else if (!(e.Item.Owner is ContextMenuStrip))
            {
                using var brush = new SolidBrush(_palette.PanelBack);
                e.Graphics.FillRectangle(brush, bounds);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            bool isChecked = e.Item is ToolStripMenuItem menuItem && menuItem.Checked;
            e.TextColor = e.Item.Selected ? Color.White : (isChecked ? _palette.Accent : _palette.Fore);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = e.ImageRectangle;
            if (rect.IsEmpty) rect = new Rectangle(8, (e.Item.Height - 16) / 2, 16, 16);
            float cx = rect.Left + 2f;
            float cy = rect.Top + rect.Height / 2f;
            using var pen = new Pen(e.Item.Selected ? Color.White : _palette.Accent, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            e.Graphics.DrawLines(pen, new[] { new PointF(cx, cy), new PointF(cx + 4f, cy + 4f), new PointF(cx + 11f, cy - 4f) });
        }
    }

    private sealed class ThemedColorTable : ProfessionalColorTable
    {
        private readonly ThemePalette _palette;

        public ThemedColorTable(ThemePalette palette)
        {
            _palette = palette;
        }

        public override Color MenuBorder => _palette.Border;
        public override Color MenuItemBorder => _palette.Accent;
        public override Color MenuItemSelected => _palette.Accent;
        public override Color ToolStripDropDownBackground => _palette.PanelBack;
        public override Color ImageMarginGradientBegin => _palette.PanelBack;
        public override Color ImageMarginGradientMiddle => _palette.PanelBack;
        public override Color ImageMarginGradientEnd => _palette.PanelBack;
    }
}

public sealed class PresetCard : Control, IThemedControl
{
    private ThemePalette _palette = UiTheme.Current;
    private bool _hover;
    private bool _pressed;

    public Preset Preset { get; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Subtitle { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Badge { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ChipTone BadgeTone { get; set; } = ChipTone.Neutral;

    public PresetCard(Preset preset)
    {
        Preset = preset;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.StandardClick | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Height = 58;
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _palette = palette;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new SolidBrush(UiTheme.SurfaceFor(this, _palette));
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color surface = UiTheme.SurfaceFor(this, _palette);
        Color fillColor = _pressed
            ? UiTheme.Blend(_palette.Accent, _palette.PanelBack, 0.2)
            : _hover
                ? UiTheme.Blend(_palette.Accent, _palette.PanelBack, 0.12)
                : UiTheme.Blend(_palette.InputBack, _palette.PanelBack, 0.65);
        Color borderColor = _hover || Focused ? _palette.Accent : UiTheme.Blend(_palette.Border, _palette.PanelBack, 0.45);
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = UiTheme.RoundedRect(rect, 12))
        using (var fill = new SolidBrush(fillColor))
        using (var pen = new Pen(borderColor, _hover || Focused ? 1.4f : 1f))
        {
            e.Graphics.FillPath(fill, path);
            e.Graphics.DrawPath(pen, path);
        }

        var iconTile = new Rectangle(10, (Height - 36) / 2, 36, 36);
        using (var iconPath = UiTheme.RoundedRect(iconTile, 10))
        using (var iconBack = new SolidBrush(UiTheme.Blend(_palette.Accent, fillColor, 0.18)))
        {
            e.Graphics.FillPath(iconBack, iconPath);
        }
        using (var iconPen = new Pen(_palette.Accent, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        using (var iconBrush = new SolidBrush(_palette.Accent))
        {
            DrawIcon(e.Graphics, Preset.Icon, iconTile, iconPen, iconBrush);
        }

        int badgeWidth = 0;
        if (!string.IsNullOrWhiteSpace(Badge))
        {
            using var badgeFont = new Font("Segoe UI", 7.75f, FontStyle.Bold);
            var badgeTextSize = TextRenderer.MeasureText(e.Graphics, Badge, badgeFont, new Size(120, 20), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            badgeWidth = badgeTextSize.Width + 16;
            var badgeRect = new Rectangle(Width - badgeWidth - 10, 10, badgeWidth, 18);
            Color toneColor = BadgeTone switch
            {
                ChipTone.Accent => _palette.Accent,
                ChipTone.Success => UiTheme.SuccessColor,
                ChipTone.Warning => UiTheme.WarmColor,
                ChipTone.Danger => _palette.Danger,
                _ => _palette.MutedFore
            };
            Color badgeBack = BadgeTone == ChipTone.Neutral ? _palette.ButtonBack : UiTheme.Blend(toneColor, fillColor, 0.18);
            Color badgeFore = BadgeTone == ChipTone.Neutral ? _palette.MutedFore : toneColor;
            using var badgePath = UiTheme.RoundedRect(badgeRect, 8);
            using var badgeBrush = new SolidBrush(badgeBack);
            e.Graphics.FillPath(badgeBrush, badgePath);
            TextRenderer.DrawText(e.Graphics, Badge, badgeFont, badgeRect, badgeFore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        int textLeft = 56;
        int textRight = Width - 10 - (badgeWidth > 0 ? badgeWidth + 6 : 0);
        int textWidth = Math.Max(10, textRight - textLeft);
        using var titleFont = new Font("Segoe UI", 9.75f, FontStyle.Bold);
        using var subFont = new Font("Segoe UI", 8.25f, FontStyle.Regular);
        var titleRect = new Rectangle(textLeft, 8, textWidth, 20);
        TextRenderer.DrawText(e.Graphics, Preset.Name, titleFont, titleRect, _palette.Fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        var subRect = new Rectangle(textLeft, 29, Math.Max(10, Width - 10 - textLeft), 18);
        TextRenderer.DrawText(e.Graphics, Subtitle, subFont, subRect, _palette.MutedFore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues)
        {
            using var focusPen = new Pen(UiTheme.Blend(_palette.Accent, fillColor, 0.65)) { DashStyle = DashStyle.Dot };
            using var focusPath = UiTheme.RoundedRect(Rectangle.Inflate(rect, -3, -3), 9);
            e.Graphics.DrawPath(focusPen, focusPath);
        }
    }

    private static void DrawIcon(Graphics g, string key, Rectangle tile, Pen pen, Brush brush)
    {
        float cx = tile.Left + tile.Width / 2f;
        float cy = tile.Top + tile.Height / 2f;
        switch ((key ?? "").ToLowerInvariant())
        {
            case "eye":
            {
                using var path = new GraphicsPath();
                path.AddBezier(cx - 9f, cy, cx - 4f, cy - 7f, cx + 4f, cy - 7f, cx + 9f, cy);
                path.AddBezier(cx + 9f, cy, cx + 4f, cy + 7f, cx - 4f, cy + 7f, cx - 9f, cy);
                g.DrawPath(pen, path);
                g.FillEllipse(brush, cx - 2.6f, cy - 2.6f, 5.2f, 5.2f);
                break;
            }
            case "play":
            {
                var screen = new RectangleF(cx - 9f, cy - 7f, 18f, 14f);
                using var path = UiTheme.RoundedRect(Rectangle.Round(screen), 3);
                g.DrawPath(pen, path);
                g.FillPolygon(brush, new[] { new PointF(cx - 2.8f, cy - 3.4f), new PointF(cx - 2.8f, cy + 3.4f), new PointF(cx + 4.2f, cy) });
                break;
            }
            case "game":
            {
                var pad = new RectangleF(cx - 10f, cy - 6f, 20f, 12f);
                using var path = UiTheme.RoundedRect(Rectangle.Round(pad), 5);
                g.DrawPath(pen, path);
                g.DrawLine(pen, cx - 6.2f, cy, cx - 2.2f, cy);
                g.DrawLine(pen, cx - 4.2f, cy - 2f, cx - 4.2f, cy + 2f);
                g.FillEllipse(brush, cx + 2.2f, cy - 2.6f, 3f, 3f);
                g.FillEllipse(brush, cx + 5.6f, cy + 0.3f, 3f, 3f);
                break;
            }
            default:
            {
                g.DrawLine(pen, cx - 8f, cy - 5f, cx + 8f, cy - 5f);
                g.DrawLine(pen, cx - 8f, cy, cx + 8f, cy);
                g.DrawLine(pen, cx - 8f, cy + 5f, cx + 8f, cy + 5f);
                g.FillEllipse(brush, cx - 2f, cy - 7f, 4f, 4f);
                g.FillEllipse(brush, cx + 2f, cy - 2f, 4f, 4f);
                g.FillEllipse(brush, cx - 5f, cy + 3f, 4f, 4f);
                break;
            }
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            Focus();
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool click = _pressed && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location);
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
        if (click) OnClick(EventArgs.Empty);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture && _pressed)
        {
            _pressed = false;
            Invalidate();
        }
        base.OnMouseCaptureChanged(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
        {
            e.Handled = true;
            OnClick(EventArgs.Empty);
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }
}
