using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PatiDesk;

public static class PatiTheme
{
    public static Color BgWindow { get; private set; } = Color.FromArgb(22, 20, 34);
    public static Color BgHeader { get; private set; } = Color.FromArgb(16, 14, 26);
    public static Color BgCard { get; private set; } = Color.FromArgb(31, 28, 47);
    public static Color BgControl { get; private set; } = Color.FromArgb(42, 38, 62);
    public static Color BgControlHover { get; private set; } = Color.FromArgb(56, 51, 82);
    public static Color Border { get; private set; } = Color.FromArgb(72, 65, 102);
    public static Color Accent { get; private set; } = Color.FromArgb(182, 148, 255);
    public static Color AccentHover { get; private set; } = Color.FromArgb(204, 178, 255);
    public static Color AccentSoft { get; private set; } = Color.FromArgb(72, 183, 148, 246);
    public static Color Accent2 { get; private set; } = Color.FromArgb(119, 212, 182);
    public static Color Accent2Soft { get; private set; } = Color.FromArgb(56, 119, 212, 182);
    public static Color AccentText { get; private set; } = Color.FromArgb(20, 18, 28);
    public static Color TextMain { get; private set; } = Color.FromArgb(242, 244, 247);
    public static Color TextMuted { get; private set; } = Color.FromArgb(176, 182, 194);
    public static Color TrackOff { get; private set; } = Color.FromArgb(58, 62, 74);
    public static Color TrackOffHover { get; private set; } = Color.FromArgb(74, 79, 94);
    public static Color TabHover { get; private set; } = Color.FromArgb(30, 32, 40);
    public static Color FloorBg { get; private set; } = Color.FromArgb(22, 23, 30);

