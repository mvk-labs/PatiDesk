using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PatiDesk;

/// <summary>
/// Sleek borderless floating quick-command popup triggered by Ctrl+Alt+P (Pati!).
/// Appears right beside the cursor on the active monitor; click any item or press 1-5 (Esc closes).
/// </summary>
public sealed class QuickPaletteForm : Form
{
    private readonly PatiSettings _settings;
    private readonly Action<HotkeyAction> _onExecute;
    private readonly Action _onOpenSettings;
    private readonly List<PaletteRow> _rows = new();
    private bool _closing;

    public QuickPaletteForm(PatiSettings settings, Action<HotkeyAction> onExecute, Action onOpenSettings)
    {
        _settings = settings;
        _onExecute = onExecute;
        _onOpenSettings = onOpenSettings;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        DoubleBuffered = true;
        BackColor = PatiTheme.BgCard;
        ForeColor = PatiTheme.TextMain;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(342, 240);

        BuildUi();
        PositionNearCursor();
        ApplyRoundedRegion();

        Deactivate += (_, _) => SafeClose();
    }

    private void BuildUi()
    {
        var title = new Label
        {
            Text = "PatiDesk · Hızlı Menü",
            ForeColor = PatiTheme.Accent,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 10.2f, FontStyle.Bold),
            Location = new Point(16, 12),
            AutoSize = true
        };
        var escHint = new Label
        {
            Text = "1–4 veya Esc",
            ForeColor = PatiTheme.TextMuted,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8.2f),
            Location = new Point(216, 14),
            Size = new Size(112, 18),
            TextAlign = ContentAlignment.MiddleRight
        };
        Controls.Add(title);
        Controls.Add(escHint);

        var items = new (string Num, string Title, HotkeyAction Action, HotkeyBinding Binding)[]
        {
            ("1", "İkona Zıplat!", HotkeyAction.JumpIcons, _settings.HotkeyIcons),
            ("2", "Üst ↔ Alt Geç", HotkeyAction.SwitchLevel, _settings.HotkeySwitch),
            ("3", "Kedileri Oynat", HotkeyAction.CatsPlay, _settings.HotkeyPlay),
            ("4", _settings.Hidden ? "Kedileri Göster" : "Kedileri Gizle", HotkeyAction.ToggleHide, _settings.HotkeyHide)
        };

        int y = 44;
        foreach (var (num, label, action, binding) in items)
        {
            var row = new PaletteRow(num, label, binding.Enabled ? binding.Format() : "Kapalı")
            {
                Location = new Point(12, y),
                Size = new Size(318, 34)
            };
            row.Click += (_, _) => ExecuteAndClose(action);
            _rows.Add(row);
            Controls.Add(row);
            y += 38;
        }

        ClientSize = new Size(342, 240);
        var btnSettings = new DarkButton("Ayarlar Stüdyosu...", accent: false)
        {
            Location = new Point(12, 198),
            Size = new Size(212, 30)
        };
        btnSettings.Click += (_, _) => { SafeClose(); _onOpenSettings(); };
        var btnClose = new DarkButton("Kapat", accent: false)
        {
            Size = new Size(96, 30),
            Location = new Point(234, 198)
        };
        btnClose.Click += (_, _) => SafeClose();

        Controls.Add(btnSettings);
        Controls.Add(btnClose);
    }

    private void PositionNearCursor()
    {
        var cur = Cursor.Position;
        var wa = Screen.FromPoint(cur).WorkingArea;
        int x = Math.Clamp(cur.X - Width / 2, wa.Left + 8, wa.Right - Width - 8);
        int y = Math.Clamp(cur.Y - 24, wa.Top + 8, wa.Bottom - Height - 8);
        Location = new Point(x, y);
    }

    private void ApplyRoundedRegion()
    {
        using var path = PatiTheme.RoundRect(new RectangleF(0, 0, Width, Height), 14f);
        Region = new Region(path);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var bg = new SolidBrush(PatiTheme.BgCard);
        g.FillRectangle(bg, ClientRectangle);
        using var hdr = new SolidBrush(PatiTheme.BgHeader);
        g.FillRectangle(hdr, 0, 0, Width, 38);
        using var sep = new Pen(PatiTheme.Border, 1f);
        g.DrawLine(sep, 0, 38, Width, 38);
        using var border = new Pen(PatiTheme.Accent, 1.4f);
        using var path = PatiTheme.RoundRect(new RectangleF(0.7f, 0.7f, Width - 1.4f, Height - 1.4f), 14f);
        g.DrawPath(border, path);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { SafeClose(); e.Handled = true; return; }
        HotkeyAction? hit = e.KeyCode switch
        {
            Keys.D1 or Keys.NumPad1 => HotkeyAction.JumpIcons,
            Keys.D2 or Keys.NumPad2 => HotkeyAction.SwitchLevel,
            Keys.D3 or Keys.NumPad3 => HotkeyAction.CatsPlay,
            Keys.D4 or Keys.NumPad4 => HotkeyAction.ToggleHide,
            _ => null
        };
        if (hit is HotkeyAction act)
        {
            e.Handled = true;
            ExecuteAndClose(act);
            return;
        }
        base.OnKeyDown(e);
    }

    private void ExecuteAndClose(HotkeyAction act)
    {
        SafeClose();
        _onExecute(act);
    }

    private void SafeClose()
    {
        if (_closing || IsDisposed) return;
        _closing = true;
        Close();
    }

    private sealed class PaletteRow : Control
    {
        private readonly string _num, _title, _hint;
        private bool _hover;

        public PaletteRow(string num, string title, string hint)
        {
            _num = num;
            _title = title;
            _hint = hint;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(PatiTheme.BgCard);

            using var rect = PatiTheme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8f);
            using var bg = new SolidBrush(_hover ? PatiTheme.BgControlHover : PatiTheme.BgControl);
            g.FillPath(bg, rect);
            if (_hover)
            {
                using var brd = new Pen(PatiTheme.Accent, 1f);
                g.DrawPath(brd, rect);
            }

            // Number pill badge
            using var badge = PatiTheme.RoundRect(new RectangleF(7f, 6f, 22f, Height - 12f), 6f);
            using var bb = new SolidBrush(_hover ? PatiTheme.Accent : PatiTheme.BgHeader);
            g.FillPath(bb, badge);
            using var nf = new Font("Segoe UI", 9.0f, FontStyle.Bold);
            using var nb = new SolidBrush(_hover ? PatiTheme.AccentText : PatiTheme.Accent);
            var nsz = g.MeasureString(_num, nf);
            g.DrawString(_num, nf, nb, 18f - nsz.Width * 0.5f, (Height - nsz.Height) * 0.5f);

            // Turkish action label
            using var tf = new Font("Segoe UI", 9.3f, FontStyle.Regular);
            using var tb = new SolidBrush(PatiTheme.TextMain);
            g.DrawString(_title, tf, tb, 36f, (Height - tf.GetHeight(g)) * 0.5f);

            // Right-aligned shortcut hint
            using var hf = new Font("Segoe UI", 8.0f);
            using var hb = new SolidBrush(PatiTheme.TextMuted);
            var hsz = g.MeasureString(_hint, hf);
            g.DrawString(_hint, hf, hb, Width - hsz.Width - 10f, (Height - hsz.Height) * 0.5f);
        }
    }
}
