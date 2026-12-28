using System.Drawing;
using System.Drawing.Drawing2D;

namespace PatiDesk;

public enum CatAnimState
{
    Idle,
    Walk,
    Sit,
    Sleep,
    Loaf,
    Jump,
    Fall,
    Climb,
    Stretch,
    Petted,
    Grabbed,
    Chase,
    Nibble,
    Panic,
    PushSnow
}

public sealed class CatVisualParticle
{
    public int Kind; // 0=heart, 1=zzz, 2=dust, 3=sparkle, 4=exclamation
    public float X, Y, Vx, Vy, Age, MaxAge, Size;
}

public readonly record struct CatPawPrint(float Dx, float Dy, float Alpha);

public sealed class CatRenderInput
{
    public CatBreed Breed;
    public CatAccessory Accessory;
    public string Name = "";
    public bool ShowName;
    public bool ShowShadow = true;
    public CatAnimState State;
    public int Facing = 1; // +1 right, -1 left
    public float Time;
    public float AnimPhase;
    public float Blink; // 0 open .. 1 closed
    public float LookX; // -1..1
    public float LookY; // -1..1
    public float SquashX = 1f;
    public float SquashY = 1f;
    public float GrabTiltDeg;
    public float Scale = 1f;
    public bool IsGrounded = true;
    public float CarriedSnowballRadius; // > 0 draws growing rolling ball ahead of cat during PushSnow
    public float SnowballAngle;
    public SeasonTheme Season = SeasonTheme.Winter;
    public float SpotAlpha;      // 0..1 cozy mini pillow / rug / tiny spot props under & beside cat
    public int SpotThemeIdx;     // 0=peach, 1=mint, 2=lavender
    public bool FreeShelf;       // draws cute floating mini wooden shelf when placed in open desktop space
    public float FreeShelfOffsetX;
    public bool ShowDreamBubble; // subtle mini dream cloud while sleeping
    public IReadOnlyList<CatPawPrint>? PawTrail;
    public IReadOnlyList<CatVisualParticle>? Particles;
}

/// <summary>
/// Soft, lineless, plush storybook semi-realistic kitten renderer.
/// Uses continuous Bezier silhouettes, multi-stop volumetric fur gradients,
/// clipped watercolor markings, blended limb transitions, glossy multi-layered
/// glass eyes, curved translucent whiskers, and cozy shaded props.
/// </summary>
public static class CatRenderer
{
    private static readonly Dictionary<int, Font> BoldFontCache = new();
    private static readonly object FontCacheLock = new();

    private static Font GetBoldFont(float sizePt)
    {
        int key = Math.Clamp((int)MathF.Round(sizePt * 2f), 14, 72);
        lock (FontCacheLock)
        {
            if (!BoldFontCache.TryGetValue(key, out var f))
            {
                f = new Font("Segoe UI", key * 0.5f, FontStyle.Bold);
                BoldFontCache[key] = f;
            }
            return f;
        }
    }

    private sealed record BreedPalette(
        Color FurLight,
        Color FurMid,
        Color FurDeep,
        Color FurRim,
        Color Belly,
        Color Stripe,
        Color PatchDark,
        Color EarInner,
        Color EarFluff,
        Color Nose,
        Color EyeTop,
        Color EyeMid,
        Color EyeBottom,
        Color Whisker,
        bool HasTabbyStripes,
        bool HasTuxedoBib,
        bool IsCalico,
        bool IsSiamese);

    private static BreedPalette PaletteOf(CatBreed breed) => breed switch
    {
        CatBreed.Tuxedo => new(
            Color.FromArgb(88, 92, 108), Color.FromArgb(46, 48, 60), Color.FromArgb(24, 26, 36), Color.FromArgb(16, 17, 24),
            Color.FromArgb(252, 250, 248), Color.FromArgb(30, 32, 42), Color.FromArgb(20, 22, 30),
            Color.FromArgb(242, 176, 188), Color.FromArgb(246, 242, 244), Color.FromArgb(240, 142, 158),
            Color.FromArgb(42, 114, 58), Color.FromArgb(98, 194, 86), Color.FromArgb(196, 244, 134),
            Color.FromArgb(205, 242, 242, 248),
            HasTabbyStripes: false, HasTuxedoBib: true, IsCalico: false, IsSiamese: false),

        CatBreed.VoidBlack => new(
            Color.FromArgb(92, 92, 118), Color.FromArgb(44, 44, 62), Color.FromArgb(22, 22, 34), Color.FromArgb(14, 14, 22),
            Color.FromArgb(62, 62, 82), Color.FromArgb(28, 28, 42), Color.FromArgb(20, 20, 30),
            Color.FromArgb(156, 108, 132), Color.FromArgb(98, 96, 122), Color.FromArgb(116, 90, 106),
            Color.FromArgb(164, 98, 12), Color.FromArgb(236, 178, 36), Color.FromArgb(255, 238, 126),
            Color.FromArgb(170, 208, 212, 232),
            HasTabbyStripes: false, HasTuxedoBib: false, IsCalico: false, IsSiamese: false),

        CatBreed.SnowWhite => new(
            Color.FromArgb(255, 255, 253), Color.FromArgb(242, 239, 244), Color.FromArgb(206, 204, 218), Color.FromArgb(164, 160, 180),
            Color.FromArgb(255, 255, 255), Color.FromArgb(218, 216, 228), Color.FromArgb(214, 210, 224),
            Color.FromArgb(248, 182, 196), Color.FromArgb(255, 252, 253), Color.FromArgb(246, 148, 168),
            Color.FromArgb(30, 96, 178), Color.FromArgb(78, 166, 242), Color.FromArgb(172, 228, 255),
            Color.FromArgb(165, 162, 158, 178),
            HasTabbyStripes: false, HasTuxedoBib: false, IsCalico: false, IsSiamese: false),

        CatBreed.Calico => new(
            Color.FromArgb(255, 251, 242), Color.FromArgb(244, 232, 214), Color.FromArgb(208, 192, 170), Color.FromArgb(136, 114, 94),
            Color.FromArgb(255, 253, 248), Color.FromArgb(232, 128, 56), Color.FromArgb(74, 54, 46),
            Color.FromArgb(246, 182, 190), Color.FromArgb(255, 249, 240), Color.FromArgb(242, 142, 152),
            Color.FromArgb(104, 80, 20), Color.FromArgb(176, 156, 48), Color.FromArgb(238, 222, 112),
            Color.FromArgb(170, 164, 150, 138),
            HasTabbyStripes: false, HasTuxedoBib: false, IsCalico: true, IsSiamese: false),

        CatBreed.SilverTabby => new(
            Color.FromArgb(222, 226, 234), Color.FromArgb(168, 174, 188), Color.FromArgb(112, 118, 134), Color.FromArgb(74, 80, 96),
            Color.FromArgb(248, 248, 252), Color.FromArgb(76, 82, 98), Color.FromArgb(62, 68, 82),
            Color.FromArgb(238, 178, 190), Color.FromArgb(248, 248, 252), Color.FromArgb(228, 142, 158),
            Color.FromArgb(36, 108, 66), Color.FromArgb(92, 186, 114), Color.FromArgb(182, 242, 166),
            Color.FromArgb(195, 244, 246, 252),
            HasTabbyStripes: true, HasTuxedoBib: false, IsCalico: false, IsSiamese: false),

        CatBreed.Siamese => new(
            Color.FromArgb(254, 246, 230), Color.FromArgb(234, 216, 186), Color.FromArgb(190, 168, 136), Color.FromArgb(112, 86, 68),
            Color.FromArgb(255, 249, 238), Color.FromArgb(94, 68, 54), Color.FromArgb(76, 54, 44),
            Color.FromArgb(152, 116, 106), Color.FromArgb(224, 208, 188), Color.FromArgb(114, 82, 72),
            Color.FromArgb(22, 78, 174), Color.FromArgb(72, 156, 244), Color.FromArgb(168, 224, 255),
            Color.FromArgb(185, 242, 232, 218),
            HasTabbyStripes: false, HasTuxedoBib: false, IsCalico: false, IsSiamese: true),

        _ => new( // OrangeTabby — warm sunlit marmalade kitten with plush cream muzzle & chest!
            Color.FromArgb(255, 206, 136), Color.FromArgb(238, 148, 68), Color.FromArgb(190, 98, 36), Color.FromArgb(128, 64, 26),
            Color.FromArgb(255, 249, 236), Color.FromArgb(174, 76, 22), Color.FromArgb(156, 66, 20),
            Color.FromArgb(248, 178, 176), Color.FromArgb(255, 245, 228), Color.FromArgb(242, 128, 134),
            Color.FromArgb(46, 114, 38), Color.FromArgb(118, 198, 68), Color.FromArgb(214, 244, 126),
            Color.FromArgb(205, 255, 249, 238),
            HasTabbyStripes: true, HasTuxedoBib: false, IsCalico: false, IsSiamese: false)
    };

    public static void DrawCat(Graphics g, float anchorX, float anchorY, CatRenderInput inp)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        var p = PaletteOf(inp.Breed);
        float s = inp.Scale;

        // Tiny fading bean paw-print trail left right behind walking cats!
        if (inp.PawTrail is { Count: > 0 })
            DrawPawTrail(g, anchorX, anchorY, s, inp.PawTrail);

        // Cute plush quilted pastel cushion when user places a cat on open desktop space!
        if (inp.FreeShelf && inp.IsGrounded && inp.State != CatAnimState.Grabbed)
            DrawMiniFloatingShelf(g, anchorX + inp.FreeShelfOffsetX, anchorY, s, inp.SpotThemeIdx);

        // Cozy little spot vignette (mini cushion/rug + tiny signature items per cat — skip duplicate cushion on FreeShelf!)
        if (!inp.FreeShelf && inp.SpotAlpha > 0.02f && inp.IsGrounded && inp.State is CatAnimState.Sleep or CatAnimState.Loaf or CatAnimState.Sit or CatAnimState.Idle or CatAnimState.Petted)
            DrawCozySpotUnderlay(g, anchorX, anchorY, s, inp);

        // Soft feathered ground contact shadow
        if (inp.ShowShadow && inp.IsGrounded && inp.State != CatAnimState.Grabbed)
        {
            float shW = (inp.State is CatAnimState.Loaf or CatAnimState.Sleep ? 66f : 50f) * s;
            float shH = 10f * s;
            DrawSoftEllipse(g, anchorX, anchorY - 0.8f * s, shW * 0.5f, shH * 0.5f, Color.FromArgb(74, 16, 14, 22));
        }

        var st = g.Save();
        g.TranslateTransform(anchorX, anchorY);
        if (inp.State == CatAnimState.Grabbed) g.RotateTransform(inp.GrabTiltDeg);
        g.ScaleTransform(inp.Facing * inp.SquashX, inp.SquashY);

        switch (inp.State)
        {
            case CatAnimState.Sleep: DrawSleepPose(g, s, p, inp); break;
            case CatAnimState.Loaf: DrawLoafPose(g, s, p, inp); break;
            case CatAnimState.Sit:
            case CatAnimState.Petted: DrawSitPose(g, s, p, inp); break;
            case CatAnimState.Stretch: DrawStretchPose(g, s, p, inp); break;
            case CatAnimState.Grabbed: DrawGrabbedPose(g, s, p, inp); break;
            case CatAnimState.Climb: DrawClimbPose(g, s, p, inp); break;
            default: DrawStandingPose(g, s, p, inp); break;
        }

        g.Restore(st);

