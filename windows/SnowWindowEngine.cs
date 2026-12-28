using System.Drawing;
using System.Drawing.Drawing2D;

namespace PatiDesk;

/// <summary>
/// Seasonal window-edge particle & bank engine (ported & expanded from SnowCat):
/// - Winter:   Frosted snowbank, drifting snowflakes, ice glints, rolling snowball
/// - Spring:   Blush sakura petal drift, spinning cherry blossoms, pink blossom ball
/// - Summer:   Lush mossy meadow edge with tiny daisies, pulsing fireflies, golden dandelion puff ball
/// - Autumn:   Golden-russet leaf pile, swirling amber/crimson/gold leaves, tumbling leaf ball
///
/// Renders directly to premultiplied BGRA pixels (&lt;0.5ms per frame!).
/// </summary>
public sealed class SnowWindowEngine
{
    public const int SideMarginLogical = 28;
    public const int TopHeightLogical = 56;
    public const int TitlebarBottomLogical = 56;
    public const int BottomDropLogical = 44;

    private const float MaxSnowHeightLog = 14.0f;
    private const float MaxSnowballLog = 24.0f;
    private const float ShedThresholdLog = 10.5f;
    private const float ShedIntervalSec = 0.22f;
    private const int MaxFallingParticles = 180;
    private const int MaxSavedWindows = 64;

    private struct Snowflake
    {
        public float X, Y, Vy, DriftPhase, DriftAmp, Spin, SpinVel;
        public byte Size;
        public byte Variant; // 0..3 color variation for autumn leaves / sakura petals
    }

    private struct FallingSnow
    {
        public float X, Y, Vx, Vy, Alpha, Spin;
        public byte Size;
        public byte Variant;
    }

    private struct RollingSnowball
    {
        public float X, Y, Vx, Vy, Radius, Angle, AngularVel, Alpha;
        public float ShatterTimer; // >= 0 means armed to shatter mid-air
    }

    private struct SnowSparkle
    {
        public float X, Y, Vy, Life, MaxLife;
    }

    private readonly Random _rng = new();
    private readonly Dictionary<IntPtr, float[]> _memory = new();
    private readonly Queue<IntPtr> _memoryOrder = new();

    private readonly List<Snowflake> _flakes = new();
    private readonly List<FallingSnow> _falling = new();
    private readonly List<RollingSnowball> _balls = new();
    private readonly List<SnowSparkle> _sparkles = new();

    private float[] _columns = Array.Empty<float>();
    private float _spawnAccum;
    private float _shedAccum;
    private float _time;

    public SeasonTheme ActiveSeason { get; set; } = SeasonTheme.Winter;
    public IntPtr TrackedHwnd { get; private set; }
    public int WinWidthLog { get; private set; } = 320;
    public int OverlayWidthLog { get; private set; } = 376;
    public int OverlayHeightLog { get; private set; } = 100;
    public float WinLeftLog { get; private set; } = SideMarginLogical;
    public float SurfaceYLog { get; private set; } = TopHeightLogical;
    public bool IsInsideTop { get; private set; }
    public float DpiScale { get; private set; } = 1.25f;

    public int OverlayWidthPx => Math.Max(64, (int)MathF.Round(OverlayWidthLog * DpiScale));
    public int OverlayHeightPx => Math.Max(48, (int)MathF.Round(OverlayHeightLog * DpiScale));
    public float SurfaceYOffsetPx => (IsInsideTop ? 0f : -SurfaceYLog) * DpiScale;
    public float SurfaceYSelfPx => SurfaceYLog * DpiScale;
    public float WinLeftOffsetPx => -WinLeftLog * DpiScale;
    public int ColumnCount => _columns.Length;
    public int LaunchedBallCount => _balls.Count;
    public int FallingParticleCount => _falling.Count;

    /// <summary>
    /// Computes the vertical offset from the top of a maximized/top-edge window so the
    /// standing cat's FULL ears, pink flower, and even party hat stay cleanly below y = 0!
    /// </summary>
    public static float ComputeInsideTopOffsetPx(float dpiScale, float scalePercent)
    {
        float catScale = dpiScale * Math.Clamp(scalePercent / 100f, 0.55f, 2.00f);
        // Ear tip + party hat/flower + walk bob + comfy breathing room = 78 logical units * catScale!
        float neededPx = MathF.Max(TitlebarBottomLogical * dpiScale, 78f * catScale);
        return MathF.Round(Math.Clamp(neededPx, 64f * dpiScale, 175f * dpiScale));
    }

    public float MaxColumnHeight()
    {
        float m = 0f;
        for (int i = 0; i < _columns.Length; i++)
            if (_columns[i] > m) m = _columns[i];
        return m;
    }

    public float SumSnow()
    {
        float s = 0f;
        for (int i = 0; i < _columns.Length; i++) s += _columns[i];
        return s;
    }

    public float ColumnAt(int col) => (col >= 0 && col < _columns.Length) ? _columns[col] : 0f;

    public void SetColumnForTest(int col, float val)
    {
        if (col >= 0 && col < _columns.Length)
            _columns[col] = Math.Clamp(val, 0f, MaxSnowHeightLog);
    }

    public static bool ComputeInsideTop(SnowWindowInfo win, float dpiScale)
    {
        int topThreshold = (int)MathF.Round(TopHeightLogical * dpiScale);
        return win.IsMaximized || (win.Top - win.MonitorTop) < topThreshold;
    }

    public void ConfigureForWindow(SnowWindowInfo win, float dpiScale, bool resetForNewWindow, float insideTopOffsetPx = -1f)
    {
        DpiScale = Math.Clamp(dpiScale, 0.75f, 3.0f);
        bool insideTop = ComputeInsideTop(win, DpiScale);
        int winWLog = Math.Max(64, (int)MathF.Round(win.Width / DpiScale));
        int margin = insideTop ? 0 : SideMarginLogical;
        int topH = insideTop
            ? (int)MathF.Round((insideTopOffsetPx > 0f ? insideTopOffsetPx : ComputeInsideTopOffsetPx(DpiScale, 100f)) / DpiScale)
            : TopHeightLogical;

        if (resetForNewWindow)
        {
            SaveMemory();
            TrackedHwnd = win.Hwnd;
            _flakes.Clear();
            _falling.Clear();
            _balls.Clear();
            _sparkles.Clear();
            _columns = new float[winWLog];
            if (_memory.TryGetValue(win.Hwnd, out var saved))
                RestoreSnow(saved);
        }
        else if (_columns.Length != winWLog)
        {
            var next = new float[winWLog];
            if (_columns.Length > 0)
            {
                for (int i = 0; i < winWLog; i++)
                {
                    int src = Math.Min(_columns.Length - 1, (int)((long)i * _columns.Length / winWLog));
                    next[i] = _columns[src];
                }
            }
            _columns = next;
        }

        IsInsideTop = insideTop;
        WinWidthLog = winWLog;
        WinLeftLog = margin;
        SurfaceYLog = topH;
        OverlayWidthLog = winWLog + margin * 2;
        OverlayHeightLog = topH + BottomDropLogical;
    }