    public static void ApplyTheme(AppColorTheme theme)
    {
        // Every theme pairs calm neutral charcoal/graphite surfaces with TWO harmonious
        // roles: Accent (interactive controls) + Accent2 (section headers & live readouts)
        // plus high-contrast neutral text so long reading is effortless.
        switch (theme)
        {
            case AppColorTheme.Sakura:
                BgWindow = Color.FromArgb(29, 26, 29);
                BgHeader = Color.FromArgb(22, 19, 22);
                BgCard = Color.FromArgb(40, 36, 40);
                BgControl = Color.FromArgb(52, 47, 52);
                BgControlHover = Color.FromArgb(66, 59, 66);
                Border = Color.FromArgb(84, 75, 84);
                Accent = Color.FromArgb(247, 146, 184);
                AccentHover = Color.FromArgb(255, 176, 206);
                AccentSoft = Color.FromArgb(64, 247, 146, 184);
                Accent2 = Color.FromArgb(236, 200, 137);
                Accent2Soft = Color.FromArgb(56, 236, 200, 137);
                AccentText = Color.FromArgb(30, 16, 22);
                TextMain = Color.FromArgb(245, 242, 244);
                TextMuted = Color.FromArgb(186, 178, 184);
                TrackOff = Color.FromArgb(64, 58, 64);
                TrackOffHover = Color.FromArgb(82, 74, 82);
                TabHover = Color.FromArgb(34, 30, 34);
                FloorBg = Color.FromArgb(24, 21, 24);
                break;

            case AppColorTheme.Ocean:
                BgWindow = Color.FromArgb(21, 27, 33);
                BgHeader = Color.FromArgb(15, 20, 25);
                BgCard = Color.FromArgb(30, 39, 48);
                BgControl = Color.FromArgb(40, 51, 62);
                BgControlHover = Color.FromArgb(52, 66, 80);
                Border = Color.FromArgb(66, 82, 96);
                Accent = Color.FromArgb(92, 212, 202);
                AccentHover = Color.FromArgb(128, 228, 220);
                AccentSoft = Color.FromArgb(64, 92, 212, 202);
                Accent2 = Color.FromArgb(240, 186, 114);
                Accent2Soft = Color.FromArgb(56, 240, 186, 114);
                AccentText = Color.FromArgb(12, 26, 26);
                TextMain = Color.FromArgb(240, 244, 246);
                TextMuted = Color.FromArgb(170, 182, 192);
                TrackOff = Color.FromArgb(52, 64, 74);
                TrackOffHover = Color.FromArgb(68, 82, 96);
                TabHover = Color.FromArgb(26, 33, 40);
                FloorBg = Color.FromArgb(17, 22, 27);
                break;

            case AppColorTheme.Forest:
                BgWindow = Color.FromArgb(23, 28, 25);
                BgHeader = Color.FromArgb(17, 21, 19);
                BgCard = Color.FromArgb(33, 40, 36);
                BgControl = Color.FromArgb(43, 52, 47);
                BgControlHover = Color.FromArgb(55, 66, 60);
                Border = Color.FromArgb(70, 82, 74);
                Accent = Color.FromArgb(127, 209, 156);
                AccentHover = Color.FromArgb(156, 224, 180);
                AccentSoft = Color.FromArgb(64, 127, 209, 156);
                Accent2 = Color.FromArgb(232, 191, 115);
                Accent2Soft = Color.FromArgb(56, 232, 191, 115);
                AccentText = Color.FromArgb(14, 26, 18);
                TextMain = Color.FromArgb(241, 245, 242);
                TextMuted = Color.FromArgb(174, 184, 178);
                TrackOff = Color.FromArgb(54, 64, 58);
                TrackOffHover = Color.FromArgb(70, 82, 74);
                TabHover = Color.FromArgb(27, 34, 30);
                FloorBg = Color.FromArgb(18, 23, 20);
                break;

            case AppColorTheme.Sky:
                BgWindow = Color.FromArgb(24, 27, 33);
                BgHeader = Color.FromArgb(18, 20, 25);
                BgCard = Color.FromArgb(34, 38, 47);
                BgControl = Color.FromArgb(44, 50, 62);
                BgControlHover = Color.FromArgb(57, 65, 80);
                Border = Color.FromArgb(72, 80, 96);
                Accent = Color.FromArgb(106, 184, 255);
                AccentHover = Color.FromArgb(142, 204, 255);
                AccentSoft = Color.FromArgb(64, 106, 184, 255);
                Accent2 = Color.FromArgb(242, 184, 114);
                Accent2Soft = Color.FromArgb(56, 242, 184, 114);
                AccentText = Color.FromArgb(14, 22, 34);
                TextMain = Color.FromArgb(242, 244, 248);
                TextMuted = Color.FromArgb(174, 181, 194);
                TrackOff = Color.FromArgb(56, 62, 74);
                TrackOffHover = Color.FromArgb(72, 80, 96);
                TabHover = Color.FromArgb(28, 32, 40);
                FloorBg = Color.FromArgb(20, 22, 28);
                break;

            case AppColorTheme.Amber:
                BgWindow = Color.FromArgb(26, 28, 33);
                BgHeader = Color.FromArgb(20, 22, 27);
                BgCard = Color.FromArgb(36, 39, 47);
                BgControl = Color.FromArgb(47, 51, 61);
                BgControlHover = Color.FromArgb(60, 65, 78);
                Border = Color.FromArgb(76, 82, 96);
                Accent = Color.FromArgb(240, 168, 84);
                AccentHover = Color.FromArgb(250, 190, 116);
                AccentSoft = Color.FromArgb(64, 240, 168, 84);
                Accent2 = Color.FromArgb(121, 184, 155);
                Accent2Soft = Color.FromArgb(56, 121, 184, 155);
                AccentText = Color.FromArgb(26, 20, 12);
                TextMain = Color.FromArgb(242, 243, 245);
                TextMuted = Color.FromArgb(176, 181, 192);
                TrackOff = Color.FromArgb(58, 62, 72);
                TrackOffHover = Color.FromArgb(74, 80, 92);
                TabHover = Color.FromArgb(31, 34, 41);
                FloorBg = Color.FromArgb(22, 24, 29);
                break;

            default: // Lavender + Mint
                BgWindow = Color.FromArgb(26, 27, 34);
                BgHeader = Color.FromArgb(20, 21, 27);
                BgCard = Color.FromArgb(37, 39, 50);
                BgControl = Color.FromArgb(48, 51, 64);
                BgControlHover = Color.FromArgb(62, 66, 82);
                Border = Color.FromArgb(78, 82, 100);
                Accent = Color.FromArgb(183, 148, 246);
                AccentHover = Color.FromArgb(204, 178, 255);
                AccentSoft = Color.FromArgb(64, 183, 148, 246);
                Accent2 = Color.FromArgb(119, 212, 182);
                Accent2Soft = Color.FromArgb(56, 119, 212, 182);
                AccentText = Color.FromArgb(20, 18, 28);
                TextMain = Color.FromArgb(242, 244, 247);
                TextMuted = Color.FromArgb(176, 182, 194);
                TrackOff = Color.FromArgb(58, 62, 74);
                TrackOffHover = Color.FromArgb(74, 79, 94);
                TabHover = Color.FromArgb(30, 32, 40);
                FloorBg = Color.FromArgb(22, 23, 30);
                break;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

    public static void ApplyDarkTitleBar(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            int dark = 1;
            DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMUTABLE_DARK_MODE */, ref dark, sizeof(int));
            int cap = ColorTranslator.ToWin32(BgHeader);
            DwmSetWindowAttribute(hwnd, 35 /* DWMWA_CAPTION_COLOR */, ref cap, sizeof(int));
            int txt = ColorTranslator.ToWin32(TextMain);
            DwmSetWindowAttribute(hwnd, 36 /* DWMWA_TEXT_COLOR */, ref txt, sizeof(int));
            int brd = ColorTranslator.ToWin32(Border);
            DwmSetWindowAttribute(hwnd, 34 /* DWMWA_BORDER_COLOR */, ref brd, sizeof(int));
        }
        catch { }
    }

    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>Modern dark-mode slider matching PatiDesk's warm-amber palette (replaces bright blue Win32 TrackBar).</summary>
public sealed class AccentSlider : Control
{
    private int _min, _max = 100, _val = 50;
    private bool _dragging, _hover;
    public event EventHandler? ValueChanged;

