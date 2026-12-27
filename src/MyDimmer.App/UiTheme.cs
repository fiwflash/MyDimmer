using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using MyDimmer.App.Controls;

namespace MyDimmer.App;

public sealed class ThemePalette
{
    public string Name { get; init; } = "Light";
    public bool Dark { get; init; }
    public Color WindowBack { get; init; }
    public Color PanelBack { get; init; }
    public Color InputBack { get; init; }
    public Color Fore { get; init; }
    public Color MutedFore { get; init; }
    public Color Border { get; init; }
    public Color ButtonBack { get; init; }
    public Color ButtonHover { get; init; }
    public Color Accent { get; init; }
    public Color AccentHover { get; init; }
    public Color TabBack { get; init; }
    public Color TabSelectedBack { get; init; }
    public Color TabSelectedFore { get; init; }
    public Color Danger { get; init; }
}

public static class UiTheme
{
    public static readonly Color Accent = Color.FromArgb(64, 132, 224);
    public static readonly Color AccentDark = Color.FromArgb(48, 104, 190);
    public static readonly Color WarmColor = Color.FromArgb(232, 150, 60);
    public static readonly Color CoolColor = Color.FromArgb(100, 165, 235);
    public static readonly Color DangerColor = Color.FromArgb(190, 60, 55);
    public static readonly Color SuccessColor = Color.FromArgb(52, 168, 110);

    public static readonly ThemePalette LightPalette = new()
    {
        Name = "Light",
        Dark = false,
        WindowBack = Color.FromArgb(243, 244, 247),
        PanelBack = Color.FromArgb(255, 255, 255),
        InputBack = Color.White,
        Fore = Color.FromArgb(31, 35, 40),
        MutedFore = Color.FromArgb(100, 108, 120),
        Border = Color.FromArgb(205, 210, 218),
        ButtonBack = Color.FromArgb(246, 247, 249),
        ButtonHover = Color.FromArgb(233, 237, 243),
        Accent = Color.FromArgb(47, 111, 237),
        AccentHover = Color.FromArgb(36, 92, 204),
        TabBack = Color.FromArgb(235, 238, 243),
        TabSelectedBack = Color.White,
        TabSelectedFore = Color.FromArgb(28, 64, 140),
        Danger = Color.FromArgb(190, 60, 55)
    };

    public static readonly ThemePalette DarkPalette = new()
    {
        Name = "Dark",
        Dark = true,
        WindowBack = Color.FromArgb(30, 30, 32),
        PanelBack = Color.FromArgb(38, 38, 41),
        InputBack = Color.FromArgb(48, 48, 52),
        Fore = Color.FromArgb(238, 238, 240),
        MutedFore = Color.FromArgb(170, 172, 178),
        Border = Color.FromArgb(72, 72, 78),
        ButtonBack = Color.FromArgb(56, 56, 61),
        ButtonHover = Color.FromArgb(70, 70, 77),
        Accent = Color.FromArgb(64, 132, 224),
        AccentHover = Color.FromArgb(84, 150, 240),
        TabBack = Color.FromArgb(32, 32, 35),
        TabSelectedBack = Color.FromArgb(48, 48, 52),
        TabSelectedFore = Color.FromArgb(236, 240, 248),
        Danger = Color.FromArgb(220, 96, 90)
    };

    public static readonly ThemePalette MidnightPalette = new()
    {
        Name = "Midnight",
        Dark = true,
        WindowBack = Color.FromArgb(11, 18, 32),
        PanelBack = Color.FromArgb(17, 27, 46),
        InputBack = Color.FromArgb(24, 36, 60),
        Fore = Color.FromArgb(230, 238, 248),
        MutedFore = Color.FromArgb(143, 163, 191),
        Border = Color.FromArgb(36, 52, 79),
        ButtonBack = Color.FromArgb(26, 41, 66),
        ButtonHover = Color.FromArgb(36, 56, 90),
        Accent = Color.FromArgb(77, 163, 255),
        AccentHover = Color.FromArgb(110, 182, 255),
        TabBack = Color.FromArgb(14, 23, 40),
        TabSelectedBack = Color.FromArgb(24, 36, 60),
        TabSelectedFore = Color.FromArgb(214, 232, 255),
        Danger = Color.FromArgb(240, 110, 120)
    };