    public void Detach()
    {
        SaveMemory();
        TrackedHwnd = IntPtr.Zero;
    }

    public void ClearSnow()
    {
        Array.Clear(_columns, 0, _columns.Length);
        _balls.Clear();
        if (TrackedHwnd != IntPtr.Zero)
            _memory.Remove(TrackedHwnd);
    }

    private void SaveMemory()
    {
        if (TrackedHwnd == IntPtr.Zero || _columns.Length == 0) return;
        if (!_memory.ContainsKey(TrackedHwnd))
        {
            while (_memory.Count >= MaxSavedWindows && _memoryOrder.Count > 0)
            {
                var old = _memoryOrder.Dequeue();
                _memory.Remove(old);
            }
            _memoryOrder.Enqueue(TrackedHwnd);
        }
        _memory[TrackedHwnd] = (float[])_columns.Clone();
    }

    private void RestoreSnow(float[] saved)
    {
        if (saved.Length == 0 || _columns.Length == 0) return;
        if (saved.Length == _columns.Length)
        {
            Array.Copy(saved, _columns, saved.Length);
            return;
        }
        for (int i = 0; i < _columns.Length; i++)
        {
            int src = Math.Min(saved.Length - 1, (int)((long)i * saved.Length / _columns.Length));
            _columns[i] = Math.Clamp(saved[src], 0f, MaxSnowHeightLog);
        }
    }

    public float ScreenToCol(float screenX, float winLeftPx) => (screenX - winLeftPx) / DpiScale;
    public float ColToScreenX(float col, float winLeftPx) => winLeftPx + col * DpiScale;

    public void TriggerSnowBurstAtScreen(float screenX, float screenY, float winLeftPx, float winTopPx, int count = 14)
    {
        float lx = WinLeftLog + (screenX - winLeftPx) / DpiScale;
        float ly = SurfaceYLog - 14f;
        if (screenY > 0)
            ly = Math.Clamp((screenY - (winTopPx + SurfaceYOffsetPx)) / DpiScale - 16f, 4f, SurfaceYLog);

        for (int i = 0; i < count && _falling.Count < MaxFallingParticles; i++)
        {
            float a = (float)(_rng.NextDouble() * Math.PI * 2.0);
            float spd = 16f + (float)_rng.NextDouble() * 24f;
            _falling.Add(new FallingSnow
            {
                X = lx, Y = ly,
                Vx = MathF.Cos(a) * spd,
                Vy = MathF.Sin(a) * spd - 20f,
                Size = (byte)(_rng.Next(2) == 0 ? 2 : 1),
                Alpha = 1f,
                Spin = (float)(_rng.NextDouble() * Math.PI * 2.0),
                Variant = (byte)_rng.Next(4)
            });
        }
        for (int i = 0; i < 4; i++)
        {
            _sparkles.Add(new SnowSparkle
            {
                X = lx + ((float)_rng.NextDouble() - 0.5f) * 18f,
                Y = ly - 10f,
                Vy = -18f - (float)_rng.NextDouble() * 10f,
                Life = 0f,
                MaxLife = 0.85f + (float)_rng.NextDouble() * 0.35f
            });
        }
    }

    public void KickPuffAtScreen(float screenX, float winLeftPx, int dir, int count = 5)
    {
        float lx = WinLeftLog + (screenX - winLeftPx) / DpiScale;
        for (int i = 0; i < count && _falling.Count < MaxFallingParticles; i++)
        {
            _falling.Add(new FallingSnow
            {
                X = lx - dir * 8f + ((float)_rng.NextDouble() - 0.5f) * 6f,
                Y = SurfaceYLog - 1.5f,
                Vx = -dir * (12f + (float)_rng.NextDouble() * 18f),
                Vy = -10f - (float)_rng.NextDouble() * 16f,
                Size = 1,
                Alpha = 0.92f,
                Variant = (byte)_rng.Next(4)
            });
        }
    }

    public void Step(float dt, int intensity)
    {
        dt = Math.Clamp(dt, 0.001f, 0.05f);
        _time += dt;
        float ratePer100 = intensity switch { 0 => 3.2f, 2 => 10.5f, _ => 6.0f };

        UpdateSnowfall(dt, ratePer100);
        UpdateShedding(dt);
        UpdateFalling(dt);
        UpdateBalls(dt);
        UpdateSparkles(dt);
    }

    private void UpdateSnowfall(float dt, float ratePer100)
    {
        var season = PatiSettings.ResolveSeason(ActiveSeason);
        float rate = MathF.Max(0.8f, ratePer100 * (WinWidthLog / 100f));
        _spawnAccum += rate * dt;
        while (_spawnAccum >= 1f && _flakes.Count < 160)
        {
            _spawnAccum -= 1f;
            float x = WinLeftLog + 4f + (float)_rng.NextDouble() * MathF.Max(1f, WinWidthLog - 8f);
            float baseVy = season switch
            {
                SeasonTheme.Spring => 11f + (float)_rng.NextDouble() * 11f,
                SeasonTheme.Summer => 6f + (float)_rng.NextDouble() * 8f,
                SeasonTheme.Autumn => 16f + (float)_rng.NextDouble() * 14f,
                _ => 14f + (float)_rng.NextDouble() * 14f
            };
            float baseAmp = season switch
            {
                SeasonTheme.Spring => 8.5f + (float)_rng.NextDouble() * 7.0f,
                SeasonTheme.Summer => 7.0f + (float)_rng.NextDouble() * 6.5f,
                SeasonTheme.Autumn => 11.0f + (float)_rng.NextDouble() * 9.0f,
                _ => 2.5f + (float)_rng.NextDouble() * 4.0f
            };
            _flakes.Add(new Snowflake
            {
                X = x, Y = 0f,
                Vy = baseVy,
                DriftPhase = (float)(_rng.NextDouble() * Math.PI * 2.0),
                DriftAmp = baseAmp,
                Spin = (float)(_rng.NextDouble() * Math.PI * 2.0),
                SpinVel = ((float)_rng.NextDouble() - 0.5f) * (season is SeasonTheme.Spring or SeasonTheme.Autumn ? 4.5f : 1.5f),
                Size = (byte)(_rng.Next(5) == 0 ? 2 : 1),
                Variant = (byte)_rng.Next(4)
            });
        }

        float winLeft = WinLeftLog;
        float winRight = winLeft + WinWidthLog;
        for (int i = _flakes.Count - 1; i >= 0; i--)
        {
            var f = _flakes[i];
            f.Y += f.Vy * dt;
            f.Spin += f.SpinVel * dt;
            float breeze = season is SeasonTheme.Spring or SeasonTheme.Autumn ? 3.2f : 0f;
            f.X = Math.Clamp(f.X + (MathF.Sin(_time * 1.8f + f.DriftPhase) * f.DriftAmp + breeze) * dt, winLeft + 1f, MathF.Max(winLeft + 1f, winRight - 1f));
            int col = (int)(f.X - winLeft);
            if (col >= 0 && col < _columns.Length)
            {
                float pileTop = SurfaceYLog - _columns[col];
                if (f.Y >= pileTop)
                {
                    DepositSnow(col, f.Size == 2 ? 1.3f : 0.8f);
                    _flakes.RemoveAt(i);
                    continue;
                }
            }
            if (f.Y >= SurfaceYLog + 2f)
                _flakes.RemoveAt(i);
            else
                _flakes[i] = f;
        }
    }