    public int Minimum { get => _min; set { _min = value; if (_val < _min) _val = _min; Invalidate(); } }
    public int Maximum { get => _max; set { _max = Math.Max(_min + 1, value); if (_val > _max) _val = _max; Invalidate(); } }
    public int Value
    {
        get => _val;
        set
        {
            int next = Math.Clamp(value, _min, _max);
            if (next == _val) return;
            _val = next;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public AccentSlider(int min, int max, int val)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        _min = min;
        _max = Math.Max(min + 1, max);
        _val = Math.Clamp(val, min, _max);
        Height = 28;
        Cursor = Cursors.Hand;
        BackColor = PatiTheme.BgWindow;
    }

    private float ThumbPad => 11f;

    private void SetFromX(int x)
    {
        float trackW = Math.Max(1f, Width - ThumbPad * 2f);
        float t = Math.Clamp((x - ThumbPad) / trackW, 0f, 1f);
        Value = _min + (int)MathF.Round(t * (_max - _min));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) { Focus(); _dragging = true; Capture = true; SetFromX(e.X); }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) SetFromX(e.X);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false;
        Capture = false;
        Invalidate();
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int step = Math.Max(1, (_max - _min) / 20);
        Value += e.Delta > 0 ? step : -step;
    }
    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right || base.IsInputKey(k);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Left) Value -= 1;
        else if (e.KeyCode == Keys.Right) Value += 1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor.A == 255 ? BackColor : (Parent?.BackColor ?? PatiTheme.BgWindow));

        float cy = Height * 0.5f;
        float trackH = 6f;
        float x0 = ThumbPad, x1 = Width - ThumbPad;
        float t = (_val - _min) / (float)Math.Max(1, _max - _min);
        float tx = x0 + t * (x1 - x0);

        using (var bgP = PatiTheme.RoundRect(new RectangleF(x0, cy - trackH * 0.5f, Math.Max(4, x1 - x0), trackH), trackH * 0.5f))
        using (var bgB = new SolidBrush(PatiTheme.TrackOff))
            g.FillPath(bgB, bgP);

        if (tx - x0 > 2f)
        {
            using var fgP = PatiTheme.RoundRect(new RectangleF(x0, cy - trackH * 0.5f, tx - x0, trackH), trackH * 0.5f);
            using var fgB = new SolidBrush(_hover || _dragging ? PatiTheme.AccentHover : PatiTheme.Accent);
            g.FillPath(fgB, fgP);
        }

        if (_hover || _dragging || Focused)
        {
            float hr = _dragging ? 12f : 10.5f;
            using var halo = new SolidBrush(PatiTheme.AccentSoft);
            g.FillEllipse(halo, tx - hr, cy - hr, hr * 2f, hr * 2f);
        }

        float tr = _dragging ? 7.8f : 7.0f;
        using var thumbB = new SolidBrush(Color.FromArgb(255, 248, 238));
        using var thumbO = new Pen(PatiTheme.Accent, 2.6f);
        g.FillEllipse(thumbB, tx - tr, cy - tr, tr * 2f, tr * 2f);
        g.DrawEllipse(thumbO, tx - tr, cy - tr, tr * 2f, tr * 2f);
    }
}

