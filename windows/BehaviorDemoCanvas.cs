using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PatiDesk;

public enum BehaviorDemoKind
{
    ModeAndLaser,
    SeasonEdge,
    WindowJump,
    IconParkour,
    CozySpots,
    CatsPlay,
    MouseReact
}

/// <summary>
/// Real-time animated mini-scene preview ("live GIF/video") rendered with the actual
/// CatRenderer helpers. Automatically dims when the linked option is OFF
/// and reacts immediately to mode, laser color, season, intensity, and cat breed changes!
/// </summary>
public sealed class BehaviorDemoCanvas : Control
{
    private static readonly Font CapBoldFont = new("Segoe UI", 7.8f, FontStyle.Bold);
    private static readonly Font CapRegFont = new("Segoe UI", 7.8f, FontStyle.Regular);
    private static readonly Font OffBadgeFont = new("Segoe UI", 7.2f, FontStyle.Bold);

    private readonly PatiSettings _settings;
    private readonly BehaviorDemoKind _kind;
    private readonly Func<bool> _isEnabled;
    private readonly string? _caption;
    private float _t;
    private bool _hover;

    public BehaviorDemoCanvas(PatiSettings settings, BehaviorDemoKind kind, Func<bool>? isEnabled = null, string? caption = null)
    {
        _settings = settings;
        _kind = kind;
        _isEnabled = isEnabled ?? (() => true);
        _caption = caption;
        Cursor = isEnabled is not null ? Cursors.Hand : Cursors.Default;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = PatiTheme.BgCard;
    }

    public void AdvanceTime(float dt)
    {
        _t += dt;
        if (Visible) Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; if (Cursor == Cursors.Hand) Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; if (Cursor == Cursors.Hand) Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(PatiTheme.BgCard);

        bool on = _isEnabled();
        var rect = new RectangleF(0.6f, 0.6f, Width - 1.6f, Height - 1.6f);
        using var frame = PatiTheme.RoundRect(rect, 9f);
        using (var bg = new SolidBrush(PatiTheme.BgHeader))
            g.FillPath(bg, frame);

        var prevClip = g.Clip;
        g.SetClip(frame, CombineMode.Intersect);

        float w = Width, h = Height;
        float floorY = string.IsNullOrEmpty(_caption) ? h - 12f : h - 25f;
        var breed0 = _settings.Cats[0].Breed;
        var acc0 = _settings.Cats[0].Accessory;
        var breed1 = _settings.Cats.Count > 1 ? _settings.Cats[1].Breed : CatBreed.SnowWhite;
        var acc1 = _settings.Cats.Count > 1 ? _settings.Cats[1].Accessory : CatAccessory.BlueBandana;

        switch (_kind)
        {
            case BehaviorDemoKind.ModeAndLaser: DrawModeAndLaser(g, w, floorY, breed0, acc0); break;
            case BehaviorDemoKind.SeasonEdge: DrawSeasonEdge(g, w, floorY, breed0, acc0); break;
            case BehaviorDemoKind.WindowJump: DrawWindowJump(g, w, floorY, breed0, acc0); break;
            case BehaviorDemoKind.IconParkour: DrawIconParkour(g, w, floorY, breed0, acc0); break;
            case BehaviorDemoKind.CozySpots: DrawCozySpots(g, w, floorY, breed0, acc0); break;
            case BehaviorDemoKind.CatsPlay: DrawCatsPlay(g, w, floorY, breed0, acc0, breed1, acc1); break;
            case BehaviorDemoKind.MouseReact: DrawMouseReact(g, w, floorY, breed0, acc0); break;
        }

        // Caption strip at bottom for mini tiles
        if (!string.IsNullOrEmpty(_caption))
        {
            const float capH = 22f;
            using var bar = new SolidBrush(Color.FromArgb(200, PatiTheme.BgCard));
            g.FillRectangle(bar, 0, h - capH, w, capH);
            var cf = on ? CapBoldFont : CapRegFont;
            using var cb = new SolidBrush(on ? PatiTheme.TextMain : PatiTheme.TextMuted);
            var sz = g.MeasureString(_caption, cf);
            g.DrawString(_caption, cf, cb, (w - sz.Width) * 0.5f, h - capH + (capH - sz.Height) * 0.5f);
        }

        // Subtle dim overlay when this option is toggled OFF
        if (!on)
        {
            using var dim = new SolidBrush(Color.FromArgb(148, PatiTheme.BgHeader));
            g.FillRectangle(dim, 0, 0, w, h);
            using var ob = new SolidBrush(Color.FromArgb(200, PatiTheme.TextMuted));
            var osz = g.MeasureString("KAPALI", OffBadgeFont);
            g.DrawString("KAPALI", OffBadgeFont, ob, (w - osz.Width) * 0.5f, 4f);
        }

        g.Clip = prevClip;
        using var pen = new Pen(on && _hover ? PatiTheme.Accent : (on ? Color.FromArgb(115, PatiTheme.Accent) : PatiTheme.Border), _hover ? 1.5f : 1f);
        g.DrawPath(pen, frame);
    }