    private void DepositSnow(int col, float amount)
    {
        int len = _columns.Length;
        if (col < 0 || col >= len) return;
        ReadOnlySpan<(int Off, float W)> weights = stackalloc[]
        {
            (-3, 0.14f), (-2, 0.28f), (-1, 0.45f), (0, 0.60f), (1, 0.45f), (2, 0.28f), (3, 0.14f)
        };
        foreach (var (off, w) in weights)
        {
            int idx = col + off;
            if (idx >= 0 && idx < len)
                _columns[idx] = MathF.Min(MaxSnowHeightLog, _columns[idx] + amount * w);
        }
        int s0 = Math.Max(0, col - 4), s1 = Math.Min(len - 1, col + 4);
        for (int i = s0; i < s1; i++)
        {
            float diff = _columns[i] - _columns[i + 1];
            if (diff > 1.2f)
            {
                float tr = (diff - 1.2f) * 0.45f;
                _columns[i] -= tr;
                _columns[i + 1] += tr;
            }
            else if (diff < -1.2f)
            {
                float tr = (-diff - 1.2f) * 0.45f;
                _columns[i] += tr;
                _columns[i + 1] -= tr;
            }
        }
    }

    private void UpdateShedding(float dt)
    {
        _shedAccum += dt;
        if (_shedAccum < ShedIntervalSec) return;
        _shedAccum -= ShedIntervalSec;

        int len = _columns.Length;
        if (len < 8) return;

        const int segW = 36;
        for (int start = 0; start < len; start += segW)
        {
            int end = Math.Min(start + segW, len);
            int bestCol = start;
            float bestH = 0f;
            for (int col = start; col < end; col++)
            {
                if (_columns[col] > bestH) { bestH = _columns[col]; bestCol = col; }
            }
            if (bestH < ShedThresholdLog) continue;

            float excess = Math.Clamp((bestH - ShedThresholdLog) / MathF.Max(0.5f, MaxSnowHeightLog - ShedThresholdLog), 0f, 1f);
            if (_rng.NextDouble() >= 0.28 + 0.57 * excess) continue;

            int radius = 5 + _rng.Next(4);
            float dropCenter = 3.0f + (float)_rng.NextDouble() * 2.2f;
            float rf = radius;
            for (int off = -radius; off <= radius; off++)
            {
                int idx = bestCol + off;
                if (idx >= 0 && idx < len)
                {
                    float t = MathF.Abs(off) / (rf + 1f);
                    float falloff = MathF.Max(0f, 1f - t * t);
                    _columns[idx] = MathF.Max(0f, _columns[idx] - dropCenter * falloff);
                }
            }

            int count = 4 + _rng.Next(4);
            for (int k = 0; k < count && _falling.Count < MaxFallingParticles; k++)
            {
                float sx = Math.Clamp(WinLeftLog + bestCol + ((float)_rng.NextDouble() - 0.5f) * rf * 1.6f, WinLeftLog + 1f, WinLeftLog + len - 1f);
                float sy = SurfaceYLog - bestH * (0.25f + (float)_rng.NextDouble() * 0.55f);
                _falling.Add(new FallingSnow
                {
                    X = sx, Y = sy,
                    Vx = ((float)_rng.NextDouble() - 0.5f) * 18f,
                    Vy = 6f + (float)_rng.NextDouble() * 14f,
                    Size = (byte)(_rng.Next(3) == 0 ? 2 : 1),
                    Alpha = 0.95f,
                    Spin = (float)(_rng.NextDouble() * Math.PI * 2.0),
                    Variant = (byte)_rng.Next(4)
                });
            }
        }
    }

    private void UpdateFalling(float dt)
    {
        float maxY = OverlayHeightLog + 2f, maxX = OverlayWidthLog + 2f;
        for (int i = _falling.Count - 1; i >= 0; i--)
        {
            var p = _falling[i];
            p.Vy += 88f * dt;
            p.X += p.Vx * dt;
            p.Y += p.Vy * dt;
            p.Vx *= 0.975f;
            p.Spin += dt * 4f;
            p.Alpha -= dt * (p.Y > SurfaceYLog ? 1.5f : 0.45f);
            if (p.Alpha <= 0.02f || p.Y >= maxY || p.X <= -2f || p.X >= maxX)
                _falling.RemoveAt(i);
            else
                _falling[i] = p;
        }
    }