/// <summary>Custom dark rounded dropdown with sleek vector chevron arrow (zero classic white Win32 arrow box!).</summary>
public sealed class DarkComboBox : Control
{
    public List<string> Items { get; } = new();
    private int _selectedIndex;
    private bool _hover, _open;
    public event EventHandler? SelectedIndexChanged;

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int next = Items.Count == 0 ? -1 : Math.Clamp(value, 0, Items.Count - 1);
            if (next == _selectedIndex) return;
            _selectedIndex = next;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public DarkComboBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Width = 200;
        Height = 32;
        Dock = DockStyle.Fill;
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 9.3f);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (Items.Count == 0) return;
        _open = true;
        Invalidate();

        var menu = new ContextMenuStrip
        {
            Renderer = new DarkMenuRenderer(),
            BackColor = PatiTheme.BgCard,
            ForeColor = PatiTheme.TextMain,
            ShowImageMargin = true,
            Font = Font,
            MinimumSize = new Size(Width, 0)
        };
        for (int i = 0; i < Items.Count; i++)
        {
            int idx = i;
            var it = new ToolStripMenuItem(Items[i]) { Checked = idx == _selectedIndex, ForeColor = PatiTheme.TextMain };
            it.Click += (_, _) => SelectedIndex = idx;
            menu.Items.Add(it);
        }
        menu.Closed += (_, _) => { _open = false; Invalidate(); };
        menu.Show(this, new Point(0, Height + 2));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor.A == 255 ? BackColor : (Parent?.BackColor ?? PatiTheme.BgWindow));

        var rect = new RectangleF(0.5f, 0.5f, Math.Max(16f, Width - 1.5f), Math.Max(16f, Height - 1.5f));
        using (var path = PatiTheme.RoundRect(rect, 7f))
        {
            using var bg = new SolidBrush(_hover || _open ? PatiTheme.BgControlHover : PatiTheme.BgControl);
            g.FillPath(bg, path);
            using var brd = new Pen(_open ? PatiTheme.Accent : (_hover ? PatiTheme.Accent : PatiTheme.Border), _open ? 1.4f : 1.0f);
            g.DrawPath(brd, path);
        }

        string txt = (_selectedIndex >= 0 && _selectedIndex < Items.Count) ? Items[_selectedIndex] : "";
        TextRenderer.DrawText(g, txt, Font, new Rectangle(11, 0, Math.Max(10, Width - 38), Height), PatiTheme.TextMain, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Sleek anti-aliased chevron arrow matching the dark warm-amber theme!
        float ax = Width - 17f;
        float ay = Height * 0.5f;
        using var arrowPen = new Pen(_hover || _open ? PatiTheme.Accent : PatiTheme.TextMuted, 1.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        if (_open)
            g.DrawLines(arrowPen, new[] { new PointF(ax - 4.5f, ay + 2f), new PointF(ax, ay - 2.5f), new PointF(ax + 4.5f, ay + 2f) });
        else
            g.DrawLines(arrowPen, new[] { new PointF(ax - 4.5f, ay - 2f), new PointF(ax, ay + 2.5f), new PointF(ax + 4.5f, ay - 2f) });
    }
}