    public static readonly ThemePalette BotanicalForestPalette = new()
    {
        Name = "Botanical Forest",
        Dark = true,
        WindowBack = Color.FromArgb(15, 26, 20),
        PanelBack = Color.FromArgb(22, 36, 27),
        InputBack = Color.FromArgb(30, 48, 37),
        Fore = Color.FromArgb(232, 241, 233),
        MutedFore = Color.FromArgb(155, 179, 162),
        Border = Color.FromArgb(43, 68, 52),
        ButtonBack = Color.FromArgb(31, 51, 39),
        ButtonHover = Color.FromArgb(42, 70, 53),
        Accent = Color.FromArgb(91, 179, 122),
        AccentHover = Color.FromArgb(116, 201, 146),
        TabBack = Color.FromArgb(18, 31, 24),
        TabSelectedBack = Color.FromArgb(30, 48, 37),
        TabSelectedFore = Color.FromArgb(220, 242, 226),
        Danger = Color.FromArgb(230, 112, 106)
    };

    public static readonly ThemePalette BotanicalLightPalette = new()
    {
        Name = "Botanical Light",
        Dark = false,
        WindowBack = Color.FromArgb(239, 245, 238),
        PanelBack = Color.FromArgb(251, 253, 249),
        InputBack = Color.White,
        Fore = Color.FromArgb(30, 43, 34),
        MutedFore = Color.FromArgb(95, 117, 102),
        Border = Color.FromArgb(200, 216, 203),
        ButtonBack = Color.FromArgb(231, 240, 230),
        ButtonHover = Color.FromArgb(217, 231, 216),
        Accent = Color.FromArgb(47, 143, 91),
        AccentHover = Color.FromArgb(38, 120, 76),
        TabBack = Color.FromArgb(229, 238, 228),
        TabSelectedBack = Color.FromArgb(251, 253, 249),
        TabSelectedFore = Color.FromArgb(30, 90, 58),
        Danger = Color.FromArgb(186, 62, 56)
    };

    public static readonly ThemePalette DuskPalette = new()
    {
        Name = "Dusk",
        Dark = true,
        WindowBack = Color.FromArgb(26, 20, 36),
        PanelBack = Color.FromArgb(36, 27, 51),
        InputBack = Color.FromArgb(47, 36, 66),
        Fore = Color.FromArgb(242, 234, 248),
        MutedFore = Color.FromArgb(179, 163, 200),
        Border = Color.FromArgb(70, 54, 95),
        ButtonBack = Color.FromArgb(50, 38, 74),
        ButtonHover = Color.FromArgb(65, 49, 94),
        Accent = Color.FromArgb(224, 137, 90),
        AccentHover = Color.FromArgb(240, 160, 112),
        TabBack = Color.FromArgb(31, 23, 43),
        TabSelectedBack = Color.FromArgb(47, 36, 66),
        TabSelectedFore = Color.FromArgb(255, 232, 214),
        Danger = Color.FromArgb(236, 112, 120)
    };

    public static ThemePalette Current { get; private set; } = LightPalette;

    public static ThemePalette Resolve(string? theme)
    {
        if (string.IsNullOrWhiteSpace(theme) || theme == "System")
        {
            return SystemPrefersDark() ? DarkPalette : LightPalette;
        }
        return theme switch
        {
            "Light" => LightPalette,
            "Dark" => DarkPalette,
            "Midnight" => MidnightPalette,
            "Botanical Forest" => BotanicalForestPalette,
            "Botanical Light" => BotanicalLightPalette,
            "Dusk" => DuskPalette,
            _ => LightPalette
        };
    }