    private void UpdateBalls(float dt)
    {
        float maxY = OverlayHeightLog + 10f, maxX = OverlayWidthLog + 10f;
        var extraChunks = new List<RollingSnowball>();

        for (int i = _balls.Count - 1; i >= 0; i--)
        {
            var b = _balls[i];
            b.Vy += 125f * dt;
            b.X += b.Vx * dt;
            b.Y += b.Vy * dt;
            b.Angle += b.AngularVel * dt;
            b.Vx *= 0.985f;

            if (b.ShatterTimer >= 0f)
            {
                b.ShatterTimer -= dt;
                if (b.ShatterTimer <= 0f)
                {
                    int nMini = Math.Min(5, 3 + (int)(b.Radius / 3f));
                    for (int m = 0; m < nMini; m++)
                    {
                        float a = (float)(_rng.NextDouble() * Math.PI * 2.0);
                        float spd = 14f + (float)_rng.NextDouble() * 22f;
                        extraChunks.Add(new RollingSnowball
                        {
                            X = b.X + MathF.Cos(a) * b.Radius * 0.4f,
                            Y = b.Y + MathF.Sin(a) * b.Radius * 0.4f,
                            Vx = b.Vx * 0.65f + MathF.Cos(a) * spd,
                            Vy = b.Vy * 0.55f + MathF.Sin(a) * spd - 8f,
                            Radius = Math.Clamp(b.Radius * (0.32f + (float)_rng.NextDouble() * 0.18f), 1.8f, 3.4f),
                            Angle = (float)(_rng.NextDouble() * Math.PI * 2.0),
                            AngularVel = ((float)_rng.NextDouble() - 0.5f) * 18f,
                            Alpha = 0.95f,
                            ShatterTimer = -1f
                        });
                    }
                    int nFlakes = Math.Clamp((int)MathF.Ceiling(b.Radius * 4.5f), 18, 36);
                    for (int k = 0; k < nFlakes && _falling.Count < MaxFallingParticles; k++)
                    {
                        float a = (float)(_rng.NextDouble() * Math.PI * 2.0);
                        float spd = 12f + (float)_rng.NextDouble() * 32f;
                        _falling.Add(new FallingSnow
                        {
                            X = b.X + ((float)_rng.NextDouble() - 0.5f) * b.Radius * 1.2f,
                            Y = b.Y + ((float)_rng.NextDouble() - 0.5f) * b.Radius * 1.2f,
                            Vx = b.Vx * 0.45f + MathF.Cos(a) * spd,
                            Vy = b.Vy * 0.45f + MathF.Sin(a) * spd - 6f,
                            Size = (byte)(_rng.Next(2) == 0 ? 2 : 1),
                            Alpha = 1f,
                            Spin = (float)(_rng.NextDouble() * Math.PI * 2.0),
                            Variant = (byte)_rng.Next(4)
                        });
                    }
                    for (int s = 0; s < 3; s++)
                    {
                        _sparkles.Add(new SnowSparkle
                        {
                            X = b.X + ((float)_rng.NextDouble() - 0.5f) * b.Radius * 1.4f,
                            Y = b.Y + ((float)_rng.NextDouble() - 0.5f) * b.Radius,
                            Vy = -6f - (float)_rng.NextDouble() * 10f,
                            Life = 0f,
                            MaxLife = 0.45f + (float)_rng.NextDouble() * 0.25f
                        });
                    }
                    _balls.RemoveAt(i);
                    continue;
                }
            }

            if (b.Y > SurfaceYLog + 6f) b.Alpha -= dt * 1.8f;
            if (_rng.NextDouble() < dt * 26.0 && b.Alpha > 0.2f && _falling.Count < MaxFallingParticles)
            {
                _falling.Add(new FallingSnow
                {
                    X = b.X + ((float)_rng.NextDouble() - 0.5f) * b.Radius,
                    Y = b.Y + ((float)_rng.NextDouble() - 0.5f) * b.Radius,
                    Vx = -b.Vx * 0.25f + ((float)_rng.NextDouble() - 0.5f) * 12f,
                    Vy = -6f + (float)_rng.NextDouble() * 12f,
                    Size = 1,
                    Alpha = b.Alpha * 0.9f,
                    Variant = (byte)_rng.Next(4)
                });
            }

            if (b.Alpha <= 0.03f || b.Y >= maxY || b.X <= -10f || b.X >= maxX)
                _balls.RemoveAt(i);
            else
                _balls[i] = b;
        }
        _balls.AddRange(extraChunks);
    }

    private void UpdateSparkles(float dt)
    {
        for (int i = _sparkles.Count - 1; i >= 0; i--)
        {
            var s = _sparkles[i];
            s.Life += dt;
            s.Y += s.Vy * dt;
            s.X += MathF.Sin(s.Life * 4f) * 4f * dt;
            if (s.Life >= s.MaxLife) _sparkles.RemoveAt(i);
            else _sparkles[i] = s;
        }
    }

    public bool FindBestSnowTarget(float catCol, out int targetCol, out int pushDir)
    {
        targetCol = 0;
        pushDir = 1;
        int len = _columns.Length;
        if (len < 8) return false;

        float peakAvg = 0f;
        for (int i = 0; i < len; i++)
        {
            int s0 = Math.Max(0, i - 3), s1 = Math.Min(len, i + 4);
            float sum = 0f;
            for (int k = s0; k < s1; k++) sum += _columns[k];
            float avg = sum / (s1 - s0);
            if (avg > peakAvg) peakAvg = avg;
        }
        if (peakAvg < 1.5f) return false;

        var prefix = new float[len + 1];
        float running = 0f;
        for (int i = 0; i < len; i++) { running += _columns[i]; prefix[i + 1] = running; }
        float totalSnow = running;
        float cc = Math.Clamp(catCol, 0f, len - 1f);

        float bestScore = 0f;
        bool found = false;
        for (int col = 0; col < len; col++)
        {
            if (_columns[col] < 1.0f) continue;
            float walkDist = MathF.Abs(cc - col);

            float rightSnow = totalSnow - prefix[col];
            float rightScore = rightSnow / ((len - col) + walkDist + 12f);
            if (rightScore > bestScore) { bestScore = rightScore; targetCol = col; pushDir = 1; found = true; }

            float leftSnow = prefix[col + 1];
            float leftScore = leftSnow / ((col + 1) + walkDist + 12f);
            if (leftScore > bestScore) { bestScore = leftScore; targetCol = col; pushDir = -1; found = true; }
        }
        return found;
    }

    public void ScoopSnowAt(float catCol, int pushDir, float speedLog, float dt, ref float carriedSnow, ref float snowballAngle)
    {
        int cCol = (int)MathF.Round(catCol);
        int start = pushDir > 0 ? -6 : -24;
        int end = pushDir > 0 ? 24 : 6;
        float scooped = 0f;
        for (int off = start; off <= end; off++)
        {
            int idx = cCol + off;
            if (idx >= 0 && idx < _columns.Length && _columns[idx] > 0.02f)
            {
                float take = MathF.Min(_columns[idx], 32f * dt);
                _columns[idx] -= take;
                scooped += take;
            }
        }

        float rawGain = scooped * 0.14f;
        float prev = carriedSnow;
        carriedSnow = MathF.Min(MaxSnowballLog, carriedSnow + MathF.Min(rawGain, 6.5f * dt));
        float overflow = MathF.Max(0f, (prev + rawGain) - MaxSnowballLog);
        float radius = 2.0f + Math.Clamp(carriedSnow / MaxSnowballLog, 0f, 1f) * 6.0f;
        snowballAngle += pushDir * speedLog * dt / MathF.Max(2f, radius);

        float ballX = WinLeftLog + catCol + pushDir * (16f + radius);
        float ballY = SurfaceYLog - radius;
        if (overflow > 0.02f)
        {
            int extra = Math.Clamp((int)MathF.Ceiling(overflow * 5f), 1, 5);
            for (int k = 0; k < extra && _falling.Count < MaxFallingParticles; k++)
            {
                float a = (float)(_rng.NextDouble() * Math.PI * 2.0);
                _falling.Add(new FallingSnow
                {
                    X = ballX + MathF.Cos(a) * radius * 0.85f,
                    Y = ballY + MathF.Sin(a) * radius * 0.65f,
                    Vx = pushDir * (12f + (float)_rng.NextDouble() * 20f) + ((float)_rng.NextDouble() - 0.5f) * 16f,
                    Vy = -14f - (float)_rng.NextDouble() * 20f,
                    Size = (byte)(_rng.Next(2) == 0 ? 2 : 1),
                    Alpha = 1f,
                    Variant = (byte)_rng.Next(4)
                });
            }
        }
        else if (_rng.NextDouble() < dt * 10.0 && _falling.Count < MaxFallingParticles)
        {
            _falling.Add(new FallingSnow
            {
                X = ballX + pushDir * radius * 0.7f,
                Y = SurfaceYLog - 1.5f,
                Vx = pushDir * (8f + (float)_rng.NextDouble() * 14f),
                Vy = -10f - (float)_rng.NextDouble() * 12f,
                Size = 1,
                Alpha = 0.9f,
                Variant = (byte)_rng.Next(4)
            });
        }
    }