    private void DrawMiniFloor(Graphics g, float w, float floorY)
    {
        using var fb = new SolidBrush(Color.FromArgb(28, 255, 255, 255));
        g.FillRectangle(fb, 0, floorY, w, Height - floorY);
        using var line = new Pen(Color.FromArgb(80, PatiTheme.Border), 1f);
        g.DrawLine(line, 0, floorY, w, floorY);
    }

    private void DrawModeAndLaser(Graphics g, float w, float floorY, CatBreed breed, CatAccessory acc)
    {
        DrawMiniFloor(g, w, floorY);
        float s = 0.72f;
        switch (_settings.BehaviorMode)
        {
            case CatBehaviorMode.CozySleep:
                CatRenderer.DrawCat(g, w * 0.5f, floorY, new CatRenderInput
                {
                    Breed = breed, Accessory = acc, State = CatAnimState.Sleep, Facing = 1, Time = _t,
                    Scale = s, SpotAlpha = 1f, SpotThemeIdx = 0, ShowDreamBubble = true
                });
                break;
            case CatBehaviorMode.FollowCursor:
            {
                float curX = w * 0.5f + MathF.Sin(_t * 1.3f) * (w * 0.34f);
                float catX = w * 0.5f + MathF.Sin(_t * 1.3f - 0.55f) * (w * 0.30f);
                int dir = curX >= catX ? 1 : -1;
                CatRenderer.DrawCat(g, catX, floorY, new CatRenderInput
                {
                    Breed = breed, Accessory = acc, State = CatAnimState.Walk, Facing = dir,
                    Time = _t, AnimPhase = _t * 12f, Scale = s, LookX = dir * 0.6f
                });
                DrawMiniCursor(g, curX, floorY - 26f + MathF.Sin(_t * 3f) * 3f);
                break;
            }
            case CatBehaviorMode.LaserToy:
            {
                float dotX = w * 0.5f + MathF.Sin(_t * 2.1f) * (w * 0.36f);
                float catX = w * 0.5f + MathF.Sin(_t * 2.1f - 0.45f) * (w * 0.30f);
                int dir = dotX >= catX ? 1 : -1;
                CatRenderer.DrawCat(g, catX, floorY, new CatRenderInput
                {
                    Breed = breed, Accessory = acc, State = CatAnimState.Chase, Facing = dir,
                    Time = _t, AnimPhase = _t * 18f, Scale = s
                });
                CatRenderer.DrawLaserDot(g, dotX, floorY - 6f + MathF.Abs(MathF.Sin(_t * 3.8f)) * -4f, 0.55f, _settings.LaserColor, _t);
                break;
            }
            default:
            {
                float catX = w * 0.5f + MathF.Sin(_t * 0.9f) * (w * 0.28f);
                int dir = MathF.Cos(_t * 0.9f) >= 0 ? 1 : -1;
                CatRenderer.DrawCat(g, catX, floorY, new CatRenderInput
                {
                    Breed = breed, Accessory = acc, State = CatAnimState.Walk, Facing = dir,
                    Time = _t, AnimPhase = _t * 9.5f, Scale = s,
                    PawTrail = new[] { new CatPawPrint(-dir * 16f, -1f, 0.7f), new CatPawPrint(-dir * 28f, -1f, 0.35f) }
                });
                break;
            }
        }
    }