    private static bool SystemPrefersDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            object? value = key?.GetValue("AppsUseLightTheme");
            if (value is int i) return i == 0;
        }
        catch
        {
        }
        return false;
    }

    public static bool ResolveDark(string theme) => Resolve(theme).Dark;

    public static Color WindowBack(bool dark) => (dark ? DarkPalette : LightPalette).WindowBack;
    public static Color PanelBack(bool dark) => (dark ? DarkPalette : LightPalette).PanelBack;
    public static Color InputBack(bool dark) => (dark ? DarkPalette : LightPalette).InputBack;
    public static Color Fore(bool dark) => (dark ? DarkPalette : LightPalette).Fore;
    public static Color MutedFore(bool dark) => (dark ? DarkPalette : LightPalette).MutedFore;
    public static Color Border(bool dark) => (dark ? DarkPalette : LightPalette).Border;

    public static void Apply(Control root, string theme)
    {
        var palette = Resolve(theme);
        Current = palette;
        ApplyRecursive(root, palette);
        if (root is Form form)
        {
            ApplyTitleBar(form, palette.Dark);
        }
    }

    public static void ApplyTitleBar(Form form, bool dark)
    {
        void Set()
        {
            try
            {
                if (form.IsDisposed || !form.IsHandleCreated) return;
                int value = dark ? 1 : 0;
                int hr = DwmSetWindowAttribute(form.Handle, 20, ref value, sizeof(int));
                if (hr != 0)
                {
                    DwmSetWindowAttribute(form.Handle, 19, ref value, sizeof(int));
                }
                int corner = 2;
                DwmSetWindowAttribute(form.Handle, 33, ref corner, sizeof(int));
            }
            catch
            {
            }
        }
        if (form.IsHandleCreated) Set();
        else form.HandleCreated += (_, _) => Set();
    }

    private static void ApplyRecursive(Control control, ThemePalette palette)
    {
        bool dark = palette.Dark;
        if (control is IThemedControl themed)
        {
            themed.ApplyTheme(palette);
        }
        else if (control is Form form)
        {
            form.BackColor = palette.WindowBack;
            form.ForeColor = palette.Fore;
        }
        else if (control is Panel or FlowLayoutPanel or TableLayoutPanel or GroupBox or TabPage)
        {
            control.BackColor = palette.PanelBack;
            control.ForeColor = palette.Fore;
        }
        else if (control is TabControl tabs)
        {
            tabs.BackColor = palette.TabBack;
            tabs.ForeColor = palette.Fore;
            int widest = 0;
            foreach (TabPage page in tabs.TabPages)
            {
                widest = Math.Max(widest, TextRenderer.MeasureText(page.Text, tabs.Font).Width);
            }
            tabs.SizeMode = TabSizeMode.Fixed;
            tabs.ItemSize = new Size(Math.Clamp(widest + 30, 72, 190), 32);
            tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            tabs.DrawItem -= TabControl_DrawItem;
            tabs.DrawItem += TabControl_DrawItem;
        }
        else if (control is TextBox or ComboBox or NumericUpDown or ListBox or CheckedListBox or DateTimePicker or DomainUpDown)
        {
            control.BackColor = palette.InputBack;
            control.ForeColor = palette.Fore;
        }
        else if (control is Button or CheckBox or RadioButton or Label or LinkLabel)
        {
            control.ForeColor = palette.Fore;
            if (control is Button button)
            {
                button.BackColor = palette.ButtonBack;
                button.ForeColor = palette.Fore;
                button.FlatStyle = FlatStyle.Flat;
                button.UseVisualStyleBackColor = false;
                button.FlatAppearance.BorderColor = palette.Border;
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.MouseOverBackColor = palette.ButtonHover;
                button.FlatAppearance.MouseDownBackColor = palette.Accent;
            }
        }
        else if (control is TrackBar or ProgressBar)
        {
            control.BackColor = palette.PanelBack;
            control.ForeColor = palette.Fore;
        }
        else
        {
            control.ForeColor = palette.Fore;
        }

        if (control is CheckedListBox checkedListBox)
        {
            checkedListBox.DrawMode = DrawMode.OwnerDrawFixed;
            checkedListBox.ItemHeight = Math.Max(checkedListBox.ItemHeight, 20);
            checkedListBox.DrawItem -= CheckedListBox_DrawItem;
            checkedListBox.DrawItem += CheckedListBox_DrawItem;
            checkedListBox.Tag = dark;
        }
        else if (control is ListBox listBox)
        {
            listBox.DrawMode = DrawMode.OwnerDrawFixed;
            listBox.ItemHeight = Math.Max(listBox.ItemHeight, 20);
            listBox.DrawItem -= ListBox_DrawItem;
            listBox.DrawItem += ListBox_DrawItem;
            listBox.Tag = dark;
        }

        foreach (Control child in control.Controls)
        {
            ApplyRecursive(child, palette);
        }
    }

    private static void TabControl_DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not TabControl tabs || e.Index < 0 || e.Index >= tabs.TabPages.Count) return;
        var palette = Current;
        var page = tabs.TabPages[e.Index];
        bool selected = e.Index == tabs.SelectedIndex;
        Rectangle bounds = e.Bounds;
        using (var backBrush = new SolidBrush(selected ? palette.TabSelectedBack : palette.TabBack))
        {
            e.Graphics.FillRectangle(backBrush, bounds);
        }
        if (selected)
        {
            using var accentBrush = new SolidBrush(palette.Accent);
            e.Graphics.FillRectangle(accentBrush, bounds.Left + 8, bounds.Bottom - 3, Math.Max(4, bounds.Width - 16), 3);
        }
        Color textColor = selected ? palette.TabSelectedFore : palette.MutedFore;
        if (selected)
        {
            using var bold = new Font(tabs.Font, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, page.Text, bold, bounds, textColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        else
        {
            TextRenderer.DrawText(e.Graphics, page.Text, tabs.Font, bounds, textColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    private static void ListBox_DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ListBox listBox) return;
        DrawListItem(listBox, e, false);
    }

    private static void CheckedListBox_DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not CheckedListBox listBox) return;
        DrawListItem(listBox, e, true);
    }

    private static void DrawListItem(ListBox listBox, DrawItemEventArgs e, bool showCheck)
    {
        if (e.Index < 0) return;
        var palette = Current;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        Color back = selected ? palette.Accent : palette.InputBack;
        Color fore = selected ? Color.White : palette.Fore;
        using var backBrush = new SolidBrush(back);
        e.Graphics.FillRectangle(backBrush, e.Bounds);
        int x = e.Bounds.Left + 4;
        if (showCheck && listBox is CheckedListBox checkedListBox)
        {
            bool isChecked = checkedListBox.GetItemChecked(e.Index);
            var boxRect = new Rectangle(e.Bounds.Left + 3, e.Bounds.Top + (e.Bounds.Height - 13) / 2, 13, 13);
            using var pen = new Pen(selected ? Color.White : palette.Border);
            e.Graphics.DrawRectangle(pen, boxRect);
            if (isChecked)
            {
                using var checkPen = new Pen(selected ? Color.White : palette.Accent, 2f);
                e.Graphics.DrawLines(checkPen, new[]
                {
                    new Point(boxRect.Left + 2, boxRect.Top + 6),
                    new Point(boxRect.Left + 5, boxRect.Top + 10),
                    new Point(boxRect.Left + 11, boxRect.Top + 2)
                });
            }
            x = boxRect.Right + 6;
        }
        string text = listBox.GetItemText(listBox.Items[e.Index]) ?? "";
        var textRect = new Rectangle(x, e.Bounds.Top, e.Bounds.Width - (x - e.Bounds.Left), e.Bounds.Height);
        TextRenderer.DrawText(e.Graphics, text, listBox.Font, textRect, fore, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        if ((e.State & DrawItemState.Focus) != 0 && !selected)
        {
            e.DrawFocusRectangle();
        }
    }

    public static Icon CreateAppIcon(int size = 32)
    {
        try
        {
            using var stream = typeof(UiTheme).Assembly.GetManifestResourceStream("MyDimmer.App.MyDimmer.ico");
            if (stream != null)
            {
                return new Icon(stream, new Size(Math.Max(16, size), Math.Max(16, size)));
            }
        }
        catch
        {
        }
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var bg = new LinearGradientBrush(new Rectangle(0, 0, 32, 32), Color.FromArgb(34, 48, 82), Color.FromArgb(20, 28, 48), 90f);
            using var path = RoundedRect(new Rectangle(1, 1, 30, 30), 7);
            g.FillPath(bg, path);
            using var sunBrush = new SolidBrush(Color.FromArgb(255, 198, 72));
            g.FillEllipse(sunBrush, 9, 7, 14, 14);
            using var rayPen = new Pen(Color.FromArgb(255, 210, 110), 1.8f);
            for (int i = 0; i < 8; i++)
            {
                double angle = i * Math.PI / 4;
                float x1 = 16 + (float)Math.Cos(angle) * 9.5f;
                float y1 = 14 + (float)Math.Sin(angle) * 9.5f;
                float x2 = 16 + (float)Math.Cos(angle) * 12.2f;
                float y2 = 14 + (float)Math.Sin(angle) * 12.2f;
                g.DrawLine(rayPen, x1, y1, x2, y2);
            }
            using var barBack = new SolidBrush(Color.FromArgb(70, 82, 110));
            g.FillRectangle(barBack, 6, 24, 20, 3);
            using var barFill = new SolidBrush(Color.FromArgb(110, 178, 255));
            g.FillRectangle(barFill, 6, 24, 12, 3);
        }
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        int d = Math.Max(1, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
        if (d <= 1)
        {
            path.AddRectangle(bounds);
            return path;
        }
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color Blend(Color a, Color b, double amountOfA)
    {
        amountOfA = Math.Clamp(amountOfA, 0.0, 1.0);
        double amountOfB = 1.0 - amountOfA;
        return Color.FromArgb(
            (int)Math.Round(a.A * amountOfA + b.A * amountOfB),
            (int)Math.Round(a.R * amountOfA + b.R * amountOfB),
            (int)Math.Round(a.G * amountOfA + b.G * amountOfB),
            (int)Math.Round(a.B * amountOfA + b.B * amountOfB));
    }

    public static Color SurfaceFor(Control control, ThemePalette palette)
    {
        Control? parent = control.Parent;
        if (parent == null) return palette.PanelBack;
        if (parent is Form) return palette.WindowBack;
        if (parent is CardPanel or Panel or FlowLayoutPanel or TableLayoutPanel or GroupBox) return palette.PanelBack;
        return parent.BackColor == Color.Transparent ? palette.PanelBack : parent.BackColor;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void StyleStatusLabel(Label label, bool error = false)
    {
        label.ForeColor = error ? Current.Danger : Current.MutedFore;
    }
}