    public void LaunchSnowball(int pushDir, ref float carriedSnow, ref float snowballAngle)
    {
        int len = _columns.Length;
        int e0 = pushDir > 0 ? Math.Max(0, len - 24) : 0;
        int e1 = pushDir > 0 ? len : Math.Min(24, len);
        for (int i = e0; i < e1; i++)
        {
            carriedSnow = MathF.Min(MaxSnowballLog, carriedSnow + _columns[i] * 0.12f);
            _columns[i] = 0f;
        }

        float ratio = Math.Clamp(carriedSnow / MaxSnowballLog, 0f, 1f);
        float radius = 2.5f + ratio * 5.5f;
        float ex = IsInsideTop
            ? (pushDir > 0 ? WinLeftLog + WinWidthLog - radius - 4f : WinLeftLog + radius + 4f)
            : (pushDir > 0 ? WinLeftLog + WinWidthLog : WinLeftLog);
        float vx = IsInsideTop ? -pushDir * 14f : pushDir * 26f;
        float vy = IsInsideTop ? -14f : -18f;
        float angVel = IsInsideTop ? -pushDir * 7.5f : pushDir * 9.0f;

        if (carriedSnow > 0.3f)
        {
            _balls.Add(new RollingSnowball
            {
                X = ex, Y = SurfaceYLog - radius,
                Vx = vx, Vy = vy, Radius = radius,
                Angle = snowballAngle, AngularVel = angVel,
                Alpha = 1f, ShatterTimer = 0.14f
            });
        }

        int chunks = Math.Clamp((int)MathF.Ceiling(carriedSnow * 0.9f), 6, 16);
        for (int k = 0; k < chunks && _falling.Count < MaxFallingParticles; k++)
        {
            _falling.Add(new FallingSnow
            {
                X = ex + ((float)_rng.NextDouble() - 0.5f) * radius * 1.4f,
                Y = SurfaceYLog - radius + ((float)_rng.NextDouble() - 0.5f) * radius,
                Vx = vx * 0.7f + ((float)_rng.NextDouble() - 0.5f) * 18f,
                Vy = vy * 0.8f + ((float)_rng.NextDouble() - 0.5f) * 18f,
                Size = (byte)(_rng.Next(2) == 0 ? 2 : 1),
                Alpha = 1f,
                Variant = (byte)_rng.Next(4)
            });
        }

        carriedSnow = 0f;
        snowballAngle = 0f;
    }

    private readonly record struct SeasonPalette(
        float TopR, float TopG, float TopB,
        float MidR, float MidG, float MidB,
        float BotR, float BotG, float BotB,
        float DripR, float DripG, float DripB,
        float HaloR, float HaloG, float HaloB,
        float GlintR, float GlintG, float GlintB,
        byte ShadowR, byte ShadowG, byte ShadowB,
        byte BallHiR, byte BallHiG, byte BallHiB,
        byte BallMidR, byte BallMidG, byte BallMidB,
        byte BallShR, byte BallShG, byte BallShB,
        byte BallRimR, byte BallRimG, byte BallRimB);

    private static SeasonPalette GetPalette(SeasonTheme s) => s switch
    {
        SeasonTheme.Spring => new(
            1.00f, 0.90f, 0.95f,   // soft sakura blush top
            0.98f, 0.72f, 0.84f,   // cherry blossom mid
            0.84f, 0.48f, 0.64f,   // deeper rose underside
            0.92f, 0.58f, 0.74f,
            1.00f, 0.84f, 0.92f,
            0.55f, 0.45f, 0.25f,   // golden pollen sparkle
            92, 38, 62,
            255, 244, 248, 250, 178, 208, 214, 120, 162, 184, 96, 134),

        SeasonTheme.Summer => new(
            0.64f, 0.92f, 0.52f,   // sunlit meadow tip
            0.34f, 0.74f, 0.34f,   // lush summer grass mid
            0.18f, 0.48f, 0.22f,   // mossy shade underside
            0.24f, 0.58f, 0.26f,
            0.76f, 0.98f, 0.64f,
            0.65f, 0.60f, 0.12f,   // sunny golden daisy/firefly speck!
            24, 58, 28,
            255, 254, 214, 232, 236, 118, 138, 188, 72, 92, 146, 48),

        SeasonTheme.Autumn => new(
            0.98f, 0.74f, 0.32f,   // golden amber top
            0.88f, 0.44f, 0.20f,   // burnt orange mid
            0.58f, 0.22f, 0.16f,   // rich maple crimson underside
            0.72f, 0.28f, 0.18f,
            1.00f, 0.78f, 0.42f,
            0.60f, 0.44f, 0.10f,   // sunlit amber glint
            74, 28, 18,
            255, 224, 128, 232, 122, 54, 164, 58, 36, 118, 42, 26),

        _ => new( // Winter
            0.99f, 0.996f, 1.00f,
            0.89f, 0.95f, 0.995f,
            0.74f, 0.85f, 0.96f,
            0.78f, 0.89f, 0.98f,
            0.84f, 0.94f, 1.00f,
            0.35f, 0.45f, 0.55f,
            46, 66, 97,
            253, 254, 255, 228, 241, 253, 194, 218, 244, 146, 178, 212)
    };

    private static (byte R, byte G, byte B) GetParticleColor(SeasonTheme season, byte variant) => season switch
    {
        SeasonTheme.Spring => variant switch
        {
            0 => (255, 226, 238),
            1 => (255, 174, 206),
            2 => (248, 144, 186),
            _ => (255, 242, 248)
        },
        SeasonTheme.Summer => variant switch
        {
            0 => (255, 244, 124),
            1 => (210, 255, 134),
            2 => (255, 218, 92),
            _ => (248, 255, 218)
        },
        SeasonTheme.Autumn => variant switch
        {
            0 => (248, 182, 56),
            1 => (232, 114, 46),
            2 => (198, 58, 52),
            _ => (252, 214, 88)
        },
        _ => (245, 252, 255)
    };