        // Sweet translucent mini dream bubble beside sleeping kitten (tiny crescent/fish!)
        if (inp.ShowDreamBubble && inp.State == CatAnimState.Sleep && inp.SpotAlpha > 0.25f)
            DrawDreamBubble(g, anchorX, anchorY, s, inp.Facing, inp.Time, inp.SpotAlpha, inp.SpotThemeIdx);

        if (inp.Particles is not null)
            DrawParticles(g, anchorX, anchorY, s, inp.Particles);

        if (inp.ShowName && !string.IsNullOrWhiteSpace(inp.Name))
        {
            var f = GetBoldFont(Math.Max(7.5f, 8.2f * Math.Min(s, 1.35f)));
            var sz = g.MeasureString(inp.Name, f);
            float bx = anchorX - sz.Width * 0.5f - 6f;
            float by = anchorY - 68f * s - sz.Height;
            using var bg = new SolidBrush(Color.FromArgb(190, 22, 24, 34));
            using var path = RoundRect(bx, by, sz.Width + 12f, sz.Height + 2f, 7f);
            g.FillPath(bg, path);
            using var fg = new SolidBrush(Color.FromArgb(248, 246, 242));
            g.DrawString(inp.Name, f, fg, bx + 6f, by + 1f);
        }
    }

    private static void DrawSoftEllipse(Graphics g, float cx, float cy, float rx, float ry, Color centerCol)
    {
        if (rx <= 0.5f || ry <= 0.5f) return;
        using var path = new GraphicsPath();
        path.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
        using var pb = new PathGradientBrush(path)
        {
            CenterColor = centerCol,
            SurroundColors = new[] { Color.FromArgb(0, centerCol) }
        };
        g.FillPath(pb, path);
    }

    private static void DrawPlushPath(Graphics g, GraphicsPath path, BreedPalette p, RectangleF bounds, bool subtleRim = true)
    {
        using (var lg = new LinearGradientBrush(
            new PointF(bounds.X, bounds.Y - 1f),
            new PointF(bounds.X + bounds.Width * 0.16f, bounds.Bottom + 1f),
            p.FurLight, p.FurDeep))
        {
            lg.InterpolationColors = new ColorBlend(3)
            {
                Colors = new[] { p.FurLight, p.FurMid, p.FurDeep },
                Positions = new[] { 0f, 0.54f, 1f }
            };
            g.FillPath(lg, path);
        }

        // Ultra-subtle velvety rim glow for dark coats, gentle tint for light coats (zero hard ink line!)
        if (subtleRim)
        {
            Color rimCol = p.FurMid.GetBrightness() < 0.30f
                ? Color.FromArgb(46, 178, 184, 218)
                : Color.FromArgb(38, p.FurRim);
            using var rim = new Pen(rimCol, 0.9f) { LineJoin = LineJoin.Round };
            g.DrawPath(rim, path);
        }
    }

    /// <summary>
    /// Smooth continuous tapered cubic-Bezier plush tail silhouette with clipped
    /// watercolor stripes, soft lighting gradient, and zero caterpillar segments!
    /// </summary>
    private static void DrawFluffyTail(Graphics g, float s, BreedPalette p, float x0, float y0, float phase, float lift = 1f, float curl = 1f, float baseThick = 8.4f)
    {
        float sway = MathF.Sin(phase) * 6.8f * s;
        float sway2 = MathF.Cos(phase * 0.85f) * 4.5f * s;

        PointF p0 = new(x0, y0);
        PointF p1 = new(x0 - 11f * s, y0 - 5f * s * lift + sway * 0.25f);
        PointF p2 = new(x0 - 19f * s + sway2 * 0.4f, y0 - 19f * s * lift);
        PointF p3 = new(x0 - 11f * s * curl + sway, y0 - 30.5f * s * lift);

        DrawBezierPlume(g, s, p, p0, p1, p2, p3, baseThick, drawTipAccent: true);
    }

    private static void DrawBezierPlume(Graphics g, float s, BreedPalette p, PointF p0, PointF p1, PointF p2, PointF p3, float baseThick, bool drawTipAccent)
    {
        const int n = 16;
        var centers = new PointF[n + 1];
        var leftPts = new PointF[n + 1];
        var rightPts = new PointF[n + 1];

        for (int i = 0; i <= n; i++)
            centers[i] = EvalBezier(p0, p1, p2, p3, i / (float)n);

        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n;
            PointF a = centers[Math.Max(0, i - 1)];
            PointF b = centers[Math.Min(n, i + 1)];
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float len = MathF.Max(0.01f, MathF.Sqrt(dx * dx + dy * dy));
            float nx = -dy / len, ny = dx / len;
            // Plush fuller mid-plume tapering delicately near the rounded tip
            float halfW = (baseThick * (0.50f + 0.54f * MathF.Sin(t * MathF.PI * 0.88f)) + (1f - t) * 1.0f) * 0.5f * s;
            if (i == n) halfW *= 0.96f;
            leftPts[i] = new PointF(centers[i].X + nx * halfW, centers[i].Y + ny * halfW);
            rightPts[i] = new PointF(centers[i].X - nx * halfW, centers[i].Y - ny * halfW);
        }

        // Smooth rounded fluffy tip cap extending slightly forward along tangent
        PointF tipDir = new(centers[n].X - centers[n - 1].X, centers[n].Y - centers[n - 1].Y);
        float tipLen = MathF.Max(0.01f, MathF.Sqrt(tipDir.X * tipDir.X + tipDir.Y * tipDir.Y));
        PointF tipApex = new(
            centers[n].X + (tipDir.X / tipLen) * 1.6f * s,
            centers[n].Y + (tipDir.Y / tipLen) * 1.6f * s);

        var outline = new List<PointF>(n * 2 + 3);
        outline.AddRange(leftPts);
        outline.Add(tipApex);
        for (int i = n; i >= 0; i--) outline.Add(rightPts[i]);

        using var path = new GraphicsPath();
        path.AddClosedCurve(outline.ToArray(), 0.35f);

        Color tailLight = p.IsSiamese ? Color.FromArgb(124, 96, 80) : (p.IsCalico ? Color.FromArgb(248, 158, 84) : p.FurLight);
        Color tailMid = p.IsSiamese ? p.PatchDark : (p.IsCalico ? p.Stripe : p.FurMid);
        Color tailDeep = p.IsSiamese ? Color.FromArgb(52, 36, 28) : (p.IsCalico ? Color.FromArgb(166, 74, 24) : p.FurDeep);

        var bounds = path.GetBounds();
        if (bounds.Width < 1f || bounds.Height < 1f) return;

        using (var lg = new LinearGradientBrush(
            new PointF(bounds.X, bounds.Y),
            new PointF(bounds.Right, bounds.Bottom),
            tailLight, tailDeep))
        {
            lg.InterpolationColors = new ColorBlend(3)
            {
                Colors = new[] { tailLight, tailMid, tailDeep },
                Positions = new[] { 0f, 0.50f, 1f }
            };
            g.FillPath(lg, path);
        }

        // Clipped markings: soft watercolor tabby bands, tuxedo brushed tip, smooth edge sheen
        var prevClip = g.Clip;
        g.SetClip(path, CombineMode.Intersect);
        if (p.HasTabbyStripes)
        {
            using var bandP = new Pen(Color.FromArgb(108, p.Stripe), 3.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            for (int k = 1; k <= 4; k++)
            {
                int idx = Math.Clamp((int)(k * (n / 5.2f)), 1, n - 1);
                g.DrawLine(bandP, leftPts[idx], rightPts[idx]);
            }
        }
        else if (drawTipAccent && p.HasTuxedoBib)
        {
            // Brushed snowy tip softly integrated inside the tuxedo tail!
            DrawSoftEllipse(g, centers[n].X, centers[n].Y, 6.2f * s, 6.2f * s, Color.FromArgb(242, p.Belly));
        }

        // Soft top-side silky fur highlight ribbon
        using (var hiP = new Pen(Color.FromArgb(62, tailLight), 2.1f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawCurve(hiP, new[] { leftPts[2], leftPts[n / 2], leftPts[n - 2] }, 0.35f);
        g.Clip = prevClip;

        Color rimCol = tailMid.GetBrightness() < 0.30f
            ? Color.FromArgb(42, 178, 184, 218)
            : Color.FromArgb(32, p.FurRim);
        using var rim = new Pen(rimCol, 0.85f) { LineJoin = LineJoin.Round };
        g.DrawPath(rim, path);
    }

    private static void DrawSoftLeg(Graphics g, float s, BreedPalette p, float hipX, float hipY, float footX, float footY, bool isBack, float topW = 9.8f, float botW = 6.8f, bool blendHip = true)
    {
        float dx = footX - hipX, dy = footY - hipY;
        float len = MathF.Max(1f, MathF.Sqrt(dx * dx + dy * dy));
        float nx = -dy / len, ny = dx / len;
        // Subtle natural bend inward/forward so legs feel soft & organic instead of rigid poles
        float midX = (hipX + footX) * 0.5f - nx * 0.8f * s;
        float midY = (hipY + footY) * 0.5f - ny * 0.8f * s;
        float midW = (topW + botW) * 0.52f;

        PointF[] pts =
        {
            new(hipX + nx * topW * 0.52f * s, hipY + ny * topW * 0.52f * s),
            new(midX + nx * midW * 0.5f * s, midY + ny * midW * 0.5f * s),
            new(footX + nx * botW * 0.5f * s, footY + ny * botW * 0.5f * s),
            new(footX - nx * botW * 0.5f * s, footY - ny * botW * 0.5f * s),
            new(midX - nx * midW * 0.5f * s, midY - ny * midW * 0.5f * s),
            new(hipX - nx * topW * 0.52f * s, hipY - ny * topW * 0.52f * s),
        };

        using var path = new GraphicsPath();
        path.AddClosedCurve(pts, 0.35f);

        Color colTop = p.IsSiamese ? Color.FromArgb(156, 128, 104) : (isBack ? p.FurDeep : p.FurMid);
        Color colBot = p.IsSiamese ? p.PatchDark : (isBack ? Lerp(p.FurDeep, p.FurMid, 0.28f) : p.FurLight);
        using (var lg = new LinearGradientBrush(new PointF(hipX, hipY), new PointF(footX, footY), colTop, colBot))
            g.FillPath(lg, path);

        // Seamless feathered hip transition into torso (eliminates overlapping circle seam!)
        if (blendHip)
            DrawSoftEllipse(g, hipX, hipY, topW * 0.72f * s, topW * 0.68f * s, Color.FromArgb(isBack ? 200 : 185, colTop));

        // Plump cushioned plush paw
        Color pawCol = p.IsSiamese ? p.PatchDark : p.Belly;
        using (var pb = new LinearGradientBrush(
            new PointF(footX, footY - 3.6f * s), new PointF(footX, footY + 3.4f * s),
            Lerp(pawCol, Color.White, 0.14f), Lerp(pawCol, p.FurRim, 0.14f)))
        {
            g.FillEllipse(pb, footX - 4.7f * s, footY - 2.9f * s, 9.8f * s, 5.9f * s);
        }
        // Subtle tiny toe creases
        using var toeP = new Pen(Color.FromArgb(46, p.FurRim), 0.9f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(toeP, footX + 0.6f * s, footY + 0.2f * s, 2.0f * s, 2.6f * s, -40, 120);
        g.DrawArc(toeP, footX + 2.5f * s, footY + 0.0f * s, 2.0f * s, 2.6f * s, -40, 120);
    }

    private static void DrawStandingPose(Graphics g, float s, BreedPalette p, CatRenderInput inp)
    {
        bool pushing = inp.State == CatAnimState.PushSnow;
        bool panicking = inp.State == CatAnimState.Panic;
        bool moving = inp.State is CatAnimState.Walk or CatAnimState.Chase or CatAnimState.Panic or CatAnimState.PushSnow;
        float bob = moving ? MathF.Abs(MathF.Sin(inp.AnimPhase)) * (panicking ? -3.4f : (pushing ? -1.8f : -2.4f)) * s : MathF.Sin(inp.Time * 2.4f) * 0.85f * s;
        float legAmp = panicking ? 12.5f * s : (inp.State == CatAnimState.Chase ? 11f * s : (pushing ? 6.2f * s : (inp.State == CatAnimState.Walk ? 7.4f * s : 0f)));
        float liftAmp = panicking ? 6.0f * s : (inp.State == CatAnimState.Chase ? 5.2f * s : (pushing ? 2.6f * s : (inp.State == CatAnimState.Walk ? 3.5f * s : 0f)));
        float airSpread = inp.State is CatAnimState.Jump or CatAnimState.Fall ? 8.2f * s : 0f;
        float stride = MathF.Sin(inp.AnimPhase);

        float tailLift = panicking ? 1.28f : (pushing ? 0.45f : (inp.State == CatAnimState.Chase ? 0.58f : 1.0f));
        float tailFreq = panicking ? 14f : (inp.State == CatAnimState.Chase ? 8.5f : (moving ? 5.0f : 2.3f));
        DrawFluffyTail(g, s, p, -16f * s, -20.5f * s + bob, inp.Time * tailFreq, tailLift, panicking ? 0.65f : 1.0f, panicking ? 10.6f : 8.4f);

        float l1Lift = moving ? MathF.Max(0, MathF.Cos(inp.AnimPhase)) * liftAmp : 0f;
        float l2Lift = moving ? MathF.Max(0, -MathF.Cos(inp.AnimPhase)) * liftAmp : 0f;

        // Far legs (softly shaded deeper)
        DrawSoftLeg(g, s, p, -11.5f * s, -15f * s + bob, -13f * s - stride * legAmp - airSpread, -2.5f * s - l2Lift, isBack: true);
        DrawSoftLeg(g, s, p, 9.5f * s, -15f * s + bob, (pushing ? 13.5f : 10.5f) * s + stride * legAmp + airSpread * 0.55f, (pushing ? -6.5f : -2.5f) * s - l1Lift, isBack: true);

        // Organic curved plump kitten torso (slightly lower crouch when pushing snow!)
        float bodyY = (pushing ? -25.5f : -29f) * s + bob;
        using var torso = new GraphicsPath();
        torso.AddClosedCurve(new[]
        {
            new PointF(-19.5f * s, bodyY + 10.5f * s),
            new PointF(-15.5f * s, bodyY + 1.5f * s),
            new PointF(-2.0f * s, bodyY + 0.5f * s),
            new PointF(14.0f * s, bodyY + 1.8f * s),
            new PointF(19.5f * s, bodyY + 11.2f * s),
            new PointF(12.5f * s, bodyY + 20.0f * s),
            new PointF(-2.5f * s, bodyY + 21.0f * s),
            new PointF(-15.0f * s, bodyY + 18.8f * s),
        }, 0.48f);
        DrawPlushPath(g, torso, p, new RectangleF(-20f * s, bodyY, 40f * s, 21f * s), subtleRim: true);
        DrawBodyMarkings(g, s, p, torso, -20f * s, bodyY, 40f * s, 21f * s);

        // Cozy fluffy underbelly & chest cloud clipped softly inside torso
        var prevClip = g.Clip;
        g.SetClip(torso, CombineMode.Intersect);
        DrawSoftEllipse(g, 0f, bodyY + 19f * s, 14f * s, 6f * s, Color.FromArgb(p.IsSiamese ? 75 : 190, p.Belly));
        if (!p.IsSiamese || p.HasTuxedoBib)
            DrawSoftEllipse(g, 14f * s, bodyY + 11.5f * s, 9.5f * s, 8.2f * s, Color.FromArgb(205, p.Belly));
        g.Clip = prevClip;

        // Near legs (pushing front paws reach forward into snowball; hips blend cleanly under crouched torso!)
        DrawSoftLeg(g, s, p, -10.5f * s, (pushing ? -11.5f : -15.5f) * s + bob, -9.5f * s + stride * legAmp - airSpread * 0.35f, -2.5f * s - l1Lift, isBack: false);
        DrawSoftLeg(g, s, p, 11.5f * s, (pushing ? -11.5f : -15.5f) * s + bob, (pushing ? 17.5f : 11.5f) * s - stride * legAmp + airSpread, (pushing ? -7.5f : -2.5f) * s - l2Lift, isBack: false);

        // Growing rolling seasonal ball pushed right ahead of the kitten's paws!
        if (pushing && inp.CarriedSnowballRadius > 1.5f)
        {
            float sr = inp.CarriedSnowballRadius * s;
            SnowWindowEngine.DrawSnowballGdi(g, 18.5f * s + sr, -sr, sr, inp.SnowballAngle, inp.Season);
        }

        float headDip = inp.State == CatAnimState.Nibble ? 8.5f * s + MathF.Sin(inp.Time * 14f) * 2.0f * s : (pushing ? 4.8f * s : 0f);
        float headTilt = inp.State == CatAnimState.Nibble ? 17f : (pushing ? 11f : (panicking ? -8f : (inp.State == CatAnimState.Chase ? 6f : MathF.Sin(inp.Time * 1.6f) * 2.0f)));
        DrawNeckAccessory(g, s, inp.Accessory, 11.5f * s, bodyY + 5f * s + headDip * 0.35f);
        DrawHead(g, s, p, (pushing ? 16.5f : 14f) * s, bodyY - 4.5f * s + headDip, headTilt, inp, forceSurprised: panicking);
    }

    private static void DrawSitPose(Graphics g, float s, BreedPalette p, CatRenderInput inp)
    {
        float breath = MathF.Sin(inp.Time * 2.2f) * 0.85f * s;
        float bounce = inp.State == CatAnimState.Petted ? MathF.Abs(MathF.Sin(inp.Time * 7.5f)) * -2.2f * s : 0f;

        DrawFluffyTail(g, s, p, -10f * s, -8f * s, inp.Time * (inp.State == CatAnimState.Petted ? 6.0f : 2.1f), 0.72f, 0.38f, baseThick: 9.0f);

        // Pear-shaped cozy plush sitting body
        float by = -32.5f * s + breath + bounce;
        using var body = new GraphicsPath();
        body.AddBezier(new PointF(-12f * s, by + 6f * s), new PointF(-18.5f * s, by + 20f * s), new PointF(-15.5f * s, -2f * s), new PointF(0, -1.5f * s));
        body.AddBezier(new PointF(0, -1.5f * s), new PointF(15.5f * s, -2f * s), new PointF(16.5f * s, by + 20f * s), new PointF(11f * s, by + 6f * s));
        body.AddBezier(new PointF(11f * s, by + 6f * s), new PointF(6f * s, by - 1f * s), new PointF(-6f * s, by - 1f * s), new PointF(-12f * s, by + 6f * s));
        DrawPlushPath(g, body, p, new RectangleF(-17f * s, by, 33f * s, 32f * s), subtleRim: true);
        DrawBodyMarkings(g, s, p, body, -17f * s, by, 33f * s, 32f * s);

        // Fluffy cream chest cloud clipped softly inside body
        var prevClip = g.Clip;
        g.SetClip(body, CombineMode.Intersect);
        DrawSoftEllipse(g, 5.2f * s, by + 13.5f * s, 10.5f * s, 11.5f * s, Color.FromArgb(p.IsSiamese ? 95 : 235, p.Belly));
        g.Clip = prevClip;

        // Neat tucked plush front paws
        DrawSoftLeg(g, s, p, 1.5f * s, -14.5f * s + bounce, 2.2f * s, -2.5f * s, isBack: false, topW: 8.6f, botW: 6.4f);
        DrawSoftLeg(g, s, p, 9.5f * s, -14.5f * s + bounce, 10.2f * s, -2.5f * s, isBack: false, topW: 8.6f, botW: 6.4f);

        float headTilt = inp.State == CatAnimState.Petted ? MathF.Sin(inp.Time * 6f) * 5f : MathF.Sin(inp.Time * 1.1f) * 2.2f;
        DrawNeckAccessory(g, s, inp.Accessory, 4.2f * s, by + 5.2f * s);
        DrawHead(g, s, p, 4.2f * s, by - 6.0f * s, headTilt, inp);
    }

    private static void DrawLoafPose(Graphics g, float s, BreedPalette p, CatRenderInput inp)
    {
        float breath = MathF.Sin(inp.Time * 1.6f) * 0.95f * s;
        DrawFluffyTail(g, s, p, -24.5f * s, -7.8f * s, inp.Time * 1.4f, 0.36f, 1.25f, baseThick: 7.8f);

        // Soft stretched front paws resting forward
        Color pawCol = p.IsSiamese ? p.PatchDark : p.Belly;
        using (var pb = new LinearGradientBrush(new PointF(14f * s, -9f * s), new PointF(14f * s, -1f * s), p.FurMid, p.FurDeep))
            g.FillEllipse(pb, 12.5f * s, -8.5f * s, 19.5f * s, 7.6f * s);
        using (var tip = new SolidBrush(pawCol))
            g.FillEllipse(tip, 22.8f * s, -8.0f * s, 9.4f * s, 6.8f * s);
        using (var toeP = new Pen(Color.FromArgb(46, p.FurRim), 0.9f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(toeP, 28.0f * s, -5.6f * s, 2.2f * s, 2.8f * s, -40, 120);

        using var body = new GraphicsPath();
        body.AddEllipse(-27f * s, -21f * s + breath, 50f * s, 20f * s);
        DrawPlushPath(g, body, p, new RectangleF(-27f * s, -21f * s + breath, 50f * s, 20f * s), subtleRim: true);
        DrawBodyMarkings(g, s, p, body, -27f * s, -21f * s + breath, 50f * s, 20f * s);

        var prevClip = g.Clip;
        g.SetClip(body, CombineMode.Intersect);
        DrawSoftEllipse(g, 1f * s, -3.5f * s, 19f * s, 5.2f * s, Color.FromArgb(p.IsSiamese ? 70 : 195, p.Belly));
        g.Clip = prevClip;

        DrawNeckAccessory(g, s, inp.Accessory, 14.5f * s, -12.5f * s + breath * 0.5f);
        DrawHead(g, s, p, 16.5f * s, -21.5f * s + breath, 3.0f, inp, forceSleepy: false);
    }

    private static void DrawSleepPose(Graphics g, float s, BreedPalette p, CatRenderInput inp)
    {
        float breath = MathF.Sin(inp.Time * 1.35f) * 1.15f * s;
        using var ball = new GraphicsPath();
        ball.AddEllipse(-25f * s, -23f * s + breath, 50f * s, 22f * s);
        DrawPlushPath(g, ball, p, new RectangleF(-25f * s, -23f * s + breath, 50f * s, 22f * s), subtleRim: true);
        DrawBodyMarkings(g, s, p, ball, -25f * s, -23f * s + breath, 50f * s, 22f * s);

        // Silky continuous curled tail wrapping softly across the front
        DrawBezierPlume(g, s, p,
            new PointF(-21f * s, -8.5f * s),
            new PointF(-15f * s, -1.5f * s),
            new PointF(5f * s, -1.2f * s),
            new PointF(14.5f * s, -7.2f * s),
            baseThick: 7.4f, drawTipAccent: true);

        DrawHead(g, s, p, 12f * s, -15.5f * s + breath * 0.65f, 10.5f, inp, forceClosedEyes: true);
    }

    private static void DrawStretchPose(Graphics g, float s, BreedPalette p, CatRenderInput inp)
    {
        float wave = MathF.Sin(inp.Time * 3f) * 1.1f * s;
        // Root tail seamlessly inside the lifted plush rear
        DrawFluffyTail(g, s, p, -14.5f * s, -24.5f * s, inp.Time * 3f, 1.12f);
        DrawSoftLeg(g, s, p, -14.5f * s, -22f * s, -14.5f * s, -2.5f * s, isBack: true);
        DrawSoftLeg(g, s, p, -10.5f * s, -22f * s, -10.5f * s, -2.5f * s, isBack: false);
        DrawSoftLeg(g, s, p, 8f * s, -11f * s, 21f * s, -2.5f * s, isBack: true, topW: 8.6f, botW: 6.2f);

        using var body = new GraphicsPath();
        body.AddBezier(new PointF(-19f * s, -24f * s), new PointF(-11f * s, -36f * s), new PointF(4f * s, -20f * s), new PointF(17f * s, -12f * s + wave));
        body.AddBezier(new PointF(17f * s, -12f * s + wave), new PointF(17f * s, -3f * s), new PointF(-8f * s, -12f * s), new PointF(-19f * s, -24f * s));
        DrawPlushPath(g, body, p, new RectangleF(-19f * s, -36f * s, 36f * s, 32f * s), subtleRim: true);
        DrawBodyMarkings(g, s, p, body, -19f * s, -36f * s, 36f * s, 32f * s);

        DrawSoftLeg(g, s, p, 10f * s, -10f * s, 26f * s, -2.5f * s, isBack: false);
        DrawHead(g, s, p, 14.5f * s, -18.5f * s + wave, 14f, inp, forceClosedEyes: true);
    }

    /// <summary>
    /// Adorable dangling kitten lifted gently by the middle/scruff: relaxed curved
    /// torso, front paws tucked closely down in front, limp hind legs, bushy curled tail!
    /// </summary>
    private static void DrawGrabbedPose(Graphics g, float s, BreedPalette p, CatRenderInput inp)
    {
        float wiggle = MathF.Sin(inp.Time * 11f) * 3.0f * s;

        // Soft dangling curved tail hanging gracefully behind
        DrawBezierPlume(g, s, p,
            new PointF(-7f * s, -14f * s),
            new PointF(-16f * s, -4f * s),
            new PointF(-14f * s + wiggle * 0.5f, 8f * s),
            new PointF(-6f * s + wiggle, 14f * s),
            baseThick: 8.2f, drawTipAccent: true);

        // Relaxed dangling hind legs (slightly staggered & softly curved inward)
        DrawSoftLeg(g, s, p, -5.5f * s, -14f * s, -7.2f * s + wiggle * 0.45f, 6.5f * s, isBack: true, topW: 8.8f, botW: 6.2f);
        DrawSoftLeg(g, s, p, 6.0f * s, -14f * s, 4.8f * s - wiggle * 0.45f, 8.0f * s, isBack: false, topW: 8.8f, botW: 6.2f);

        // Slightly elongated pear-drop dangling kitten body (soft belly sag!)
        using var torso = new GraphicsPath();
        torso.AddClosedCurve(new[]
        {
            new PointF(-10.5f * s, -34f * s),
            new PointF(0f, -36.5f * s),
            new PointF(10.5f * s, -33.5f * s),
            new PointF(14.0f * s, -18f * s),
            new PointF(8.5f * s, -7.5f * s),
            new PointF(0f, -6.5f * s),
            new PointF(-9.5f * s, -8.5f * s),
            new PointF(-13.5f * s, -19f * s),
        }, 0.45f);
        DrawPlushPath(g, torso, p, new RectangleF(-14f * s, -37f * s, 28f * s, 31f * s), subtleRim: true);
        DrawBodyMarkings(g, s, p, torso, -14f * s, -37f * s, 28f * s, 31f * s);

        var prevClip = g.Clip;
        g.SetClip(torso, CombineMode.Intersect);
        DrawSoftEllipse(g, 2.0f * s, -19.5f * s, 8.8f * s, 11.2f * s, Color.FromArgb(p.IsSiamese ? 80 : 225, p.Belly));
        g.Clip = prevClip;

        // Cute front paws curled softly forward/down in front of chest (NOT splayed like a doll!)
        DrawSoftLeg(g, s, p, -6.5f * s, -29f * s, -4.5f * s + wiggle * 0.2f, -15f * s, isBack: false, topW: 7.4f, botW: 5.8f);
        DrawSoftLeg(g, s, p, 7.5f * s, -29f * s, 7.2f * s - wiggle * 0.2f, -14f * s, isBack: false, topW: 7.4f, botW: 5.8f);

        DrawNeckAccessory(g, s, inp.Accessory, 1.0f * s, -32f * s);
        DrawHead(g, s, p, 1.0f * s, -42.5f * s, MathF.Sin(inp.Time * 7f) * 3.5f, inp, forceSurprised: true);
    }

    private static void DrawClimbPose(Graphics g, float s, BreedPalette p, CatRenderInput inp)
    {
        float scramble = MathF.Sin(inp.Time * 16f) * 4f * s;
        DrawBezierPlume(g, s, p,
            new PointF(-8f * s, -12f * s),
            new PointF(-15f * s, -4f * s),
            new PointF(-12f * s, 8f * s),
            new PointF(-4f * s, 13f * s),
            baseThick: 8.0f, drawTipAccent: true);

        DrawSoftLeg(g, s, p, -8f * s, -12f * s, -11.5f * s, -2f * s + scramble, isBack: false);
        DrawSoftLeg(g, s, p, 8f * s, -12f * s, 11.5f * s, -2f * s - scramble, isBack: false);

        using var torso = new GraphicsPath();
        torso.AddEllipse(-13f * s, -37f * s, 26f * s, 30f * s);
        DrawPlushPath(g, torso, p, new RectangleF(-13f * s, -37f * s, 26f * s, 30f * s), subtleRim: true);
        DrawBodyMarkings(g, s, p, torso, -13f * s, -37f * s, 26f * s, 30f * s);

        DrawSoftLeg(g, s, p, -8f * s, -31f * s, -12f * s, -42f * s - scramble, isBack: false, topW: 7.4f, botW: 5.6f);
        DrawSoftLeg(g, s, p, 8f * s, -31f * s, 12f * s, -42f * s + scramble, isBack: false, topW: 7.4f, botW: 5.6f);
        DrawHead(g, s, p, 0f, -42.5f * s, -8f, inp);
    }

    private static void DrawBodyMarkings(Graphics g, float s, BreedPalette p, GraphicsPath clip, float bx, float by, float bw, float bh)
    {
        var prev = g.Clip;
        g.SetClip(clip, CombineMode.Intersect);
        if (p.IsCalico)
        {
            DrawSoftEllipse(g, bx + bw * 0.25f, by + bh * 0.28f, bw * 0.27f, bh * 0.36f, Color.FromArgb(228, p.Stripe));
            DrawSoftEllipse(g, bx + bw * 0.56f, by + bh * 0.24f, bw * 0.24f, bh * 0.30f, Color.FromArgb(220, p.PatchDark));
        }
        else if (p.HasTuxedoBib)
        {
            DrawSoftEllipse(g, bx + bw * 0.72f, by + bh * 0.68f, bw * 0.28f, bh * 0.36f, Color.FromArgb(245, p.Belly));
        }
        else if (p.HasTabbyStripes)
        {
            // Feathered watercolor tabby coat bands
            using var sp = new Pen(Color.FromArgb(98, p.Stripe), 4.0f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            for (int i = 0; i < 3; i++)
            {
                float sx = bx + bw * (0.24f + i * 0.17f);
                g.DrawBezier(sp,
                    new PointF(sx, by - 1f * s),
                    new PointF(sx - 1.5f * s, by + bh * 0.22f),
                    new PointF(sx + 1.5f * s, by + bh * 0.38f),
                    new PointF(sx + 0.5f * s, by + bh * 0.48f));
            }
        }
        g.Clip = prev;
    }

    private static void DrawHead(Graphics g, float s, BreedPalette p, float cx, float cy, float tiltDeg, CatRenderInput inp, bool forceClosedEyes = false, bool forceSleepy = false, bool forceSurprised = false)
    {
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(tiltDeg);

        Color earOuter = p.IsSiamese ? p.PatchDark : p.FurMid;
        // Soft curved kitten ears tucked naturally into the head crown
        DrawSoftEar(g, s, earOuter, p.EarInner, p.EarFluff, -12.8f * s, -3.5f * s, -15.2f * s, -21.8f * s, -1.6f * s, -12.8f * s);
        DrawSoftEar(g, s, earOuter, p.EarInner, p.EarFluff, 2.2f * s, -12.8f * s, 13.8f * s, -21.8f * s, 14.2f * s, -3.8f * s);

        // Naturally chubby plush kitten face silhouette (wide soft cheeks, rounded domed brow — NO floating cheek balls!)
        using var head = new GraphicsPath();
        head.AddClosedCurve(new[]
        {
            new PointF(-15.8f * s, -2.5f * s),
            new PointF(-12.2f * s, -12.2f * s),
            new PointF(0.5f * s, -14.8f * s),
            new PointF(12.2f * s, -11.5f * s),
            new PointF(16.6f * s, -1.5f * s),
            new PointF(15.6f * s, 7.6f * s),
            new PointF(3.5f * s, 11.8f * s),
            new PointF(-10.2f * s, 9.8f * s),
            new PointF(-16.8f * s, 4.5f * s),
        }, 0.44f);
        DrawPlushPath(g, head, p, new RectangleF(-17f * s, -15f * s, 34f * s, 27f * s), subtleRim: true);

        // Clipped face coat markings (Siamese seal mask, Calico patches, Tuxedo blaze, Tabby M + cheek flicks)
        var prevClip = g.Clip;
        g.SetClip(head, CombineMode.Intersect);
        if (p.IsSiamese)
        {
            // Wide smoothly-feathered chocolate-seal point mask across muzzle & eyes!
            DrawSoftEllipse(g, 3.8f * s, 1.8f * s, 14.5f * s, 12.2f * s, Color.FromArgb(228, p.PatchDark));
        }
        else if (p.IsCalico)
        {
            DrawSoftEllipse(g, -9.5f * s, -9.5f * s, 12.5f * s, 10.5f * s, Color.FromArgb(228, p.Stripe));
            DrawSoftEllipse(g, 11.5f * s, -8.5f * s, 11.2f * s, 9.6f * s, Color.FromArgb(222, p.PatchDark));
            DrawSoftEllipse(g, 4.0f * s, 6.2f * s, 11.0f * s, 7.4f * s, Color.FromArgb(200, p.Belly));
        }
        else if (p.HasTuxedoBib)
        {
            // Cute snowy-white inverted-V muzzle blaze
            DrawSoftEllipse(g, 3.8f * s, 6.5f * s, 10.5f * s, 7.6f * s, Color.FromArgb(245, p.Belly));
            DrawSoftEllipse(g, 3.8f * s, 1.0f * s, 4.2f * s, 5.5f * s, Color.FromArgb(215, p.Belly));
        }
        else
        {
            DrawSoftEllipse(g, 3.8f * s, 5.8f * s, 12.0f * s, 8.2f * s, Color.FromArgb(p.FurMid.GetBrightness() < 0.28f ? 42 : 215, p.Belly));
        }

        // Subtle sunlit silk forehead glow (especially flattering on VoidBlack!)
        DrawSoftEllipse(g, -1.5f * s, -10.5f * s, 10.5f * s, 5.2f * s, Color.FromArgb(p.FurMid.GetBrightness() < 0.28f ? 52 : 70, p.FurLight));

        if (p.HasTabbyStripes)
        {
            using var stP = new Pen(Color.FromArgb(115, p.Stripe), 2.1f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(stP, -1.2f * s, -13.6f * s, -0.4f * s, -8.2f * s);
            g.DrawLine(stP, 2.6f * s, -14.2f * s, 2.6f * s, -7.6f * s);
            g.DrawLine(stP, 6.4f * s, -13.6f * s, 5.6f * s, -8.4f * s);
            // Tiny delicate cheek tabby flicks
            using var ckP = new Pen(Color.FromArgb(68, p.Stripe), 1.5f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(ckP, -13.5f * s, 0.2f * s, -9.2f * s, 1.2f * s);
            g.DrawLine(ckP, -13.0f * s, 3.4f * s, -9.4f * s, 3.6f * s);
        }
        g.Clip = prevClip;

        // Rosy soft blush (whisper-subtle normally, warm glow when petted!)
        int blushA = inp.State == CatAnimState.Petted ? 120 : 38;
        DrawSoftEllipse(g, -5.6f * s, 3.2f * s, 4.4f * s, 2.5f * s, Color.FromArgb(blushA, 255, 130, 152));
        DrawSoftEllipse(g, 11.8f * s, 3.2f * s, 4.4f * s, 2.5f * s, Color.FromArgb(blushA, 255, 130, 152));

        // Luminous large glossy kitten eyes snugly framed above plush whisker pads
        bool happy = inp.State == CatAnimState.Petted;
        bool closed = forceClosedEyes || inp.Blink > 0.72f;
        float lx = inp.LookX * 1.25f * s;
        float ly = inp.LookY * 0.8f * s;
        float exL = -1.6f * s, exR = 8.8f * s, ey = -1.6f * s;

        using var lashPen = new Pen(Color.FromArgb(220, p.FurRim), 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        if (happy)
        {
            g.DrawArc(lashPen, exL - 3.6f * s, ey - 1.5f * s, 7.2f * s, 5.5f * s, 198, 144);
            g.DrawArc(lashPen, exR - 3.6f * s, ey - 1.5f * s, 7.2f * s, 5.5f * s, 198, 144);
        }
        else if (closed || forceSleepy)
        {
            g.DrawArc(lashPen, exL - 3.4f * s, ey - 0.3f * s, 6.8f * s, 4.3f * s, 18, 144);
            g.DrawArc(lashPen, exR - 3.4f * s, ey - 0.3f * s, 6.8f * s, 4.3f * s, 18, 144);
        }
        else
        {
            bool bigPupil = forceSurprised || inp.State is CatAnimState.Chase or CatAnimState.Nibble;
            DrawGlassEye(g, s, p, exL, ey, lx, ly, bigPupil);
            DrawGlassEye(g, s, p, exR, ey, lx, ly, bigPupil);
        }

        // Plush twin whisker pads beneath the nose for gentle 3D kitten cheeks!
        Color padCol = p.IsSiamese ? Lerp(p.PatchDark, p.Belly, 0.22f) : (p.FurMid.GetBrightness() < 0.28f ? Color.FromArgb(72, 72, 92) : p.Belly);
        DrawSoftEllipse(g, 1.8f * s, 5.0f * s, 4.2f * s, 2.7f * s, Color.FromArgb(165, padCol));
        DrawSoftEllipse(g, 6.2f * s, 5.0f * s, 4.2f * s, 2.7f * s, Color.FromArgb(165, padCol));

        // Sculpted cute mini heart/triangle pink button nose with glossy specular dot
        using var nosePath = new GraphicsPath();
        nosePath.AddClosedCurve(new[]
        {
            new PointF(1.7f * s, 2.2f * s),
            new PointF(4.0f * s, 1.6f * s),
            new PointF(6.3f * s, 2.2f * s),
            new PointF(4.0f * s, 4.6f * s),
        }, 0.55f);
        using (var nb = new LinearGradientBrush(new PointF(4f * s, 1.5f * s), new PointF(4f * s, 4.8f * s), Lerp(p.Nose, Color.White, 0.28f), Lerp(p.Nose, p.FurRim, 0.22f)))
            g.FillPath(nb, nosePath);
        using (var hi = new SolidBrush(Color.FromArgb(190, Color.White)))
            g.FillEllipse(hi, 2.9f * s, 2.1f * s, 1.5f * s, 0.9f * s);

        // Delicate sweet ':3' smile
        using var mouthP = new Pen(Color.FromArgb(158, p.FurRim), 1.05f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(mouthP, 1.0f * s, 3.6f * s, 3.0f * s, 2.3f * s, 10, 160);
        g.DrawArc(mouthP, 4.0f * s, 3.6f * s, 3.0f * s, 2.3f * s, 10, 160);

        // Delicate gently-drooping curved whiskers (3 fine translucent strands per side!)
        using var wp = new Pen(p.Whisker, 0.78f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawBezier(wp, new PointF(9.5f * s, 3.0f * s), new PointF(14.5f * s, 2.2f * s), new PointF(17.5f * s, 2.4f * s), new PointF(21.0f * s, 1.8f * s));
        g.DrawBezier(wp, new PointF(9.8f * s, 4.4f * s), new PointF(14.5f * s, 4.5f * s), new PointF(18.0f * s, 5.2f * s), new PointF(21.2f * s, 6.4f * s));
        g.DrawBezier(wp, new PointF(9.2f * s, 5.6f * s), new PointF(13.8f * s, 6.4f * s), new PointF(16.8f * s, 7.6f * s), new PointF(19.2f * s, 9.2f * s));

        g.DrawBezier(wp, new PointF(-2.5f * s, 3.1f * s), new PointF(-7.5f * s, 2.4f * s), new PointF(-10.8f * s, 2.6f * s), new PointF(-14.2f * s, 2.0f * s));
        g.DrawBezier(wp, new PointF(-2.8f * s, 4.5f * s), new PointF(-7.5f * s, 4.7f * s), new PointF(-11.2f * s, 5.4f * s), new PointF(-14.5f * s, 6.6f * s));
        g.DrawBezier(wp, new PointF(-2.2f * s, 5.7f * s), new PointF(-6.8f * s, 6.6f * s), new PointF(-10.0f * s, 7.8f * s), new PointF(-12.5f * s, 9.3f * s));

        DrawHeadAccessory(g, s, inp.Accessory, exL, exR, ey);
        g.Restore(st);
    }

    private static void DrawSoftEar(Graphics g, float s, Color outer, Color inner, Color fluff, float x0, float y0, float xt, float yt, float x1, float y1)
    {
        using var path = new GraphicsPath();
        path.AddCurve(new[]
        {
            new PointF(x0, y0),
            new PointF(Lerp(x0, xt, 0.45f) - 1.2f * s, Lerp(y0, yt, 0.50f) - 1.2f * s),
            new PointF(xt, yt),
            new PointF(Lerp(xt, x1, 0.55f) + 1.0f * s, Lerp(yt, y1, 0.50f) - 1.0f * s),
            new PointF(x1, y1)
        }, 0.35f);
        using (var ob = new LinearGradientBrush(new PointF(xt, yt), new PointF((x0 + x1) * 0.5f, (y0 + y1) * 0.5f), Lerp(outer, Color.White, 0.16f), outer))
            g.FillPath(ob, path);

        float cx = (x0 + xt + x1) / 3f, cy = (y0 + yt + y1) / 3f;
        PointF[] tri =
        {
            new(Lerp(x0, cx, 0.30f), Lerp(y0, cy, 0.24f)),
            new(Lerp(xt, cx, 0.28f), Lerp(yt, cy, 0.28f)),
            new(Lerp(x1, cx, 0.30f), Lerp(y1, cy, 0.24f))
        };
        using var innerPath = new GraphicsPath();
        innerPath.AddClosedCurve(tri, 0.38f);
        using (var ib = new LinearGradientBrush(tri[1], new PointF((tri[0].X + tri[2].X) * 0.5f, (tri[0].Y + tri[2].Y) * 0.5f), inner, Lerp(inner, fluff, 0.58f)))
            g.FillPath(ib, innerPath);

        // Delicate translucent cream ear-furnishing fluff wisps
        using var fp = new Pen(Color.FromArgb(185, fluff), 1.0f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(fp, cx - 1.6f * s, cy + 2.4f * s, cx + 0.6f * s, cy - 0.6f * s);
        g.DrawLine(fp, cx + 0.4f * s, cy + 2.8f * s, cx + 2.0f * s, cy + 0.2f * s);
    }

    private static void DrawGlassEye(Graphics g, float s, BreedPalette p, float ex, float ey, float lx, float ly, bool bigPupil)
    {
        float er = bigPupil ? 4.15f * s : 3.85f * s;
        // Whisper-soft eyelid crease (NO dark raccoon ring!)
        DrawSoftEllipse(g, ex, ey - 0.3f * s, er * 1.18f, er * 1.10f, Color.FromArgb(26, p.FurRim));

        // Rich 3-stop luminous jewel iris gradient (deep upper rim -> glowing sunlit lower crescent!)
        using var eyePath = new GraphicsPath();
        eyePath.AddEllipse(ex - er, ey - er * 1.02f, er * 2f, er * 2.04f);
        using (var iris = new LinearGradientBrush(new PointF(ex, ey - er), new PointF(ex, ey + er), p.EyeTop, p.EyeBottom))
        {
            iris.InterpolationColors = new ColorBlend(3)
            {
                Colors = new[] { p.EyeTop, p.EyeMid, p.EyeBottom },
                Positions = new[] { 0f, 0.52f, 1f }
            };
            g.FillPath(iris, eyePath);
        }

        // Deep glossy pupil (clipped cleanly to iris)
        var prevClip = g.Clip;
        g.SetClip(eyePath, CombineMode.Intersect);
        float pw = bigPupil ? er * 1.24f : er * 0.88f;
        float ph = bigPupil ? er * 1.28f : er * 1.22f;
        using (var pub = new SolidBrush(Color.FromArgb(22, 18, 28)))
            g.FillEllipse(pub, ex - pw * 0.5f + lx * 0.45f, ey - ph * 0.5f + ly * 0.35f, pw, ph);

        // Soft upper window tint reflection inside top half of iris
        DrawSoftEllipse(g, ex, ey - er * 0.55f, er * 0.88f, er * 0.52f, Color.FromArgb(52, 255, 255, 255));
        g.Clip = prevClip;

        // Soft velvety upper lash arc
        using var lid = new Pen(Color.FromArgb(200, p.FurRim), 1.45f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(lid, ex - er * 1.04f, ey - er * 1.04f, er * 2.08f, er * 1.85f, 196, 148);

        // Crisp dual glass catchlight sparkles (large top-left oval + tiny lower-right star dot!)
        using var w1 = new SolidBrush(Color.FromArgb(248, Color.White));
        g.FillEllipse(w1, ex - er * 0.54f + lx * 0.22f, ey - er * 0.62f, 2.45f * s, 2.15f * s);
        using var w2 = new SolidBrush(Color.FromArgb(195, Color.White));
        g.FillEllipse(w2, ex + er * 0.22f + lx * 0.22f, ey + er * 0.24f, 1.15f * s, 1.15f * s);
    }

    private static void DrawNeckAccessory(Graphics g, float s, CatAccessory acc, float x, float y)
    {
        if (acc == CatAccessory.RedBowTie)
        {
            using var r = new LinearGradientBrush(new PointF(x - 8f * s, y - 4f * s), new PointF(x + 8f * s, y + 4f * s), Color.FromArgb(242, 82, 88), Color.FromArgb(192, 42, 52));
            PointF[] l = { new(x - 7.5f * s, y - 3.6f * s), new(x, y), new(x - 7.5f * s, y + 3.6f * s) };
            PointF[] rt = { new(x + 7.5f * s, y - 3.6f * s), new(x, y), new(x + 7.5f * s, y + 3.6f * s) };
            g.FillPolygon(r, l); g.FillPolygon(r, rt);
            using var hi = new SolidBrush(Color.FromArgb(252, 108, 114));
            g.FillEllipse(hi, x - 2.6f * s, y - 2.6f * s, 5.2f * s, 5.2f * s);
        }
        else if (acc == CatAccessory.GoldBellCollar)
        {
            using var col = new Pen(Color.FromArgb(216, 56, 66), 3.3f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(col, x - 11f * s, y - 1f * s, x + 7f * s, y + 1f * s);
            using var bell = new LinearGradientBrush(new PointF(x + 1f * s, y), new PointF(x + 8f * s, y + 8f * s), Color.FromArgb(255, 236, 128), Color.FromArgb(212, 148, 30));
            g.FillEllipse(bell, x + 1f * s, y + 0.5f * s, 7.2f * s, 7.2f * s);
            using var slot = new SolidBrush(Color.FromArgb(118, 72, 16));
            g.FillEllipse(slot, x + 3.7f * s, y + 4.4f * s, 1.9f * s, 1.9f * s);
            using var glint = new SolidBrush(Color.FromArgb(220, Color.White));
            g.FillEllipse(glint, x + 2.4f * s, y + 1.6f * s, 1.7f * s, 1.1f * s);
        }
        else if (acc == CatAccessory.BlueBandana)
        {
            using var bd = new LinearGradientBrush(new PointF(x, y - 1f * s), new PointF(x, y + 10f * s), Color.FromArgb(98, 178, 250), Color.FromArgb(44, 112, 198));
            g.FillPolygon(bd, new[] { new PointF(x - 10.5f * s, y - 1f * s), new PointF(x + 10.5f * s, y - 1f * s), new PointF(x + 3f * s, y + 10f * s) });
        }
    }

    private static void DrawHeadAccessory(Graphics g, float s, CatAccessory acc, float exL, float exR, float ey)
    {
        if (acc == CatAccessory.TinyGlasses)
        {
            // Refined classy thin gold/bronze wireframes so big glossy kitten eyes shine through!
            using var lens = new SolidBrush(Color.FromArgb(26, 220, 240, 255));
            g.FillEllipse(lens, exL - 4.7f * s, ey - 4.7f * s, 9.4f * s, 9.4f * s);
            g.FillEllipse(lens, exR - 4.7f * s, ey - 4.7f * s, 9.4f * s, 9.4f * s);
            using var gp = new Pen(Color.FromArgb(215, 196, 152, 86), 1.05f * s);
            g.DrawEllipse(gp, exL - 4.7f * s, ey - 4.7f * s, 9.4f * s, 9.4f * s);
            g.DrawEllipse(gp, exR - 4.7f * s, ey - 4.7f * s, 9.4f * s, 9.4f * s);
            g.DrawLine(gp, exL + 4.7f * s, ey - 0.5f * s, exR - 4.7f * s, ey - 0.5f * s);
        }
        else if (acc == CatAccessory.PartyHat)
        {
            PointF[] hat = { new(-8f * s, -12f * s), new(5f * s, -11f * s), new(-2f * s, -29f * s) };
            using var hatPath = new GraphicsPath();
            hatPath.AddPolygon(hat);
            using (var hb = new LinearGradientBrush(hat[2], hat[0], Color.FromArgb(255, 144, 190), Color.FromArgb(228, 76, 134)))
                g.FillPath(hb, hatPath);
            var prevClip = g.Clip;
            g.SetClip(hatPath, CombineMode.Intersect);
            using (var rib = new Pen(Color.FromArgb(145, 255, 232, 134), 2.0f * s))
                g.DrawLine(rib, -8f * s, -18f * s, 6f * s, -14f * s);
            g.Clip = prevClip;
            using var pom = new LinearGradientBrush(new PointF(-5f * s, -32f * s), new PointF(1.2f * s, -25.8f * s), Color.FromArgb(255, 244, 148), Color.FromArgb(242, 186, 52));
            g.FillEllipse(pom, -5f * s, -32f * s, 6.2f * s, 6.2f * s);
        }
        else if (acc == CatAccessory.PinkFlower)
        {
            float fx = -10.5f * s, fy = -12.5f * s;
            using var pet = new LinearGradientBrush(new PointF(fx - 6f * s, fy - 6f * s), new PointF(fx + 6f * s, fy + 6f * s), Color.FromArgb(255, 178, 212), Color.FromArgb(242, 114, 168));
            for (int i = 0; i < 5; i++)
            {
                float a = i * MathF.PI * 2f / 5f;
                g.FillEllipse(pet, fx + MathF.Cos(a) * 3.5f * s - 2.7f * s, fy + MathF.Sin(a) * 3.5f * s - 2.7f * s, 5.4f * s, 5.4f * s);
            }
            using var mid = new SolidBrush(Color.FromArgb(255, 228, 96));
            g.FillEllipse(mid, fx - 2.2f * s, fy - 2.2f * s, 4.4f * s, 4.4f * s);
        }
    }

    private static void DrawParticles(Graphics g, float ax, float ay, float s, IReadOnlyList<CatVisualParticle> list)
    {
        foreach (var pt in list)
        {
            float t = Math.Clamp(pt.Age / pt.MaxAge, 0f, 1f);
            float al = MathF.Sin(Math.Min(1f, t * 4f) * MathF.PI * 0.5f) * (1f - t);
            if (al <= 0.01f) continue;
            float px = ax + pt.X * s, py = ay + pt.Y * s;

            if (pt.Kind == 0)
            {
                float sz = pt.Size * s * (0.8f + t * 0.4f);
                using var hb = new SolidBrush(Color.FromArgb((int)(al * 240), 255, 102, 146));
                g.FillEllipse(hb, px - sz, py - sz * 0.5f, sz * 1.1f, sz * 1.1f);
                g.FillEllipse(hb, px - sz * 0.1f, py - sz * 0.5f, sz * 1.1f, sz * 1.1f);
                g.FillPolygon(hb, new[] { new PointF(px - sz * 0.98f, py + sz * 0.15f), new PointF(px + sz * 0.98f, py + sz * 0.15f), new PointF(px, py + sz * 1.25f) });
            }
            else if (pt.Kind == 1)
            {
                var f = GetBoldFont(Math.Max(7f, pt.Size * s * (0.8f + t * 0.35f)));
                using var b = new SolidBrush(Color.FromArgb((int)(al * 215), 214, 232, 255));
                g.DrawString("z", f, b, px, py);
            }
            else if (pt.Kind == 2)
            {
                float sz = pt.Size * s * (1f + t * 1.2f);
                DrawSoftEllipse(g, px, py, sz, sz * 0.65f, Color.FromArgb((int)(al * 120), 238, 240, 248));
            }
            else if (pt.Kind == 4)
            {
                // Soft coral-red '!' exclamation badge for window-shrink panic!
                float sz = pt.Size * s * (0.9f + (1f - t) * 0.25f);
                int alpha = (int)(al * 248);
                using var bg = new SolidBrush(Color.FromArgb(alpha, 255, 86, 94));
                using var bar = RoundRect(px - sz * 0.28f, py - sz * 1.15f, sz * 0.56f, sz * 1.1f, sz * 0.28f);
                g.FillPath(bg, bar);
                g.FillEllipse(bg, px - sz * 0.28f, py + sz * 0.14f, sz * 0.56f, sz * 0.56f);
                using var hi = new SolidBrush(Color.FromArgb((int)(al * 150), 255, 224, 224));
                g.FillEllipse(hi, px - sz * 0.12f, py - sz * 1.0f, sz * 0.20f, sz * 0.45f);
            }
            else
            {
                float sz = pt.Size * s;
                DrawSoftEllipse(g, px, py, sz, sz, Color.FromArgb((int)(al * 235), 255, 236, 132));
            }
        }
    }

    private static (Color Light, Color Mid, Color Deep, Color Ribbon) SpotPalette(int idx) => (idx % 3) switch
    {
        1 => (Color.FromArgb(204, 240, 228), Color.FromArgb(146, 208, 192), Color.FromArgb(92, 152, 138), Color.FromArgb(118, 214, 188)), // sky-mint
        2 => (Color.FromArgb(228, 214, 250), Color.FromArgb(178, 152, 228), Color.FromArgb(124, 98, 174), Color.FromArgb(196, 168, 252)), // lavender-cream
        _ => (Color.FromArgb(255, 226, 212), Color.FromArgb(242, 176, 156), Color.FromArgb(192, 120, 102), Color.FromArgb(255, 162, 152))  // rose-peach
    };

    private static void DrawPawTrail(Graphics g, float ax, float ay, float s, IReadOnlyList<CatPawPrint> trail)
    {
        foreach (var pr in trail)
        {
            if (pr.Alpha <= 0.02f) continue;
            int a = Math.Clamp((int)(pr.Alpha * 115f), 0, 130);
            float px = ax + pr.Dx;
            float py = ay + pr.Dy;
            using var b = new SolidBrush(Color.FromArgb(a, 240, 224, 232));
            g.FillEllipse(b, px - 2.6f * s, py - 1.5f * s, 5.2f * s, 3.0f * s);
            g.FillEllipse(b, px - 3.3f * s, py - 3.4f * s, 1.8f * s, 1.8f * s);
            g.FillEllipse(b, px - 0.9f * s, py - 4.0f * s, 1.8f * s, 1.8f * s);
            g.FillEllipse(b, px + 1.5f * s, py - 3.4f * s, 1.8f * s, 1.8f * s);
        }
    }

    private static void DrawMiniFloatingShelf(Graphics g, float ax, float ay, float s, int themeIdx)
    {
        // Soft, plush, quilted pastel cat cushion (replaces the old wooden plank & brackets!)
        var sp = SpotPalette(themeIdx);
        float w = 120f * s, h = 16.5f * s;
        float topY = ay - 5.5f * s;

        // Soft diffused shadow beneath cushion
        DrawSoftEllipse(g, ax, ay + 12.5f * s, w * 0.44f, 4.8f * s, Color.FromArgb(56, 12, 10, 20));

        // Plump lower pillow bolster
        using (var baseP = RoundRect(ax - w * 0.5f, topY + 2.2f * s, w, h, 8.2f * s))
        using (var bb = new LinearGradientBrush(new PointF(ax, topY), new PointF(ax, topY + h + 2.2f * s),
            Color.FromArgb(245, sp.Light), Color.FromArgb(238, sp.Deep)))
            g.FillPath(bb, baseP);

        // Fluffy upper puff highlight pad
        using (var topP = RoundRect(ax - w * 0.45f, topY, w * 0.90f, h * 0.66f, 6.2f * s))
        using (var tb = new LinearGradientBrush(new PointF(ax, topY), new PointF(ax, topY + h * 0.66f),
            Color.FromArgb(242, 255, 252, 248), Color.FromArgb(145, sp.Light)))
            g.FillPath(tb, topP);

        // Gentle quilted piping seam across middle & delicate tuft buttons
        using (var seamP = new Pen(Color.FromArgb(92, sp.Deep), 1.0f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(seamP, ax - w * 0.36f, topY + 3.2f * s, w * 0.72f, 8.0f * s, 10, 160);
        using (var rimP = new Pen(Color.FromArgb(135, 255, 252, 248), 1.0f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(rimP, ax - w * 0.34f, topY + 1.8f * s, ax + w * 0.34f, topY + 1.8f * s);
        using (var tuftB = new SolidBrush(Color.FromArgb(228, sp.Ribbon)))
        {
            g.FillEllipse(tuftB, ax - w * 0.28f - 1.8f * s, topY + h * 0.50f - 1.6f * s, 3.6f * s, 3.2f * s);
            g.FillEllipse(tuftB, ax + w * 0.28f - 1.8f * s, topY + h * 0.50f - 1.6f * s, 3.6f * s, 3.2f * s);
        }
    }

    private static void DrawCozySpotUnderlay(Graphics g, float ax, float ay, float s, CatRenderInput inp)
    {
        float al = Math.Clamp(inp.SpotAlpha, 0f, 1f);
        int a = (int)(al * 238f);
        var sp = SpotPalette(inp.SpotThemeIdx);

        if (inp.State is CatAnimState.Sleep or CatAnimState.Loaf)
        {
            // Plush tufted pastel pillow cushion + folded tiny quilt corner under sleeping/loafing cat!
            using var pill = RoundRect(ax - 35f * s, ay - 8.5f * s, 70f * s, 12f * s, 6f * s);
            using var pb = new LinearGradientBrush(new PointF(ax, ay - 8.5f * s), new PointF(ax, ay + 3.5f * s),
                Color.FromArgb(a, sp.Light), Color.FromArgb(a, sp.Deep));
            g.FillPath(pb, pill);
            using var rim = new Pen(Color.FromArgb((int)(al * 120), 255, 252, 248), 1.1f * s);
            g.DrawLine(rim, ax - 24f * s, ay - 6.8f * s, ax + 24f * s, ay - 6.8f * s);
            // Tiny folded blanket flap on left corner
            using var q = RoundRect(ax - 37f * s, ay - 5.5f * s, 16f * s, 8.5f * s, 3.5f * s);
            using var qb = new SolidBrush(Color.FromArgb((int)(al * 225), sp.Ribbon));
            g.FillPath(qb, q);
        }
        else
        {
            // Soft round pastel rug mat beneath sitting/idle cat
            using var rug = new LinearGradientBrush(new PointF(ax - 32f * s, ay - 4.5f * s), new PointF(ax + 32f * s, ay + 3.5f * s),
                Color.FromArgb((int)(al * 195), sp.Light), Color.FromArgb((int)(al * 195), sp.Mid));
            g.FillEllipse(rug, ax - 32f * s, ay - 4.5f * s, 64f * s, 8.0f * s);
            using var inner = new Pen(Color.FromArgb((int)(al * 115), 255, 255, 255), 0.9f * s);
            g.DrawEllipse(inner, ax - 25f * s, ay - 3.0f * s, 50f * s, 5.0f * s);
        }

        // Tiny unique signature mini-item sitting politely beside each cat's own pillow/rug!
        float sideOff = (inp.State is CatAnimState.Sleep or CatAnimState.Loaf) ? 45f * s : 36f * s;
        float sideX = ax - inp.Facing * sideOff;
        float sway = MathF.Sin(inp.Time * 2.1f + inp.SpotThemeIdx) * 1.4f * s;
        switch (inp.SpotThemeIdx % 3)
        {
            case 0:
            {
                // Tiny pastel teacup saucer beside cat 0
                using var cup = new SolidBrush(Color.FromArgb(a, 255, 248, 242));
                g.FillEllipse(cup, sideX - 5.5f * s, ay - 2.2f * s, 11f * s, 3.0f * s);
                using var body = RoundRect(sideX - 4.2f * s, ay - 9.2f * s, 8.4f * s, 7.6f * s, 2.4f * s);
                using var cb = new SolidBrush(Color.FromArgb(a, sp.Mid));
                g.FillPath(cb, body);
                float ph = (inp.Time * 0.7f) % 1f;
                using var st = new Pen(Color.FromArgb((int)(al * MathF.Sin(ph * MathF.PI) * 120), 255, 252, 248), 1.1f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(st, sideX, ay - 11f * s - ph * 6f * s, sideX + MathF.Sin(inp.Time * 2.8f) * 1.6f * s, ay - 15f * s - ph * 6f * s);
                break;
            }
            case 1:
            {
                // Tiny clover/daisy sprout gently swaying beside cat 1
                using var stem = new Pen(Color.FromArgb(a, 96, 178, 126), 1.5f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawBezier(stem, new PointF(sideX, ay - 1f * s), new PointF(sideX + sway * 0.4f, ay - 7f * s), new PointF(sideX + sway, ay - 12f * s), new PointF(sideX + sway * 1.2f, ay - 15f * s));
                using var lf = new SolidBrush(Color.FromArgb(a, 122, 204, 144));
                g.FillEllipse(lf, sideX - 4.8f * s + sway * 0.4f, ay - 7.5f * s, 4.8f * s, 2.6f * s);
                float fx = sideX + sway * 1.2f, fy = ay - 16f * s;
                using var pet = new SolidBrush(Color.FromArgb(a, 255, 252, 246));
                for (int i = 0; i < 5; i++)
                {
                    float ang = i * MathF.PI * 2f / 5f;
                    g.FillEllipse(pet, fx + MathF.Cos(ang) * 2.6f * s - 1.9f * s, fy + MathF.Sin(ang) * 2.6f * s - 1.9f * s, 3.8f * s, 3.8f * s);
                }
                using var mid = new SolidBrush(Color.FromArgb(a, 255, 218, 92));
                g.FillEllipse(mid, fx - 1.7f * s, fy - 1.7f * s, 3.4f * s, 3.4f * s);
                break;
            }
            default:
            {
                // Tiny stray yarn curl + pastel velvet bow toy beside cat 2
                using var th = new Pen(Color.FromArgb((int)(al * 185), sp.Ribbon), 1.3f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawBezier(th, new PointF(sideX - 8f * s, ay - 1.8f * s), new PointF(sideX - 2f * s, ay - 6f * s), new PointF(sideX + 4f * s, ay - 0.5f * s), new PointF(sideX + 9f * s, ay - 2.6f * s));
                using var yb = new SolidBrush(Color.FromArgb(a, sp.Mid));
                g.FillEllipse(yb, sideX - 5.2f * s, ay - 10.2f * s, 10.4f * s, 9.6f * s);
                using var hi = new SolidBrush(Color.FromArgb((int)(al * 130), 255, 250, 255));
                g.FillEllipse(hi, sideX - 3.0f * s, ay - 8.2f * s, 3.2f * s, 2.2f * s);
                break;
            }
        }
    }

    private static void DrawDreamBubble(Graphics g, float ax, float ay, float s, int facing, float time, float alpha, int themeIdx)
    {
        float bob = MathF.Sin(time * 2.2f) * 2.2f * s;
        float bx = ax + facing * 30f * s;
        float by = ay - 46f * s + bob;
        int a = (int)(alpha * 208f);
        var sp = SpotPalette(themeIdx);

        using var cloud = new SolidBrush(Color.FromArgb(a, 250, 248, 255));
        g.FillEllipse(cloud, bx - 14f * s, by - 9f * s, 28f * s, 17f * s);
        g.FillEllipse(cloud, bx - 10f * s, by - 12f * s, 13f * s, 12f * s);
        g.FillEllipse(cloud, bx - 2f * s, by - 12.5f * s, 13f * s, 12f * s);
        // Trailing thought dots
        g.FillEllipse(cloud, ax + facing * 17f * s, ay - 33f * s + bob * 0.5f, 4.4f * s, 4.4f * s);
        g.FillEllipse(cloud, ax + facing * 22f * s, ay - 38f * s + bob * 0.7f, 5.8f * s, 5.8f * s);

        // Tiny dream fish silhouette inside the bubble!
        using var fish = new SolidBrush(Color.FromArgb(a, sp.Ribbon));
        g.FillEllipse(fish, bx - 5.5f * s, by - 3.5f * s, 9.5f * s, 6.2f * s);
        g.FillPolygon(fish, new[] { new PointF(bx + 3.2f * s, by - 0.4f * s), new PointF(bx + 7.2f * s, by - 3.2f * s), new PointF(bx + 7.2f * s, by + 2.4f * s) });
        using var eye = new SolidBrush(Color.FromArgb(a, 255, 255, 255));
        g.FillEllipse(eye, bx - 3.2f * s, by - 1.6f * s, 1.6f * s, 1.6f * s);
    }

    public static void DrawProp(Graphics g, PropKind kind, float anchorX, float anchorY, float s, float time, float wobbleDeg = 0f, float spinRad = 0f)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var st = g.Save();
        g.TranslateTransform(anchorX, anchorY);
        if (MathF.Abs(wobbleDeg) > 0.01f) g.RotateTransform(wobbleDeg);

        DrawSoftEllipse(g, 0f, -1f * s, 19f * s, 4.5f * s, Color.FromArgb(68, 14, 14, 20));

        switch (kind)
        {
            case PropKind.Cactus:
            {
                using var pot = new LinearGradientBrush(new PointF(-12f * s, -15f * s), new PointF(12f * s, 0), Color.FromArgb(234, 146, 104), Color.FromArgb(170, 84, 52));
                g.FillPolygon(pot, new[] { new PointF(-11f * s, -15f * s), new PointF(11f * s, -15f * s), new PointF(8.5f * s, -1f * s), new PointF(-8.5f * s, -1f * s) });
                using var rimP = RoundRect(-13f * s, -19.5f * s, 26f * s, 5.5f * s, 2.6f * s);
                using var rim = new LinearGradientBrush(new PointF(-13f * s, -19f * s), new PointF(13f * s, -14f * s), Color.FromArgb(242, 162, 122), Color.FromArgb(186, 96, 62));
                g.FillPath(rim, rimP);

                using var body = RoundRect(-7.5f * s, -39f * s, 15f * s, 22f * s, 7.5f * s);
                using var cg = new LinearGradientBrush(new PointF(-8f * s, -39f * s), new PointF(8f * s, -17f * s), Color.FromArgb(128, 214, 142), Color.FromArgb(52, 130, 74));
                g.FillPath(cg, body);
                using var arm = RoundRect(5.2f * s, -31f * s, 7.8f * s, 9.2f * s, 3.8f * s);
                g.FillPath(cg, arm);
                using var rib = new Pen(Color.FromArgb(72, 38, 92, 52), 1.1f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(rib, -2.5f * s, -36f * s, -2.5f * s, -20f * s);
                g.DrawLine(rib, 2.5f * s, -36f * s, 2.5f * s, -20f * s);
                using var dot = new SolidBrush(Color.FromArgb(190, 240, 250, 216));
                g.FillEllipse(dot, -3.2f * s, -31.5f * s, 1.4f * s, 1.4f * s);
                g.FillEllipse(dot, 1.8f * s, -26.5f * s, 1.4f * s, 1.4f * s);
                g.FillEllipse(dot, 8.8f * s, -27.5f * s, 1.3f * s, 1.3f * s);
                using var fl = new LinearGradientBrush(new PointF(-5f * s, -45f * s), new PointF(5f * s, -38f * s), Color.FromArgb(255, 168, 206), Color.FromArgb(240, 106, 162));
                g.FillEllipse(fl, -4.8f * s, -44.5f * s, 9.6f * s, 7.2f * s);
                using var mid = new SolidBrush(Color.FromArgb(255, 228, 102));
                g.FillEllipse(mid, -2.2f * s, -42.5f * s, 4.4f * s, 4.0f * s);
                break;
            }
            case PropKind.CoffeeCup:
            {
                for (int i = 0; i < 2; i++)
                {
                    float ph = (time * 0.85f + i * 0.5f) % 1f;
                    float sx = (-3f + i * 6f + MathF.Sin(time * 2.5f + i * 2f) * 2.5f) * s;
                    float sy = (-24f - ph * 18f) * s;
                    using var sp = new Pen(Color.FromArgb((int)(MathF.Sin(ph * MathF.PI) * 145), 245, 248, 255), 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    g.DrawArc(sp, sx - 2.5f * s, sy, 5f * s, 8f * s, 90, 180);
                }
                using var saucer = new LinearGradientBrush(new PointF(-15f * s, -3f * s), new PointF(15f * s, 0), Color.FromArgb(248, 244, 238), Color.FromArgb(204, 196, 186));
                g.FillEllipse(saucer, -14.5f * s, -3.5f * s, 29f * s, 4.5f * s);
                using var hp = new Pen(Color.FromArgb(238, 232, 224), 3.3f * s);
                g.DrawArc(hp, 5.5f * s, -17.5f * s, 9.5f * s, 10f * s, -90, 180);
                using var cup = RoundRect(-11f * s, -20.5f * s, 21f * s, 19f * s, 5.5f * s);
                using var cb = new LinearGradientBrush(new PointF(-11f * s, -20.5f * s), new PointF(10f * s, -1.5f * s), Color.FromArgb(255, 253, 248), Color.FromArgb(212, 204, 194));
                g.FillPath(cb, cup);
                using var glaze = new SolidBrush(Color.FromArgb(145, Color.White));
                g.FillEllipse(glaze, -7.8f * s, -15.5f * s, 3.2f * s, 9.0f * s);
                using var cof = new SolidBrush(Color.FromArgb(118, 74, 46));
                g.FillEllipse(cof, -8.5f * s, -22.2f * s, 16f * s, 4.8f * s);
                break;
            }
            case PropKind.YarnBall:
            {
                g.TranslateTransform(0, -14f * s);
                g.RotateTransform(spinRad * (180f / MathF.PI));
                using var ball = new GraphicsPath();
                ball.AddEllipse(-13.5f * s, -13.5f * s, 27f * s, 27f * s);
                using var yb = new PathGradientBrush(ball) { CenterPoint = new PointF(-4f * s, -4f * s), CenterColor = Color.FromArgb(255, 152, 178), SurroundColors = new[] { Color.FromArgb(196, 58, 88) } };
                g.FillPath(yb, ball);
                var prev = g.Clip;
                g.SetClip(ball, CombineMode.Intersect);
                using var lp = new Pen(Color.FromArgb(165, 255, 206, 220), 1.85f * s);
                g.DrawArc(lp, -15f * s, -8f * s, 30f * s, 16f * s, 0, 180);
                g.DrawArc(lp, -10f * s, -15f * s, 20f * s, 30f * s, -60, 180);
                g.DrawLine(lp, -12f * s, -4f * s, 12f * s, 6f * s);
                g.Clip = prev;
                break;
            }
            case PropKind.FoodBowl:
            {
                using var kibble = new LinearGradientBrush(new PointF(-12f * s, -17f * s), new PointF(12f * s, -10f * s), Color.FromArgb(164, 108, 66), Color.FromArgb(98, 58, 32));
                g.FillEllipse(kibble, -12f * s, -16f * s, 24f * s, 9f * s);
                using var kb = new SolidBrush(Color.FromArgb(128, 78, 44));
                g.FillEllipse(kb, -8.5f * s, -15.5f * s, 4.2f * s, 3.0f * s);
                g.FillEllipse(kb, -1.5f * s, -16.8f * s, 4.4f * s, 3.1f * s);
                g.FillEllipse(kb, 4.5f * s, -14.8f * s, 4.2f * s, 3.0f * s);
                using var bb = new LinearGradientBrush(new PointF(-16f * s, -11f * s), new PointF(16f * s, -1f * s), Color.FromArgb(136, 218, 242), Color.FromArgb(68, 152, 188));
                g.FillPolygon(bb, new[] { new PointF(-16f * s, -11f * s), new PointF(16f * s, -11f * s), new PointF(13f * s, -1f * s), new PointF(-13f * s, -1f * s) });
                using var hi = new SolidBrush(Color.FromArgb(110, Color.White));
                g.FillRectangle(hi, -11f * s, -9.5f * s, 4.5f * s, 6.2f * s);
                break;
            }
            case PropKind.MonsteraPlant:
            {
                float sw = MathF.Sin(time * 1.4f) * 1.6f * s;
                using var stemP = new Pen(Color.FromArgb(52, 118, 70), 2.2f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawBezier(stemP, new PointF(-2f * s, -12f * s), new PointF(-5f * s, -18f * s), new PointF(-7f * s + sw, -21f * s), new PointF(-9.5f * s + sw, -23.5f * s));
                g.DrawBezier(stemP, new PointF(0f, -12f * s), new PointF(0.5f * s, -20f * s), new PointF(2f * s + sw, -25f * s), new PointF(3f * s + sw, -29.5f * s));
                g.DrawBezier(stemP, new PointF(2f * s, -12f * s), new PointF(6f * s, -17f * s), new PointF(8.5f * s - sw, -19.5f * s), new PointF(10f * s - sw, -21.5f * s));

                using var pot = new LinearGradientBrush(new PointF(-10f * s, -14f * s), new PointF(10f * s, -1f * s), Color.FromArgb(246, 238, 224), Color.FromArgb(202, 190, 172));
                g.FillPolygon(pot, new[] { new PointF(-10f * s, -14f * s), new PointF(10f * s, -14f * s), new PointF(8f * s, -1f * s), new PointF(-8f * s, -1f * s) });
                using var soil = new SolidBrush(Color.FromArgb(104, 72, 50));
                g.FillEllipse(soil, -8.5f * s, -16f * s, 17f * s, 4.5f * s);

                DrawMonsteraLeaf(g, -10.5f * s + sw, -26.5f * s, 7.6f * s, -28f);
                DrawMonsteraLeaf(g, 3.2f * s + sw, -32.0f * s, 8.8f * s, 8f);
                DrawMonsteraLeaf(g, 11.2f * s - sw, -23.0f * s, 6.8f * s, 32f);
                break;
            }
            case PropKind.DeskLamp:
            {
                DrawSoftEllipse(g, 0f, -24f * s, 38f * s, 34f * s, Color.FromArgb(110, 255, 218, 122));
                using var stand = new SolidBrush(Color.FromArgb(68, 70, 84));
                g.FillEllipse(stand, -11f * s, -5f * s, 22f * s, 5.5f * s);
                g.FillRectangle(stand, -1.9f * s, -26f * s, 3.8f * s, 22f * s);
                using var brass = new SolidBrush(Color.FromArgb(228, 186, 98));
                g.FillEllipse(brass, -3.5f * s, -23.5f * s, 7f * s, 3.0f * s);
                using var sb = new LinearGradientBrush(new PointF(-14f * s, -38f * s), new PointF(14f * s, -22f * s), Color.FromArgb(255, 244, 186), Color.FromArgb(238, 192, 98));
                g.FillPolygon(sb, new[] { new PointF(-14f * s, -22f * s), new PointF(14f * s, -22f * s), new PointF(8.5f * s, -38f * s), new PointF(-8.5f * s, -38f * s) });
                using var cap = new SolidBrush(Color.FromArgb(255, 250, 214));
                g.FillEllipse(cap, -8.5f * s, -39.5f * s, 17f * s, 3.4f * s);
                break;
            }
        }
        g.Restore(st);
    }

    private static void DrawMonsteraLeaf(Graphics g, float cx, float cy, float r, float rotDeg)
    {
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(rotDeg);
        using var leaf = new GraphicsPath();
        // Split-lobed heart leaf silhouette resembling a real mini monstera leaf!
        leaf.AddClosedCurve(new[]
        {
            new PointF(0f, r * 0.95f),
            new PointF(-r * 0.95f, r * 0.30f),
            new PointF(-r * 0.50f, r * 0.14f), // left notch
            new PointF(-r * 1.00f, -r * 0.22f),
            new PointF(-r * 0.45f, -r * 0.85f),
            new PointF(0f, -r * 1.05f),
            new PointF(r * 0.45f, -r * 0.85f),
            new PointF(r * 1.00f, -r * 0.22f),
            new PointF(r * 0.50f, r * 0.14f),  // right notch
            new PointF(r * 0.95f, r * 0.30f),
        }, 0.32f);
        using (var lb = new LinearGradientBrush(new PointF(-r, -r), new PointF(r, r), Color.FromArgb(108, 206, 126), Color.FromArgb(44, 126, 70)))
            g.FillPath(lb, leaf);
        using var vein = new Pen(Color.FromArgb(105, 194, 242, 186), Math.Max(0.8f, r * 0.10f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(vein, 0f, r * 0.72f, 0f, -r * 0.65f);
        g.Restore(st);
    }

    public static void DrawLaserDot(Graphics g, float cx, float cy, float s, LaserColorKind colorKind, float time)
    {
        Color c = colorKind switch
        {
            LaserColorKind.Cyan => Color.FromArgb(44, 240, 255),
            LaserColorKind.Green => Color.FromArgb(62, 255, 112),
            LaserColorKind.Pink => Color.FromArgb(255, 68, 182),
            _ => Color.FromArgb(255, 52, 58)
        };
        float pulse = 0.88f + 0.16f * MathF.Sin(time * 16f);
        DrawSoftEllipse(g, cx, cy, 18f * s * pulse, 18f * s * pulse, Color.FromArgb(220, c));
        float cr = 4.2f * s * pulse;
        using var core = new SolidBrush(Color.FromArgb(250, 255, 255, 255));
        g.FillEllipse(core, cx - cr, cy - cr, cr * 2f, cr * 2f);
    }

    private static PointF EvalBezier(PointF p0, PointF p1, PointF p2, PointF p3, float t)
    {
        float u = 1f - t;
        float tt = t * t, uu = u * u;
        return new PointF(
            uu * u * p0.X + 3f * uu * t * p1.X + 3f * u * tt * p2.X + tt * t * p3.X,
            uu * u * p0.Y + 3f * uu * t * p1.Y + 3f * u * tt * p2.Y + tt * t * p3.Y);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static Color Lerp(Color a, Color b, float t) => Color.FromArgb(
        Math.Clamp((int)(a.A + (b.A - a.A) * t), 0, 255),
        Math.Clamp((int)(a.R + (b.R - a.R) * t), 0, 255),
        Math.Clamp((int)(a.G + (b.G - a.G) * t), 0, 255),
        Math.Clamp((int)(a.B + (b.B - a.B) * t), 0, 255));

    private static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
    {
        float d = Math.Min(r * 2f, Math.Min(w, h));
        var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