    private void DrawSeasonEdge(Graphics g, float w, float floorY, CatBreed breed, CatAccessory acc)
    {
        // Mini window header bar
        using var wb = new SolidBrush(Color.FromArgb(52, 48, 74));
        g.FillRectangle(wb, 10, floorY, w - 20, 12);
        using var wt = new Pen(Color.FromArgb(110, 120, 150), 1f);
        g.DrawLine(wt, 10, floorY, w - 10, floorY);

        bool active = _settings.EnableSnowMode && _settings.Season != SeasonTheme.Off;
        var season = active ? PatiSettings.ResolveSeason(_settings.Season) : SeasonTheme.Off;
        int count = _settings.SnowIntensity switch { 0 => 8, 2 => 22, _ => 14 };

        if (active)
        {
            Color bankCol = season switch
            {
                SeasonTheme.Spring => Color.FromArgb(200, 255, 210, 226),
                SeasonTheme.Summer => Color.FromArgb(200, 108, 198, 118),
                SeasonTheme.Autumn => Color.FromArgb(200, 228, 138, 62),
                _ => Color.FromArgb(215, 232, 244, 255)
            };
            using var bb = new SolidBrush(bankCol);
            g.FillEllipse(bb, 16, floorY - 5f, w * 0.42f, 9f);
            g.FillEllipse(bb, w * 0.48f, floorY - 4f, w * 0.38f, 8f);

            for (int i = 0; i < count; i++)
            {
                float fx = ((i * 37f + _t * (14f + (i % 4) * 5f) + MathF.Sin(_t * 2f + i) * 7f) % (w - 16)) + 8f;
                float fy = ((i * 23f + _t * (18f + (i % 3) * 9f)) % Math.Max(20f, floorY - 4f)) + 2f;
                Color pc = season switch
                {
                    SeasonTheme.Spring => Color.FromArgb(210, 255, 166, 206),
                    SeasonTheme.Summer => Color.FromArgb((int)(140 + 100 * MathF.Sin(_t * 5f + i)), 255, 234, 112),
                    SeasonTheme.Autumn => (i % 3) switch
                    {
                        0 => Color.FromArgb(220, 242, 148, 62),
                        1 => Color.FromArgb(220, 218, 86, 58),
                        _ => Color.FromArgb(220, 246, 204, 82)
                    },
                    _ => Color.FromArgb(215, 240, 248, 255)
                };
                using var pb = new SolidBrush(pc);
                g.FillEllipse(pb, fx, fy, season == SeasonTheme.Summer ? 3.2f : 4.2f, season == SeasonTheme.Winter ? 4.2f : 2.8f);
            }
        }

        float cx = w * 0.52f + MathF.Sin(_t * 0.8f) * 26f;
        int dir = MathF.Cos(_t * 0.8f) >= 0 ? 1 : -1;
        CatRenderer.DrawCat(g, cx, floorY, new CatRenderInput
        {
            Breed = breed, Accessory = acc, State = active ? CatAnimState.Walk : CatAnimState.Sit,
            Facing = dir, Time = _t, AnimPhase = _t * 9f, Scale = 0.66f
        });
    }

    private void DrawWindowJump(Graphics g, float w, float floorY, CatBreed breed, CatAccessory acc)
    {
        DrawMiniFloor(g, w, floorY);
        float winY = floorY - 30f;
        using var wb = new SolidBrush(Color.FromArgb(62, 58, 86));
        g.FillRectangle(wb, w * 0.24f, winY, w * 0.52f, 22f);
        using var wh = new SolidBrush(Color.FromArgb(120, PatiTheme.Accent));
        g.FillRectangle(wh, w * 0.24f, winY, w * 0.52f, 4f);

        float cyc = (_t * 0.65f) % 2f;
        float x, y;
        CatAnimState st;
        if (cyc < 1f)
        {
            float p = cyc;
            x = 24f + p * (w * 0.5f - 24f);
            y = floorY - p * 30f - MathF.Sin(p * MathF.PI) * 22f;
            st = CatAnimState.Jump;
        }
        else
        {
            float p = cyc - 1f;
            x = w * 0.5f + p * (w * 0.5f - 24f);
            y = winY + p * 30f - MathF.Sin(p * MathF.PI) * 18f;
            st = CatAnimState.Jump;
        }
        CatRenderer.DrawCat(g, x, y, new CatRenderInput
        {
            Breed = breed, Accessory = acc, State = st, Facing = 1, Time = _t, AnimPhase = _t * 10f, Scale = 0.56f, IsGrounded = false
        });
    }

    private void DrawIconParkour(Graphics g, float w, float floorY, CatBreed breed, CatAccessory acc)
    {
        DrawMiniFloor(g, w, floorY);
        float[] xs = { w * 0.24f, w * 0.52f, w * 0.78f };
        float[] ys = { floorY - 18f, floorY - 34f, floorY - 22f };
        for (int i = 0; i < 3; i++)
        {
            using var ib = new SolidBrush(i == 1 ? Color.FromArgb(150, 128, 198, 255) : Color.FromArgb(145, 244, 186, 128));
            using var ip = PatiTheme.RoundRect(new RectangleF(xs[i] - 9f, ys[i], 18f, 16f), 4f);
            g.FillPath(ib, ip);
        }
        float seg = (_t * 0.85f) % 2f;
        int a = seg < 1f ? 0 : 1;
        float f = seg - a;
        float cx = xs[a] + (xs[a + 1] - xs[a]) * f;
        float cy = ys[a] + (ys[a + 1] - ys[a]) * f - MathF.Sin(f * MathF.PI) * 16f;
        CatRenderer.DrawCat(g, cx, cy, new CatRenderInput
        {
            Breed = breed, Accessory = acc, State = CatAnimState.Jump, Facing = 1, Time = _t, AnimPhase = _t * 10f, Scale = 0.52f, IsGrounded = false
        });
    }