    public unsafe void RenderBgra(IntPtr dstBits, int dstW, int dstH)
    {
        if (dstBits == IntPtr.Zero || dstW <= 0 || dstH <= 0) return;
        byte* ptr = (byte*)dstBits;
        new Span<byte>(ptr, dstW * dstH * 4).Clear();

        var season = PatiSettings.ResolveSeason(ActiveSeason);
        var pal = GetPalette(season);
        float invScale = 1f / DpiScale;

        // 1. Two-layer atmospheric drifting particles (winter snow, spring petals, summer fireflies, autumn leaves!)
        DrawAtmosphericLayer(ptr, dstW, dstH, season, 22f, season == SeasonTheme.Summer ? -6f : 18f, 1.3f, 1.25f, 0.55f);
        DrawAtmosphericLayer(ptr, dstW, dstH, season, 32f, season == SeasonTheme.Summer ? 10f : 32f, 9.7f, 1.95f, 0.88f);

        // 2. Scalloped seasonal ground bank (snowdrift / sakura petal bed / summer meadow moss / autumn leaf pile!)
        float winLeft = WinLeftLog;
        float winRight = winLeft + WinWidthLog;
        int xMinPx = Math.Max(0, (int)MathF.Floor(winLeft * DpiScale));
        int xMaxPx = Math.Min(dstW - 1, (int)MathF.Ceiling(winRight * DpiScale));
        int numCols = _columns.Length;

        for (int px = xMinPx; px <= xMaxPx; px++)
        {
            float xf = (px + 0.5f) * invScale;
            int col = (int)(xf - winLeft);
            if (col < 0 || col >= numCols) continue;
            float snowH = _columns[col];
            if (snowH <= 0.4f) continue;

            float edgeTaper = SmoothStep(0f, 4f, xf - winLeft) * SmoothStep(0f, 4f, winRight - xf);
            if (edgeTaper <= 0.01f) continue;

            float waveFreq = season == SeasonTheme.Summer ? 0.36f : 0.19f;
            float wave = 0.5f + 0.5f * MathF.Sin(xf * waveFreq + MathF.Sin(xf * 0.065f) * 2.2f);
            float drip = 0.5f + 0.5f * MathF.Sin(xf * 0.48f + 1.3f);
            float overhang = Math.Clamp(snowH / 9f, 0f, 1f) * (1.8f + wave * 3.0f + drip * drip * drip * 2.8f);
            float snowTopY = SurfaceYLog - snowH;
            float snowBotY = SurfaceYLog + overhang;
            float totalH = MathF.Max(1f, snowH + overhang);

            int pyStart = Math.Max(0, (int)MathF.Floor((snowTopY - 2f) * DpiScale));
            int pyEnd = Math.Min(dstH - 1, (int)MathF.Ceiling((snowBotY + 1.5f) * DpiScale));

            for (int py = pyStart; py <= pyEnd; py++)
            {
                float yf = (py + 0.5f) * invScale;
                float distBelowTop = yf - snowTopY;
                if (distBelowTop < 0f)
                {
                    float halo = SmoothStep(-2f, 0f, distBelowTop) * 0.18f * edgeTaper;
                    byte a = (byte)(halo * 255f);
                    if (a > 1) BlendPx(ptr, dstW, dstH, px, py, (byte)(pal.HaloR * 255f), (byte)(pal.HaloG * 255f), (byte)(pal.HaloB * 255f), a);
                }
                else if (yf <= snowBotY + 1.2f)
                {
                    float botAa = 1f - SmoothStep(snowBotY - 0.8f, snowBotY + 0.6f, yf);
                    float topAa = SmoothStep(0f, 1f, distBelowTop + 0.7f);
                    float alpha = topAa * botAa * 0.96f * edgeTaper;

                    if (alpha > 0.01f)
                    {
                        float depth = Math.Clamp(distBelowTop / totalH, 0f, 1f);
                        float t1 = SmoothStep(0.05f, 0.52f, depth);
                        float t2 = SmoothStep(0.52f, 1f, depth);
                        float r = Mix(Mix(pal.TopR, pal.MidR, t1), pal.BotR, t2);
                        float g = Mix(Mix(pal.TopG, pal.MidG, t1), pal.BotG, t2);
                        float b = Mix(Mix(pal.TopB, pal.MidB, t1), pal.BotB, t2);

                        // Subtle multi-hue texture variation for autumn leaves & spring petals!
                        if (season is SeasonTheme.Autumn or SeasonTheme.Spring)
                        {
                            float patch = Hash21(MathF.Floor(xf * 0.22f) + 7f, MathF.Floor(yf * 0.35f) + 3f);
                            if (season == SeasonTheme.Autumn && patch > 0.68f)
                            {
                                r = Mix(r, 0.78f, 0.38f);
                                g = Mix(g, 0.20f, 0.38f);
                                b = Mix(b, 0.16f, 0.38f);
                            }
                            else if (season == SeasonTheme.Spring && patch > 0.72f)
                            {
                                r = Mix(r, 1.00f, 0.35f);
                                g = Mix(g, 0.96f, 0.35f);
                                b = Mix(b, 0.98f, 0.35f);
                            }
                        }

                        if (yf > SurfaceYLog)
                        {
                            float dropT = Math.Clamp((yf - SurfaceYLog) / MathF.Max(0.5f, overhang), 0f, 1f);
                            r = Mix(r, pal.DripR, dropT * 0.45f);
                            g = Mix(g, pal.DripG, dropT * 0.45f);
                            b = Mix(b, pal.DripB, dropT * 0.45f);
                        }

                        float rim = 1f - SmoothStep(0f, 1.8f, distBelowTop);
                        r += 0.08f * rim;
                        g += 0.08f * rim;
                        b += 0.06f * rim;

                        if (yf <= SurfaceYLog + 1.0f)
                        {
                            float sh = Hash21(MathF.Floor(xf * 0.5f) + 51.2f, MathF.Floor(yf * 0.5f) + 51.2f);
                            if (sh > 0.94f)
                            {
                                float sVal = MathF.Max(0f, MathF.Sin(_time * 5f + sh * 80f));
                                float tw = sVal * sVal;
                                tw = tw * tw * tw;
                                r += pal.GlintR * tw;
                                g += pal.GlintG * tw;
                                b += pal.GlintB * tw;
                            }
                        }

                        BlendPx(ptr, dstW, dstH, px, py,
                            (byte)(Math.Clamp(r, 0f, 1f) * 255f),
                            (byte)(Math.Clamp(g, 0f, 1f) * 255f),
                            (byte)(Math.Clamp(b, 0f, 1f) * 255f),
                            (byte)(Math.Clamp(alpha, 0f, 1f) * 255f));
                    }
                    else if (yf > snowBotY)
                    {
                        float shA = (1f - SmoothStep(snowBotY, snowBotY + 1.2f, yf)) * 0.22f * edgeTaper;
                        byte a = (byte)(shA * 255f);
                        if (a > 1) BlendPx(ptr, dstW, dstH, px, py, pal.ShadowR, pal.ShadowG, pal.ShadowB, a);
                    }
                }
            }
        }

        // 3. Active falling seasonal particles (shaped petals / leaves / glowing fireflies / snow dots!)
        for (int i = 0; i < _flakes.Count; i++)
        {
            var f = _flakes[i];
            float tf = Math.Clamp(f.Y / 28f, 0f, 1f);
            float sa = tf * tf * 0.90f;
            if (sa <= 0.01f) continue;
            var (cr, cg, cb) = GetParticleColor(season, f.Variant);
            DrawSeasonalParticle(ptr, dstW, dstH, season, f.X * DpiScale, f.Y * DpiScale, f.Size * DpiScale, f.Spin, sa, cr, cg, cb);
        }
        for (int i = 0; i < _falling.Count; i++)
        {
            var p = _falling[i];
            if (p.Alpha <= 0.02f) continue;
            var (cr, cg, cb) = GetParticleColor(season, p.Variant);
            DrawSeasonalParticle(ptr, dstW, dstH, season, p.X * DpiScale, p.Y * DpiScale, p.Size * DpiScale, p.Spin, p.Alpha, cr, cg, cb);
        }

        // 4. Rolling & shattering seasonal balls (snowball / sakura ball / dandelion puff / leaf ball!)
        for (int i = 0; i < _balls.Count; i++)
        {
            var b = _balls[i];
            DrawSeasonalBallPx(ptr, dstW, dstH, pal, b.X * DpiScale, b.Y * DpiScale, b.Radius * DpiScale, b.Angle, b.Alpha);
        }

        // 5. Sparkles (ice / golden pollen / sunlight / amber!)
        byte spR = (byte)(season == SeasonTheme.Winter ? 255 : 255);
        byte spG = (byte)(season == SeasonTheme.Spring ? 200 : 238);
        byte spB = (byte)(season == SeasonTheme.Spring ? 226 : (season == SeasonTheme.Winter ? 185 : 112));
        for (int i = 0; i < _sparkles.Count; i++)
        {
            var sp = _sparkles[i];
            float fade = 1f - Math.Clamp(sp.Life / sp.MaxLife, 0f, 1f);
            int sx = (int)MathF.Round(sp.X * DpiScale);
            int sy = (int)MathF.Round(sp.Y * DpiScale);
            byte a = (byte)(fade * 255f);
            BlendPx(ptr, dstW, dstH, sx, sy, spR, spG, spB, a);
            BlendPx(ptr, dstW, dstH, sx - 1, sy, 255, 255, 255, (byte)(a / 2));
            BlendPx(ptr, dstW, dstH, sx + 1, sy, 255, 255, 255, (byte)(a / 2));
            BlendPx(ptr, dstW, dstH, sx, sy - 1, 255, 255, 255, (byte)(a / 2));
            BlendPx(ptr, dstW, dstH, sx, sy + 1, 255, 255, 255, (byte)(a / 2));
        }
    }