/// <summary>Modern rounded dark pill toggle switch (replaces classic white square Win32 CheckBox).</summary>
public sealed class DarkSwitch : Control
{
    private bool _checked, _hover;
    public event EventHandler? CheckedChanged;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public DarkSwitch(string text)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Text = text;
        Font = new Font("Segoe UI", 9.3f);
        ForeColor = PatiTheme.TextMain;
        Cursor = Cursors.Hand;
        Height = 30;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Checked = !Checked; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor.A == 255 ? BackColor : (Parent?.BackColor ?? PatiTheme.BgWindow));

        float sw = 40f, sh = 21f;
        float sy = (Height - sh) * 0.5f;
        var pill = new RectangleF(1f, sy, sw, sh);
        using (var path = PatiTheme.RoundRect(pill, sh * 0.5f))
        {
            using var bg = new SolidBrush(_checked ? (_hover ? PatiTheme.AccentHover : PatiTheme.Accent) : (_hover ? PatiTheme.TrackOffHover : PatiTheme.TrackOff));
            g.FillPath(bg, path);
        }

        float kd = 15f;
        float kx = _checked ? (1f + sw - kd - 3f) : 4f;
        float ky = sy + (sh - kd) * 0.5f;
        using (var kb = new SolidBrush(_checked ? PatiTheme.AccentText : Color.FromArgb(232, 234, 246)))
            g.FillEllipse(kb, kx, ky, kd, kd);

        TextRenderer.DrawText(g, Text, Font, new Rectangle(50, 0, Math.Max(10, Width - 52), Height), _hover ? Color.White : PatiTheme.TextMain, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Borderless dark TextBox wrapped inside a rounded card panel with warm-amber focus ring.</summary>
public sealed class DarkTextBox : Panel
{
    public readonly TextBox Inner;
    private bool _focused;

    public DarkTextBox(int maxLength = 20)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 32;
        Padding = new Padding(10, 6, 10, 5);
        BackColor = PatiTheme.BgControl;
        Inner = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = PatiTheme.BgControl,
            ForeColor = PatiTheme.TextMain,
            Font = new Font("Segoe UI", 9.5f),
            MaxLength = maxLength,
            Dock = DockStyle.Fill
        };
        Inner.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        Inner.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        Controls.Add(Inner);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor.A == 255 ? BackColor : (Parent?.BackColor ?? PatiTheme.BgWindow));
        using var path = PatiTheme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 7f);
        using var bg = new SolidBrush(PatiTheme.BgControl);
        using var brd = new Pen(_focused ? PatiTheme.Accent : PatiTheme.Border, _focused ? 1.4f : 1.0f);
        g.FillPath(bg, path);
        g.DrawPath(brd, path);
    }
}

/// <summary>Custom dark button with smooth rounded corners and amber accent option.</summary>
public sealed class DarkButton : Control
{
    private readonly bool _accent;
    private bool _hover, _down;