    private void DrawCozySpots(Graphics g, float w, float floorY, CatBreed breed, CatAccessory acc)
    {
        DrawMiniFloor(g, w, floorY);
        float zAge = (_t * 0.7f) % 1.4f;
        var zs = new List<CatVisualParticle> { new() { Kind = 1, X = 14f, Y = -28f - zAge * 8f, Age = zAge, MaxAge = 1.4f, Size = 7.5f } };
        CatRenderer.DrawCat(g, w * 0.52f, floorY, new CatRenderInput
        {
            Breed = breed, Accessory = acc, State = CatAnimState.Sleep,
            Facing = 1, Time = _t, Scale = 0.62f,
            SpotAlpha = 1f, SpotThemeIdx = 0, ShowDreamBubble = true,
            PawTrail = new[] { new CatPawPrint(-28f, -1f, 0.75f), new CatPawPrint(-42f, -1f, 0.35f) },
            Particles = zs
        });
    }

    private void DrawCatsPlay(Graphics g, float w, float floorY, CatBreed b0, CatAccessory a0, CatBreed b1, CatAccessory a1)
    {
        DrawMiniFloor(g, w, floorY);
        float mid = w * 0.5f + MathF.Sin(_t * 1.6f) * (w * 0.22f);
        int dir = MathF.Cos(_t * 1.6f) >= 0 ? 1 : -1;
        CatRenderer.DrawCat(g, mid + dir * 20f, floorY, new CatRenderInput
        {
            Breed = b1, Accessory = a1, State = CatAnimState.Walk, Facing = dir, Time = _t, AnimPhase = _t * 15f, Scale = 0.52f
        });
        var hearts = new List<CatVisualParticle> { new() { Kind = 0, X = 0, Y = -46, Age = (_t * 0.9f) % 1f, MaxAge = 1f, Size = 5.5f } };
        CatRenderer.DrawCat(g, mid - dir * 20f, floorY, new CatRenderInput
        {
            Breed = b0, Accessory = a0, State = CatAnimState.Chase, Facing = dir, Time = _t, AnimPhase = _t * 18f, Scale = 0.52f, Particles = hearts
        });
    }

    private void DrawMouseReact(Graphics g, float w, float floorY, CatBreed breed, CatAccessory acc)
    {
        DrawMiniFloor(g, w, floorY);
        float curX = w * 0.52f + MathF.Sin(_t * 1.5f) * (w * 0.34f);
        float curY = floorY - 30f + MathF.Cos(_t * 2.1f) * 8f;
        float catX = _settings.FollowCursorAlways
            ? w * 0.52f + MathF.Sin(_t * 1.5f - 0.55f) * (w * 0.26f)
            : w * 0.44f;
        int dir = curX >= catX ? 1 : -1;
        bool near = MathF.Abs(curX - catX) < 34f && _settings.ReactToHover;
        float jumpY = near ? -MathF.Abs(MathF.Sin(_t * 7f)) * 12f : 0f;

        CatRenderer.DrawCat(g, catX, floorY + jumpY, new CatRenderInput
        {
            Breed = breed, Accessory = acc,
            State = _settings.FollowCursorAlways ? CatAnimState.Walk : CatAnimState.Sit,
            Facing = dir, Time = _t, AnimPhase = _t * 11f, Scale = 0.62f,
            LookX = _settings.LookAtCursor ? 0.75f : 0f,
            LookY = _settings.LookAtCursor ? -0.35f : 0f,
            Particles = near ? new[] { new CatVisualParticle { Kind = 3, X = 0, Y = -48, Age = 0.2f, MaxAge = 1f, Size = 5f } } : null
        });
        DrawMiniCursor(g, curX, curY);
    }

    private static void DrawMiniCursor(Graphics g, float x, float y)
    {
        PointF[] arrow = { new(x, y), new(x, y + 13f), new(x + 3.6f, y + 9.6f), new(x + 8.6f, y + 9.6f) };
        using var b = new SolidBrush(Color.FromArgb(245, 250, 252, 255));
        using var p = new Pen(Color.FromArgb(200, 24, 22, 36), 1f);
        g.FillPolygon(b, arrow);
        g.DrawPolygon(p, arrow);
    }
}