    private unsafe void DrawAtmosphericLayer(byte* ptr, int w, int h, SeasonTheme season, float cellSize, float speed, float seed, float maxR, float brightness)
    {
        float winLeft = WinLeftLog;
        float winRight = winLeft + WinWidthLog;
        int cyMin = (int)MathF.Floor((-_time * speed) / cellSize) - 1;
        int cyMax = (int)MathF.Ceiling((SurfaceYLog - _time * speed) / cellSize) + 1;
        if (cyMin > cyMax) (cyMin, cyMax) = (cyMax, cyMin);
        int cxMin = (int)MathF.Floor((winLeft - cellSize) / cellSize);
        int cxMax = (int)MathF.Ceiling((winRight + cellSize) / cellSize);

        for (int cy = cyMin; cy <= cyMax; cy++)
        {
            for (int cx = cxMin; cx <= cxMax; cx++)
            {
                float hh = Hash21(cx + seed, cy + seed);
                if (hh > 0.18f) continue;

                float ox = (Hash21(cx + seed + 13.7f, cy + seed + 13.7f) - 0.5f) * cellSize * 0.65f;
                float oy = (Hash21(cx + seed + 29.3f, cy + seed + 29.3f) - 0.5f) * cellSize * 0.65f;
                float py = (cy + 0.5f) * cellSize + oy + _time * speed;
                if (py < 0f || py >= SurfaceYLog) continue;

                float wind = MathF.Sin(_time * 0.9f + py * 0.02f + seed) * (cellSize * (season is SeasonTheme.Autumn or SeasonTheme.Spring ? 0.34f : 0.22f));
                float px = (cx + 0.5f) * cellSize + ox - wind;
                if (px < winLeft || px > winRight) continue;

                int col = Math.Clamp((int)(px - winLeft), 0, Math.Max(0, _columns.Length - 1));
                float snowTop = SurfaceYLog - (_columns.Length > 0 ? _columns[col] : 0f);
                if (py >= snowTop) continue;

                float tf = SmoothStep(0f, 28f, py);
                float edgeFade = SmoothStep(0f, 22f, px - winLeft) * SmoothStep(0f, 22f, winRight - px);
                float twinkle = season == SeasonTheme.Summer
                    ? 0.35f + 0.65f * MathF.Pow(MathF.Max(0f, MathF.Sin(_time * 2.8f + hh * 40f)), 2f)
                    : 0.78f + 0.22f * MathF.Sin(_time * 4f + hh * 40f);
                float alpha = Math.Clamp(tf * tf * edgeFade * twinkle * brightness, 0f, 0.95f);
                if (alpha <= 0.01f) continue;

                byte variant = (byte)((int)(hh * 400f) & 3);
                var (cr, cg, cb) = GetParticleColor(season, variant);
                float r = Mix(0.85f, maxR, Hash21(cx + seed + 7.1f, cy + seed + 7.1f));
                DrawSeasonalParticle(ptr, w, h, season, px * DpiScale, py * DpiScale, r * DpiScale, _time * 2.2f + hh * 20f, alpha, cr, cg, cb);
            }
        }
    }

    private static unsafe void DrawSeasonalParticle(byte* ptr, int w, int h, SeasonTheme season, float cx, float cy, float radius, float spin, float alpha, byte rr, byte gg, byte bb)
    {
        if (season == SeasonTheme.Spring || season == SeasonTheme.Autumn)
        {
            // Angled elliptical petal / crisp leaf silhouette!
            float rx = Math.Clamp(radius * (season == SeasonTheme.Autumn ? 1.85f : 1.55f), 1.5f, 5.2f);
            float ry = Math.Clamp(radius * (season == SeasonTheme.Autumn ? 1.05f : 0.90f), 1.0f, 3.2f);
            float cos = MathF.Cos(spin), sin = MathF.Sin(spin);
            int ext = (int)MathF.Ceiling(rx + 1f);
            int ix = (int)MathF.Round(cx), iy = (int)MathF.Round(cy);
            byte aMax = (byte)(Math.Clamp(alpha, 0f, 1f) * 242f);
            for (int py = iy - ext; py <= iy + ext; py++)
            {
                if (py < 0 || py >= h) continue;
                float dy = py + 0.5f - cy;
                for (int px = ix - ext; px <= ix + ext; px++)
                {
                    if (px < 0 || px >= w) continue;
                    float dx = px + 0.5f - cx;
                    float lx = (dx * cos + dy * sin) / rx;
                    float ly = (-dx * sin + dy * cos) / ry;
                    float d2 = lx * lx + ly * ly;
                    if (d2 <= 1.0f)
                    {
                        float soft = 1f - SmoothStep(0.55f, 1.0f, d2);
                        byte a = (byte)(soft * aMax);
                        if (a > 2) BlendPx(ptr, w, h, px, py, rr, gg, bb, a);
                    }
                }
            }
            return;
        }
        // Winter soft snowflake or Summer glowing firefly halo!
        float glowMul = season == SeasonTheme.Summer ? 1.65f : 1.0f;
        DrawSoftDot(ptr, w, h, cx, cy, radius * glowMul, alpha, rr, gg, bb);
    }