    public DarkButton(string text, bool accent = false)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        _accent = accent;
        Text = text;
        Font = new Font("Segoe UI", 9.1f, accent ? FontStyle.Bold : FontStyle.Regular);
        Cursor = Cursors.Hand;
        Height = 34;
        using var g = Graphics.FromHwnd(IntPtr.Zero);
        Width = Math.Max(92, (int)g.MeasureString(text, Font).Width + 28);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? PatiTheme.BgHeader);

        Color bg = _accent
            ? (_down ? ControlPaint.Dark(PatiTheme.Accent, 0.08f) : (_hover ? PatiTheme.AccentHover : PatiTheme.Accent))
            : (_down ? PatiTheme.TrackOffHover : (_hover ? PatiTheme.BgControlHover : PatiTheme.BgControl));
        Color fg = _accent ? PatiTheme.AccentText : PatiTheme.TextMain;
        Color brdCol = _accent ? bg : (_hover ? PatiTheme.Accent : PatiTheme.Border);

        using var path = PatiTheme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 7f);
        using var b = new SolidBrush(bg);
        using var p = new Pen(brdCol, 1.0f);
        g.FillPath(b, path);
        g.DrawPath(p, path);

        TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Modern dark segmented tab bar with warm-amber active underline (replaces bright white Win32 TabControl chrome!).</summary>
public sealed class DarkTabBar : Control
{
    private readonly string[] _tabs;
    private int _active;
    private int _hover = -1;
    public event EventHandler<int>? ActiveIndexChanged;

    public int ActiveIndex
    {
        get => _active;
        set
        {
            int next = Math.Clamp(value, 0, Math.Max(0, _tabs.Length - 1));
            if (next == _active) return;
            _active = next;
            Invalidate();
            ActiveIndexChanged?.Invoke(this, _active);
        }
    }