    private static unsafe void DrawSoftDot(byte* ptr, int w, int h, float cx, float cy, float radius, float alpha, byte rr, byte gg, byte bb)
    {
        float r = Math.Clamp(radius, 0.85f, 4.4f);
        int ext = (int)MathF.Ceiling(r * 1.35f);
        int ix = (int)MathF.Round(cx), iy = (int)MathF.Round(cy);
        float inner = r * 0.42f, outer = r * 1.25f;
        for (int py = iy - ext; py <= iy + ext; py++)
        {
            if (py < 0 || py >= h) continue;
            float dy = (py + 0.5f) - cy;
            for (int px = ix - ext; px <= ix + ext; px++)
            {
                if (px < 0 || px >= w) continue;
                float dx = (px + 0.5f) - cx;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                if (d < outer)
                {
                    float core = 1f - SmoothStep(inner, outer, d);
                    byte a = (byte)(core * alpha * 255f);
                    if (a > 2) BlendPx(ptr, w, h, px, py, rr, gg, bb, a);
                }
            }
        }
    }

    private static unsafe void DrawSeasonalBallPx(byte* ptr, int w, int h, SeasonPalette pal, float cx, float cy, float radius, float angle, float alpha)
    {
        int r = (int)MathF.Round(radius);
        if (r < 2 || alpha <= 0.02f) return;
        int icx = (int)MathF.Round(cx), icy = (int)MathF.Round(cy);
        int rSq = r * r, inSq = Math.Max(0, r - 1) * Math.Max(0, r - 1);
        byte aMain = (byte)(Math.Clamp(alpha, 0f, 1f) * 250f);
        byte aRim = (byte)(Math.Clamp(alpha, 0f, 1f) * 210f);

        for (int dy = -r; dy <= r; dy++)
        {
            int py = icy + dy;
            if (py < 0 || py >= h) continue;
            for (int dx = -r; dx <= r; dx++)
            {
                int px = icx + dx;
                if (px < 0 || px >= w) continue;
                int d2 = dx * dx + dy * dy;
                if (d2 > rSq) continue;
                if (d2 >= inSq && r >= 3)
                    BlendPx(ptr, w, h, px, py, pal.BallRimR, pal.BallRimG, pal.BallRimB, aRim);
                else if (dx + dy < -r / 3)
                    BlendPx(ptr, w, h, px, py, pal.BallHiR, pal.BallHiG, pal.BallHiB, aMain);
                else if (dy > r / 3)
                    BlendPx(ptr, w, h, px, py, pal.BallShR, pal.BallShG, pal.BallShB, aMain);
                else
                    BlendPx(ptr, w, h, px, py, pal.BallMidR, pal.BallMidG, pal.BallMidB, aMain);
            }
        }
        if (r >= 3)
        {
            float orbit = radius * 0.52f;
            for (int k = 0; k < 3; k++)
            {
                float a = angle + k * (MathF.PI * 2f / 3f);
                int px = icx + (int)MathF.Round(MathF.Cos(a) * orbit);
                int py = icy + (int)MathF.Round(MathF.Sin(a) * orbit);
                if (k == 0) BlendPx(ptr, w, h, px, py, 255, 255, 255, aMain);
                else BlendPx(ptr, w, h, px, py, pal.BallShR, pal.BallShG, pal.BallShB, aRim);
            }
        }
    }

    public static void DrawSnowballGdi(Graphics g, float cx, float cy, float radius, float angle, SeasonTheme season = SeasonTheme.Winter)
    {
        if (radius < 2f) return;
        var pal = GetPalette(PatiSettings.ResolveSeason(season));
        using var path = new GraphicsPath();
        path.AddEllipse(cx - radius, cy - radius, radius * 2f, radius * 2f);
        using (var pb = new PathGradientBrush(path)
        {
            CenterPoint = new PointF(cx - radius * 0.30f, cy - radius * 0.32f),
            CenterColor = Color.FromArgb(255, pal.BallHiR, pal.BallHiG, pal.BallHiB),
            SurroundColors = new[] { Color.FromArgb(245, pal.BallShR, pal.BallShG, pal.BallShB) }
        })
        {
            g.FillPath(pb, path);
        }
        using var rim = new Pen(Color.FromArgb(130, pal.BallRimR, pal.BallRimG, pal.BallRimB), 1.0f);
        g.DrawPath(rim, path);

        float orbit = radius * 0.52f;
        for (int k = 0; k < 3; k++)
        {
            float a = angle + k * (MathF.PI * 2f / 3f);
            float dx = cx + MathF.Cos(a) * orbit;
            float dy = cy + MathF.Sin(a) * orbit;
            float dr = Math.Max(1.2f, radius * 0.14f);
            using var b = new SolidBrush(k == 0
                ? Color.FromArgb(230, 255, 255, 255)
                : Color.FromArgb(145, pal.BallRimR, pal.BallRimG, pal.BallRimB));
            g.FillEllipse(b, dx - dr, dy - dr, dr * 2f, dr * 2f);
        }
    }

    private static unsafe void BlendPx(byte* ptr, int w, int h, int x, int y, byte r, byte g, byte b, byte a)
    {
        if (a == 0 || x < 0 || y < 0 || x >= w || y >= h) return;
        int idx = (y * w + x) * 4;
        if (a == 255)
        {
            ptr[idx] = b; ptr[idx + 1] = g; ptr[idx + 2] = r; ptr[idx + 3] = 255;
            return;
        }
        uint sa = a, inv = 255 - sa;
        uint sr = ((uint)r * sa + 127) / 255;
        uint sg = ((uint)g * sa + 127) / 255;
        uint sb = ((uint)b * sa + 127) / 255;
        ptr[idx] = (byte)Math.Min(255u, sb + ((uint)ptr[idx] * inv + 127) / 255);
        ptr[idx + 1] = (byte)Math.Min(255u, sg + ((uint)ptr[idx + 1] * inv + 127) / 255);
        ptr[idx + 2] = (byte)Math.Min(255u, sr + ((uint)ptr[idx + 2] * inv + 127) / 255);
        ptr[idx + 3] = (byte)Math.Min(255u, sa + ((uint)ptr[idx + 3] * inv + 127) / 255);
    }

    private static float SmoothStep(float e0, float e1, float x)
    {
        float t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float Mix(float a, float b, float t) => a + (b - a) * t;

    private static float Hash21(float px, float py)
    {
        float qx = (px * 123.34f) % 1f; if (qx < 0f) qx += 1f;
        float qy = (py * 456.21f) % 1f; if (qy < 0f) qy += 1f;
        float d = qx * (qx + 45.32f) + qy * (qy + 45.32f);
        qx += d; qy += d;
        float r = (qx * qy) % 1f;
        return r < 0f ? r + 1f : r;
    }
}