    public DarkTabBar(params string[] tabs)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        _tabs = tabs;
        Height = 42;
        Font = new Font("Segoe UI", 9.6f, FontStyle.Bold);
        Cursor = Cursors.Hand;
    }

    private Rectangle TabRect(int i)
    {
        int x = 16;
        using var g = Graphics.FromHwnd(IntPtr.Zero);
        for (int k = 0; k < _tabs.Length; k++)
        {
            int w = Math.Max(110, (int)g.MeasureString(_tabs[k], Font).Width + 32);
            if (k == i) return new Rectangle(x, 4, w, Height - 6);
            x += w + 6;
        }
        return Rectangle.Empty;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = -1;
        for (int i = 0; i < _tabs.Length; i++)
            if (TabRect(i).Contains(e.Location)) { hit = i; break; }
        if (hit != _hover) { _hover = hit; Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        for (int i = 0; i < _tabs.Length; i++)
            if (TabRect(i).Contains(e.Location)) { ActiveIndex = i; break; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(PatiTheme.BgHeader);

        // Bottom hairline divider
        using (var line = new Pen(PatiTheme.Border, 1f))
            g.DrawLine(line, 0, Height - 1, Width, Height - 1);

        for (int i = 0; i < _tabs.Length; i++)
        {
            var r = TabRect(i);
            bool act = i == _active;
            bool hov = i == _hover;

            if (act || hov)
            {
                using var path = PatiTheme.RoundRect(new RectangleF(r.X, r.Y, r.Width, r.Height - 4), 7f);
                using var bg = new SolidBrush(act ? PatiTheme.BgCard : PatiTheme.TabHover);
                g.FillPath(bg, path);
            }
            if (act)
            {
                using var bar = new SolidBrush(PatiTheme.Accent);
                g.FillRectangle(bar, r.X + 12, Height - 3, r.Width - 24, 3);
            }
            Color fg = act ? PatiTheme.Accent : (hov ? PatiTheme.TextMain : PatiTheme.TextMuted);
            TextRenderer.DrawText(g, _tabs[i], Font, new Rectangle(r.X, r.Y, r.Width, r.Height - 4), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

/// <summary>Custom dark ToolStrip/ContextMenu renderer matching PatiDesk's warm-amber dark studio.</summary>
public sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkColorTable()) { RoundedEdges = false; }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? (e.Item.Selected ? Color.White : PatiTheme.TextMain) : PatiTheme.TextMuted;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = e.Item?.Selected == true ? PatiTheme.Accent : PatiTheme.TextMuted;
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = e.ImageRectangle;
        using var bg = new SolidBrush(PatiTheme.AccentSoft);
        using var p = PatiTheme.RoundRect(new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 4f);
        g.FillPath(bg, p);
        using var pen = new Pen(PatiTheme.Accent, 2.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, new[]
        {
            new PointF(r.X + r.Width * 0.25f, r.Y + r.Height * 0.52f),
            new PointF(r.X + r.Width * 0.44f, r.Y + r.Height * 0.72f),
            new PointF(r.X + r.Width * 0.76f, r.Y + r.Height * 0.30f)
        });
    }

    private sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color MenuStripGradientBegin => PatiTheme.BgCard;
        public override Color MenuStripGradientEnd => PatiTheme.BgCard;
        public override Color ToolStripDropDownBackground => PatiTheme.BgCard;
        public override Color ImageMarginGradientBegin => PatiTheme.BgCard;
        public override Color ImageMarginGradientMiddle => PatiTheme.BgCard;
        public override Color ImageMarginGradientEnd => PatiTheme.BgCard;
        public override Color MenuBorder => PatiTheme.Border;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => PatiTheme.BgControlHover;
        public override Color MenuItemSelectedGradientBegin => PatiTheme.BgControlHover;
        public override Color MenuItemSelectedGradientEnd => PatiTheme.BgControlHover;
        public override Color SeparatorDark => PatiTheme.Border;
        public override Color SeparatorLight => PatiTheme.BgCard;
        public override Color CheckBackground => Color.Transparent;
        public override Color CheckSelectedBackground => Color.Transparent;
    }
}

/// <summary>
/// Dark theme-matched scrollable container replacing Windows' bright white native scrollbar
/// with a sleek rounded pill thumb colored from PatiTheme. Handles mouse wheel globally while
/// hovering over any child control inside the viewport.
/// </summary>
public sealed class ThemedScrollPanel : Panel, IMessageFilter
{
    private const int WM_MOUSEWHEEL = 0x020A;
    private readonly Panel _viewport;
    private readonly Panel _content;
    private readonly PillScrollBar _bar;
    private int _scrollY;
    private int _contentHeight;
    private bool _filterAdded;

    public Panel Content => _content;
    public int ScrollY => _scrollY;
    public int ViewportWidth => Math.Max(100, _viewport.ClientSize.Width);
    public event EventHandler? ContentLayoutNeeded;

    public ThemedScrollPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = PatiTheme.BgWindow;

        _viewport = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = PatiTheme.BgWindow,
            AutoScroll = false
        };
        _content = new Panel
        {
            Location = new Point(0, 0),
            Width = 720,
            Height = 400,
            BackColor = PatiTheme.BgWindow
        };
        _bar = new PillScrollBar
        {
            Dock = DockStyle.Right,
            Width = 12,
            Visible = false
        };
        _bar.ScrollRequested += (_, newY) => SetScrollY(newY);

        _viewport.Controls.Add(_content);
        Controls.Add(_viewport);
        Controls.Add(_bar);

        _viewport.Resize += (_, _) =>
        {
            _content.Width = _viewport.ClientSize.Width;
            UpdateMetrics();
            ContentLayoutNeeded?.Invoke(this, EventArgs.Empty);
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!_filterAdded)
        {
            Application.AddMessageFilter(this);
            _filterAdded = true;
        }
        UpdateMetrics();
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != WM_MOUSEWHEEL || !Visible || !IsHandleCreated) return false;
        var form = FindForm();
        if (form is null || !form.Visible || !form.ContainsFocus) return false;
        if (!_viewport.RectangleToScreen(_viewport.ClientRectangle).Contains(Cursor.Position)) return false;
        if (_contentHeight <= _viewport.ClientSize.Height) return false;

        int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
        SetScrollY(_scrollY - (int)(delta * 0.45f));
        return true;
    }

    public void SetContentHeight(int height)
    {
        _contentHeight = Math.Max(0, height);
        _content.Height = Math.Max(_viewport.ClientSize.Height, _contentHeight);
        UpdateMetrics();
    }

    public void SetScrollY(int y)
    {
        int maxScroll = Math.Max(0, _contentHeight - _viewport.ClientSize.Height);
        int clamped = Math.Clamp(y, 0, maxScroll);
        if (clamped != _scrollY || _content.Top != -clamped)
        {
            _scrollY = clamped;
            _content.Top = -_scrollY;
        }
        _bar.SetState(_scrollY, _viewport.ClientSize.Height, _contentHeight);
    }

    private void UpdateMetrics()
    {
        int vh = Math.Max(1, _viewport.ClientSize.Height);
        bool needBar = _contentHeight > vh + 2;
        if (_bar.Visible != needBar)
        {
            _bar.Visible = needBar;
            _content.Width = _viewport.ClientSize.Width;
        }
        int maxScroll = Math.Max(0, _contentHeight - vh);
        if (_scrollY > maxScroll) _scrollY = maxScroll;
        _content.Top = -_scrollY;
        _content.Height = Math.Max(vh, _contentHeight);
        _bar.SetState(_scrollY, vh, _contentHeight);
    }

    public void RefreshTheme()
    {
        BackColor = PatiTheme.BgWindow;
        _viewport.BackColor = PatiTheme.BgWindow;
        _content.BackColor = PatiTheme.BgWindow;
        _bar.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _filterAdded)
        {
            Application.RemoveMessageFilter(this);
            _filterAdded = false;
        }
        base.Dispose(disposing);
    }

    private sealed class PillScrollBar : Control
    {
        private int _value, _viewportH = 1, _totalH = 1;
        private bool _hover, _dragging;
        private int _dragStartY, _dragStartVal;
        public event EventHandler<int>? ScrollRequested;

        public PillScrollBar()
        {
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void SetState(int val, int viewportH, int totalH)
        {
            _value = val;
            _viewportH = Math.Max(1, viewportH);
            _totalH = Math.Max(_viewportH, totalH);
            Invalidate();
        }

        private RectangleF ThumbRect()
        {
            float trackH = Math.Max(12f, Height - 12f);
            float ratio = Math.Clamp(_viewportH / (float)_totalH, 0.08f, 1f);
            float thumbH = Math.Max(34f, trackH * ratio);
            int maxVal = Math.Max(1, _totalH - _viewportH);
            float frac = Math.Clamp(_value / (float)maxVal, 0f, 1f);
            float top = 6f + frac * (trackH - thumbH);
            return new RectangleF(2.5f, top, Math.Max(5f, Width - 6f), thumbH);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var tr = ThumbRect();
            if (tr.Contains(e.Location))
            {
                _dragging = true;
                _dragStartY = e.Y;
                _dragStartVal = _value;
                Capture = true;
                Invalidate();
            }
            else
            {
                float trackH = Math.Max(12f, Height - 12f);
                float maxScroll = Math.Max(0, _totalH - _viewportH);
                float frac = Math.Clamp((e.Y - 6f - tr.Height * 0.5f) / Math.Max(1f, trackH - tr.Height), 0f, 1f);
                ScrollRequested?.Invoke(this, (int)(frac * maxScroll));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;
            float trackH = Math.Max(12f, Height - 12f);
            var tr = ThumbRect();
            float travel = Math.Max(1f, trackH - tr.Height);
            int maxScroll = Math.Max(0, _totalH - _viewportH);
            int next = _dragStartVal + (int)(((e.Y - _dragStartY) / travel) * maxScroll);
            ScrollRequested?.Invoke(this, next);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(PatiTheme.BgWindow);

            // Subtle dark track
            using (var trackP = PatiTheme.RoundRect(new RectangleF(2.5f, 6f, Math.Max(5f, Width - 6f), Math.Max(10f, Height - 12f)), 3.5f))
            using (var tb = new SolidBrush(PatiTheme.BgHeader))
                g.FillPath(tb, trackP);

            // Theme-matched pill thumb
            var tr = ThumbRect();
            Color tc = _dragging ? PatiTheme.AccentHover : (_hover ? PatiTheme.Accent : PatiTheme.Border);
            using var thumbP = PatiTheme.RoundRect(tr, 3.5f);
            using var thb = new SolidBrush(tc);
            g.FillPath(thb, thumbP);
        }
    }
}
