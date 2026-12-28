using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PatiDesk;

public sealed class DesktopWorldController : IDisposable
{
    private const int WM_APP_TICK = 0x8002;
    private const float Gravity = 980f;
    private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hWinEventHook);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint uPeriod);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint uPeriod);
    [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettingsW(string? lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode);

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODEW
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public uint dmFields;
        public int dmPositionX, dmPositionY;
        public uint dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    private sealed class MsgPumpWindow : NativeWindow, IDisposable
    {
        public Action? OnTick;
        public MsgPumpWindow(string tag = "MAIN")
        {
            CreateHandle(new CreateParams { Caption = $"PatiDeskPump_{tag}", Parent = new IntPtr(-3) /* HWND_MESSAGE */ });
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_APP_TICK) { OnTick?.Invoke(); m.Result = IntPtr.Zero; return; }
            base.WndProc(ref m);
        }
        public void Dispose() { if (Handle != IntPtr.Zero) DestroyHandle(); }
    }

    private sealed class CatEntity : IDisposable
    {
        public int Index;
        public LayeredSpriteWindow Window;
        public float FootX, FootY, Vx, Vy;
        public IntPtr AttachedHwnd;
        public float AttachedOffsetX;
        public float AttachedOffsetY;
        public bool FreePinnedOnWindow;
        public bool FreePinnedOnDesktop;
        public bool AutoPlacedMiddleShelf;
        public bool PendingAutoMiddleShelf;
        public float DesktopShelfCenterX;
        public float DesktopShelfY;
        public bool OnDesktopIcon;
        public WalkableLedge DesktopIconLedge;
        public bool IsGrounded = true;
        public int Facing = 1;
        public CatAnimState State = CatAnimState.Walk;
        public float StateTimer = 3.5f;
        public float AnimPhase;
        public float BlinkTimer = 2.6f;
        public float BlinkValue;
        public float SquashX = 1f, SquashY = 1f;
        public float GrabTiltDeg, GrabOffsetX, GrabOffsetY;
        public float LastDragX, LastDragY, DragVelX, DragVelY;
        public float DragStartX, DragStartY;
        public bool DragMoved;
        public float ParticleAccum;
        public float HoverCooldown;
        public float YarnBatCooldown;
        public float PropBumpCooldown;
        public float NibbleCooldown;
        public float LevelSwitchTimer = 25f;
        public float SocialCooldown = 3.0f;
        public int PlayPartnerIdx = -1;
        public int SocialRole; // 0=none, 1=chaser, 2=runner, 3=booping
        public float SocialTimer;
        public float ClimbTargetY;
        // Cozy spot details & fading paw-print trail
        public float SpotStayTime;
        public float SpotAlpha;
        public float PawEmitAccum;
        public List<(float X, float Y, float Age)> PawTrail = new();
        public float LookX, LookY;
        public float WalkSpeedBase;
        public float CarriedSnow, SnowballAngle;
        public int SnowTargetCol, SnowPushDir = 1;
        public bool WalkingToSnow;
        public bool OnSnowInsideTop;
        public bool PendingNapAfterStretch;
        public int PushesSinceNap, PetCount;
        public float PetDecayTimer;
        public List<CatVisualParticle> Particles = new();

        public CatEntity(int idx, int w, int h, string monitorTag)
        {
            Index = idx;
            Window = new LayeredSpriteWindow($"PatiDeskCat_{idx}_{monitorTag}", w, h, clickThrough: false);
        }
        public void Dispose()
        {
            Window.Dispose();
        }
    }

    private sealed class PropEntity : IDisposable
    {
        public PropKind Kind;
        public LayeredSpriteWindow Window;
        public float FootX, FootY, Vx, Vy;
        public float SpinRad, WobbleDeg, WobbleVel;
        public IntPtr AttachedHwnd;
        public float AttachedOffsetX;
        public bool IsGrounded = true;
        public bool FreePinned;
        public float GrabOffX, GrabOffY, LastDragX, LastDragY, DragVx, DragVy;

        public PropEntity(PropKind kind, int w, int h, string monitorTag)
        {
            Kind = kind;
            Window = new LayeredSpriteWindow($"PatiDeskProp_{kind}_{monitorTag}", w, h, clickThrough: false);
        }
        public void Dispose() => Window.Dispose();
    }

    private static readonly object AmbientSoundLock = new();
    private static readonly Stopwatch GlobalAmbientClock = Stopwatch.StartNew();
    private static double _nextGlobalAmbientSec = 24.0;

    private readonly PatiSettings _settings;
    private readonly string? _targetDeviceName;
    private readonly bool _isPrimaryMonitor;
    private readonly bool _useExternalPacer;
    private readonly string _monitorTag;
    private readonly CatAudio _audio = new();
    private readonly WindowTracker _tracker = new();
    private readonly SnowWindowEngine _snow = new();
    private readonly Random _rng = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly MsgPumpWindow _pump;
    private readonly List<CatEntity> _cats = new();
    private readonly Dictionary<PropKind, PropEntity> _props = new();
    private readonly Dictionary<IntPtr, Rectangle> _prevWindowGeoms = new();
    private LayeredSpriteWindow? _laserWin;
    private LayeredSpriteWindow? _snowWin;
    private SnowWindowInfo? _trackedSnow;
    private IntPtr _pinnedSnowHwnd;
    private IntPtr _winEventHook;
    private WinEventDelegate? _winEventProc;
    private Thread? _pacerThread;

    private Action<Point, int?>? _onRequestContextMenu;
    private volatile bool _stop;
    private volatile bool _hiddenByFullscreen;
    private int _tickPending;
    private bool _timerPeriodActive;
    private int _monitorHz = 60;
    private float _dpiScale = 1.25f;
    private float _time;
    private double _lastTickSec;
    private double _lastRenderSec;
    private double _lastSnowTickSec;
    private double _lastWindowScanSec;
    private double _lastTopmostSec;
    private float _laserX, _laserY, _laserTargetX, _laserTargetY, _laserRetargetTimer;
    private bool _disposed;

    public bool IsPausedByFullscreen => _hiddenByFullscreen;
    public int MonitorRefreshHz => _monitorHz;
    public int ActiveCatCount => _cats.Count;
    public int LedgeCount => _tracker.Ledges.Count;
    public string? TargetDeviceName => _targetDeviceName;
    public bool IsPrimaryMonitor => _isPrimaryMonitor;
    public bool WantsFastTick => !_settings.Hidden && !_hiddenByFullscreen && !_settings.Paused;
    public bool NeedsHighRefresh
    {
        get
        {
            if (_settings.Hidden || _hiddenByFullscreen || _settings.Paused) return false;
            if (_settings.BehaviorMode == CatBehaviorMode.LaserToy) return true;
            if (SeasonEffectActive && _trackedSnow.HasValue) return true;
            for (int i = 0; i < _cats.Count; i++)
            {
                var c = _cats[i];
                if (c.DragMoved || !c.IsGrounded
                    || c.Particles.Count > 0 || c.PawTrail.Count > 0
                    || MathF.Abs(c.SquashX - 1f) > 0.01f
                    || c.State is not (CatAnimState.Idle or CatAnimState.Sit or CatAnimState.Loaf or CatAnimState.Sleep))
                    return true;
            }
            foreach (var p in _props.Values)
            {
                if (p.Window.IsDragging || !p.IsGrounded
                    || MathF.Abs(p.Vx) > 0.5f || MathF.Abs(p.Vy) > 0.5f
                    || MathF.Abs(p.WobbleDeg) > 0.15f || MathF.Abs(p.WobbleVel) > 0.15f)
                    return true;
            }
            return false;
        }
    }
    private bool HasAmbientPropAnimation
    {
        get
        {
            foreach (var p in _props.Values)
                if (p.Kind is PropKind.CoffeeCup or PropKind.DeskLamp) return true;
            return false;
        }
    }
    public Action<string?, float>? OnRequestScaleDelta;
    private bool SeasonEffectActive => _settings.EnableSnowMode && _settings.Season != SeasonTheme.Off;

    public bool IsSnowActive => SeasonEffectActive && _trackedSnow.HasValue;

    public DesktopWorldController(
        PatiSettings settings,
        Action<Point, int?> onRequestContextMenu,
        string? targetDeviceName = null,
        bool isPrimaryMonitor = true,
        bool useExternalPacer = false)
    {
        _settings = settings;
        _onRequestContextMenu = onRequestContextMenu;
        _targetDeviceName = targetDeviceName;
        _isPrimaryMonitor = isPrimaryMonitor;
        _useExternalPacer = useExternalPacer;
        _monitorTag = SanitizeDeviceTag(targetDeviceName ?? (Screen.PrimaryScreen?.DeviceName ?? "MAIN"));
        _tracker.TargetDeviceName = targetDeviceName;
        _pump = new MsgPumpWindow(_monitorTag);

        var scr = _tracker.GetTargetScreen();
        _dpiScale = QueryDpiScaleForScreen(scr);
        _monitorHz = QueryMonitorHzForDevice(scr.DeviceName);

        _pump.OnTick = OnTick;
        _winEventProc = OnWinEvent;
        _winEventHook = SetWinEventHook(
            EVENT_OBJECT_LOCATIONCHANGE,
            EVENT_OBJECT_LOCATIONCHANGE,
            IntPtr.Zero,
            _winEventProc,
            0, 0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

        _tracker.Refresh(_settings.JumpOnWindows, _dpiScale, InsideTopOffsetPx, _settings.JumpOnDesktopIcons);
        SyncEntitiesFromSettings(initialPlacement: true);
        _lastTickSec = _clock.Elapsed.TotalSeconds;
        _lastSnowTickSec = _lastTickSec;

        if (!_useExternalPacer)
        {
            try { timeBeginPeriod(1); _timerPeriodActive = true; } catch (Exception ex) { PatiLog.Warn("DesktopWorld.timeBeginPeriod", ex); }
            _pacerThread = new Thread(PacerLoop)
            {
                IsBackground = true,
                Name = $"PatiDesk.FramePacer.{_monitorTag}",
                Priority = ThreadPriority.AboveNormal
            };
            _pacerThread.Start();
        }
    }

    private static string SanitizeDeviceTag(string dev)
    {
        string cleaned = dev.Replace(@"\\.\", "").Replace("\\", "").Replace("/", "").Trim();
        return string.IsNullOrEmpty(cleaned) ? "MAIN" : cleaned;
    }

    private List<PropPlacement> GetMyPropList()
    {
        if (_isPrimaryMonitor || string.IsNullOrEmpty(_targetDeviceName))
            return _settings.Props;
        if (!_settings.MonitorProps.TryGetValue(_targetDeviceName, out var list))
        {
            list = new List<PropPlacement>();
            _settings.MonitorProps[_targetDeviceName] = list;
        }
        return list;
    }

    public void RequestTickPost()
    {
        if (_disposed || _pump.Handle == IntPtr.Zero) return;
        if (Interlocked.CompareExchange(ref _tickPending, 1, 0) == 0)
        {
            if (!PostMessage(_pump.Handle, WM_APP_TICK, IntPtr.Zero, IntPtr.Zero))
                Interlocked.Exchange(ref _tickPending, 0);
        }
    }

    public void RefreshDisplayMetrics()
    {
        var scr = _tracker.GetTargetScreen();
        _dpiScale = QueryDpiScaleForScreen(scr);
        _monitorHz = QueryMonitorHzForDevice(scr.DeviceName);
        ApplySettings();
    }

    private static float QueryDpiScaleForScreen(Screen scr)
    {
        try
        {
            var pt = new POINT { X = scr.Bounds.Left + scr.Bounds.Width / 2, Y = scr.Bounds.Top + scr.Bounds.Height / 2 };
            IntPtr hmon = MonitorFromPoint(pt, 2 /* MONITOR_DEFAULTTONEAREST */);
            if (hmon != IntPtr.Zero && GetDpiForMonitor(hmon, 0 /* MDT_EFFECTIVE_DPI */, out uint dx, out _) == 0 && dx >= 72)
                return Math.Clamp(dx / 96f, 0.75f, 3.0f);
        }
        catch (Exception ex) { PatiLog.Warn("QueryDpiScaleForScreen", ex); }
        return QueryDpiScale();
    }

    private static int QueryMonitorHzForDevice(string deviceName)
    {
        try
        {
            var dm = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
            if (EnumDisplaySettingsW(deviceName, -1 /* ENUM_CURRENT_SETTINGS */, ref dm) && dm.dmDisplayFrequency is >= 24 and <= 480)
                return (int)dm.dmDisplayFrequency;
        }
        catch (Exception ex) { PatiLog.Warn("QueryMonitorHzForDevice", ex); }
        return QueryMonitorHz();
    }

    private static float QueryDpiScale()
    {
        try
        {
            using var g = Graphics.FromHwnd(IntPtr.Zero);
            return Math.Clamp(g.DpiX / 96f, 0.75f, 3.0f);
        }
        catch (Exception ex) { PatiLog.Warn("QueryDpiScale", ex); return 1.25f; }
    }

    private static int QueryMonitorHz()
    {
        try
        {
            IntPtr dc = GetDC(IntPtr.Zero);
            int hz = GetDeviceCaps(dc, 116 /* VREFRESH */);
            ReleaseDC(IntPtr.Zero, dc);
            return hz is >= 24 and <= 480 ? hz : 60;
        }
        catch (Exception ex) { PatiLog.Warn("QueryMonitorHz", ex); return 60; }
    }

    private float MyScalePercent => _settings.GetScaleForMonitor(_targetDeviceName);
    private float EffectiveScale => _dpiScale * (MyScalePercent / 100f);
    private float InsideTopOffsetPx => SnowWindowEngine.ComputeInsideTopOffsetPx(_dpiScale, MyScalePercent);

    private void PacerLoop()
    {
        long vsync = 0;
        var sw = Stopwatch.StartNew();
        double nextMs = sw.Elapsed.TotalMilliseconds;

        while (!_stop)
        {
            if (_settings.Hidden || _hiddenByFullscreen || _settings.Paused)
            {
                // Still wake up softly so fullscreen exit / resume responds immediately!
                Thread.Sleep(120);
                if (PostMessage(_pump.Handle, WM_APP_TICK, IntPtr.Zero, IntPtr.Zero))
                    Interlocked.Exchange(ref _tickPending, 1);
                nextMs = sw.Elapsed.TotalMilliseconds;
                continue;
            }

            int hz = Math.Max(30, _monitorHz);
            int desired = _settings.TargetFps;
            int target = desired <= 0 ? hz : Math.Clamp(desired, 15, 240);

            if (desired <= 0 || (hz % target == 0 && hz / target is >= 1 and <= 4))
            {
                int div = desired <= 0 ? 1 : Math.Max(1, hz / target);
                if (DwmFlush() == 0)
                {
                    vsync++;
                    if (vsync % div != 0) continue;
                    if (Interlocked.CompareExchange(ref _tickPending, 1, 0) == 0)
                    {
                        if (!PostMessage(_pump.Handle, WM_APP_TICK, IntPtr.Zero, IntPtr.Zero))
                            Interlocked.Exchange(ref _tickPending, 0);
                    }
                    nextMs = sw.Elapsed.TotalMilliseconds;
                    continue;
                }
            }

            double interval = 1000.0 / target;
            nextMs += interval;
            double wait = nextMs - sw.Elapsed.TotalMilliseconds;
            if (wait > 1.5) Thread.Sleep((int)wait);
            else if (wait < -interval * 2.0) nextMs = sw.Elapsed.TotalMilliseconds;
            while (!_stop && sw.Elapsed.TotalMilliseconds < nextMs) Thread.SpinWait(64);

            if (Interlocked.CompareExchange(ref _tickPending, 1, 0) == 0)
            {
                if (!PostMessage(_pump.Handle, WM_APP_TICK, IntPtr.Zero, IntPtr.Zero))
                    Interlocked.Exchange(ref _tickPending, 0);
            }
        }
    }

    private float NextLevelSwitchDelay()
    {
        int lo = Math.Clamp(_settings.SwitchIntervalMinSec, 5, 180);
        int hi = Math.Clamp(_settings.SwitchIntervalMaxSec, lo, 240);
        return lo + (float)_rng.NextDouble() * (hi - lo);
    }

    private int CountCatsOnLedge(WalkableLedge l, CatEntity exclude, float s, HashSet<(IntPtr Hwnd, int TopBucket)>? reserved = null)
    {
        int count = 0;
        int tb = (int)MathF.Round(l.Top / MathF.Max(20f, 36f * s));
        if (reserved is not null && reserved.Contains((l.Hwnd, tb))) count += 2;
        foreach (var o in _cats)
        {
            if (o == exclude) continue;
            float oy = o.FootY;
            IntPtr oHwnd = o.AttachedHwnd;
            bool sameHwnd = oHwnd == l.Hwnd && (l.Hwnd != IntPtr.Zero || (!l.IsDesktopIcon && !o.OnDesktopIcon));
            if (sameHwnd && MathF.Abs(oy - l.Top) <= 44f * s)
                count++;
            else if (MathF.Abs(oy - l.Top) <= 36f * s && l.Left <= o.FootX && o.FootX <= l.Right)
                count++;
        }
        return count;
    }

    public void SwitchLevelNow()
    {
        _audio.Pack = _settings.SoundPack;
        _tracker.Refresh(_settings.JumpOnWindows, _dpiScale, InsideTopOffsetPx, _settings.JumpOnDesktopIcons);
        var reserved = new HashSet<(IntPtr Hwnd, int TopBucket)>();
        float s = _dpiScale;
        foreach (var c in _cats)
        {
            if (c.State == CatAnimState.Grabbed) continue;
            TriggerTopBottomSwitch(c, s, reserved);
            c.LevelSwitchTimer = NextLevelSwitchDelay();
        }
    }

    private float PickPreferredX(float minX, float maxX, int? preferredSide = null)
    {
        if (maxX <= minX + 4f) return (minX + maxX) * 0.5f;
        int pct = Math.Clamp(_settings.EdgePreferencePercent, 0, 100);
        if (pct > 0 && _rng.Next(100) < pct)
        {
            var wa = _tracker.GetTargetScreen().WorkingArea;
            float band = wa.Width * 0.24f;
            float leftEnd = Math.Min(maxX, wa.Left + band);
            float rightStart = Math.Max(minX, wa.Right - band);
            bool hasLeft = leftEnd > minX + 12f;
            bool hasRight = maxX > rightStart + 12f;

            if (hasLeft && hasRight)
            {
                int side = preferredSide ?? (_rng.Next(2) == 0 ? -1 : 1);
                if (side < 0) return minX + (float)_rng.NextDouble() * (leftEnd - minX);
                return rightStart + (float)_rng.NextDouble() * (maxX - rightStart);
            }
            if (hasLeft) return minX + (float)_rng.NextDouble() * (leftEnd - minX);
            if (hasRight) return rightStart + (float)_rng.NextDouble() * (maxX - rightStart);

            // Narrow/centered ledge: still prefer its own left/right outer quarter!
            float q = (maxX - minX) * 0.26f;
            int s2 = preferredSide ?? (_rng.Next(2) == 0 ? -1 : 1);
            return s2 < 0
                ? minX + (float)_rng.NextDouble() * q
                : maxX - (float)_rng.NextDouble() * q;
        }
        return minX + (float)_rng.NextDouble() * (maxX - minX);
    }

    private int CountCatsAtTop(CatEntity exclude, float s, HashSet<(IntPtr Hwnd, int TopBucket)>? reserved = null)
    {
        var wa = _tracker.GetTargetScreen().WorkingArea;
        float topCut = wa.Top + wa.Height * 0.24f;
        int n = 0;
        foreach (var o in _cats)
        {
            if (o == exclude) continue;
            float oy = o.State == CatAnimState.Climb ? o.ClimbTargetY : o.FootY;
            if (oy <= topCut || o.OnSnowInsideTop) n++;
        }
        if (reserved is not null)
        {
            foreach (var r in reserved)
            {
                if (r.TopBucket * MathF.Max(20f, 36f * s) <= topCut) n++;
            }
        }
        return n;
    }

    private bool TrySendToMiddleFloor(CatEntity c, float s, HashSet<(IntPtr Hwnd, int TopBucket)>? reserved = null)
    {
        var wa = _tracker.GetTargetScreen().WorkingArea;
        float midLo = wa.Top + wa.Height * 0.24f;
        float midHi = wa.Bottom - wa.Height * 0.20f;

        // 1. Always prefer a real visible unoccupied middle window or desktop icon first!
        var mids = _tracker.Ledges
            .Where(l => !l.IsTaskbar && l.Width >= (l.IsDesktopIcon ? 36 : 80) && l.Top >= midLo && l.Top <= midHi && MathF.Abs(l.Top - c.FootY) > 48f * s)
            .OrderBy(l => CountCatsOnLedge(l, c, s, reserved))
            .ThenBy(l => _rng.Next(3))
            .ToList();
        if (mids.Count > 0)
        {
            var pick = mids[0];
            reserved?.Add((pick.Hwnd, (int)MathF.Round(pick.Top / MathF.Max(20f, 36f * s))));
            float tx = pick.IsDesktopIcon
                ? (pick.Left + pick.Right) * 0.5f
                : PickPreferredX(pick.Left + 36f * s, Math.Max(pick.Left + 36f * s, pick.Right - 36f * s), c.Index % 2 == 0 ? 1 : -1);
            if (TryLaunchJumpToLedge(c, pick, tx, maxFlightSec: 2.5f))
                return true;
            c.AttachedHwnd = pick.Hwnd;
            c.OnSnowInsideTop = false;
            c.FreePinnedOnWindow = false;
            c.FreePinnedOnDesktop = false;
            c.AutoPlacedMiddleShelf = false;
            c.PendingAutoMiddleShelf = false;
            c.FootX = Math.Clamp(c.FootX, pick.Left + 28f * s, pick.Right - 28f * s);
            c.AttachedOffsetX = pick.Hwnd != IntPtr.Zero ? c.FootX - pick.Left : 0f;
            c.ClimbTargetY = pick.Top;
            c.IsGrounded = false;
            c.State = CatAnimState.Climb;
            c.StateTimer = 5.0f;
            return true;
        }

        // 2. No real middle windows open (e.g. maximized Chrome): place a cozy temporary middle-floor pastel shelf!
        if (!_settings.EnableMiniLadderAndSpots) return false;
        float[] bands = { 0.36f, 0.54f, 0.68f };
        float bestFrac = bands[c.Index % bands.Length];
        // Avoid matching another cat's middle shelf height!
        for (int attempt = 0; attempt < 3; attempt++)
        {
            float frac = bands[(c.Index + attempt) % bands.Length];
            float candY = wa.Top + wa.Height * frac;
            bool crowded = _cats.Any(o => o != c && MathF.Abs(o.FootY - candY) < 90f * s);
            if (!crowded) { bestFrac = frac; break; }
        }
        float sy = Math.Clamp(wa.Top + wa.Height * bestFrac, midLo + 24f * s, midHi);
        // Honor EdgePreferencePercent so temporary middle shelves hug the screen's outer edges!
        float shelfMinX = wa.Left + 96f * s;
        float shelfMaxX = wa.Right - 96f * s;
        int prefSide = (c.Index % 2 == 0) ? 1 : -1;
        float sx = PickPreferredX(shelfMinX, shelfMaxX, prefSide);
        sx = Math.Clamp(sx, shelfMinX, shelfMaxX);

        if (MathF.Abs(c.FootY - sy) < 60f * s) return false;

        // Climb/hop gracefully to the cozy middle shelf!
        c.AttachedHwnd = IntPtr.Zero;
        c.OnSnowInsideTop = false;
        c.OnDesktopIcon = false;
        c.FreePinnedOnWindow = false;
        c.FreePinnedOnDesktop = false;
        c.AutoPlacedMiddleShelf = true;
        c.PendingAutoMiddleShelf = true;
        c.DesktopShelfCenterX = sx;
        c.DesktopShelfY = sy;
        c.FootX = sx;
        c.ClimbTargetY = sy;
        c.IsGrounded = false;
        c.Vx = c.Vy = 0f;
        if (sy > c.FootY)
        {
            // Heading down to middle shelf: gentle drop/fall landing on shelf
            c.State = CatAnimState.Fall;
            c.StateTimer = 4.0f;
        }
        else
        {
            c.State = CatAnimState.Climb;
            c.StateTimer = 5.0f;
        }
        return true;
    }

    private bool TriggerTopBottomSwitch(CatEntity c, float s, HashSet<(IntPtr Hwnd, int TopBucket)>? reserved = null)
    {
        var tb = _tracker.GetPrimaryTaskbar();
        var wa = _tracker.GetTargetScreen().WorkingArea;
        bool isHighUp = c.FootY < wa.Top + wa.Height * 0.28f;
        bool isMiddle = !isHighUp && c.FootY < tb.Top - 130f * s;

        c.WalkingToSnow = false;
        c.CarriedSnow = 0f;
        c.OnDesktopIcon = false;
        c.FreePinnedOnWindow = false;
        c.FreePinnedOnDesktop = false;
        c.AutoPlacedMiddleShelf = false;
        c.PendingAutoMiddleShelf = false;
        c.AttachedOffsetY = 0f;
        EndSocial(c);

        if (isHighUp)
        {
            // From TOP -> 55% chance stop on a MIDDLE floor, 45% go down to taskbar!
            if (_rng.NextDouble() < 0.55 && TrySendToMiddleFloor(c, s, reserved))
                return true;

            var lowers = _tracker.Ledges
                .Where(l => l.Top > c.FootY + 70f * s && l.Width >= (l.IsDesktopIcon ? 36 : 72))
                .OrderBy(l => CountCatsOnLedge(l, c, s, reserved))
                .ThenBy(l => l.IsTaskbar ? 1 : 0)
                .ToList();
            var target = lowers.Count > 0 ? lowers[0] : tb;
            float tx = target.IsTaskbar
                ? PickPreferredX(target.Left + 48f * s, target.Right - 48f * s, c.Index % 2 == 0 ? 1 : -1)
                : PickPreferredX(target.Left + 28f * s, Math.Max(target.Left + 28f * s, target.Right - 28f * s));
            reserved?.Add((target.Hwnd, (int)MathF.Round(target.Top / MathF.Max(20f, 36f * s))));

            c.OnSnowInsideTop = false;
            c.AttachedHwnd = IntPtr.Zero;
            if (TryLaunchJumpToLedge(c, target, tx, maxFlightSec: 2.6f))
                return true;
            c.FootX = tx;
            c.Vy = 0f; c.Vx = 0f;
            c.IsGrounded = false;
            c.State = CatAnimState.Fall;
            return true;
        }
        else if (isMiddle)
        {
            // From MIDDLE -> go to TOP only if nobody else is up there; otherwise relax DOWN to taskbar!
            if (CountCatsAtTop(c, s, reserved) == 0 && _rng.NextDouble() < 0.45)
            {
                var topPick = _tracker.Ledges
                    .Where(l => !l.IsTaskbar && !l.IsDesktopIcon && l.Width >= 80 && l.Top < wa.Top + wa.Height * 0.24f)
                    .OrderBy(l => CountCatsOnLedge(l, c, s, reserved))
                    .FirstOrDefault();
                if (topPick.Width > 0)
                {
                    reserved?.Add((topPick.Hwnd, (int)MathF.Round(topPick.Top / MathF.Max(20f, 36f * s))));
                    c.FootX = Math.Clamp(c.FootX, topPick.Left + 36f * s, topPick.Right - 36f * s);
                    c.AttachedHwnd = topPick.Hwnd;
                    c.OnSnowInsideTop = topPick.IsInsideTop;
                    c.AttachedOffsetX = topPick.Hwnd != IntPtr.Zero ? c.FootX - topPick.Left : 0;
                    c.ClimbTargetY = topPick.Top;
                    c.IsGrounded = false;
                    c.State = CatAnimState.Climb;
                    c.StateTimer = 6.0f;
                    return true;
                }
            }
            float txb = PickPreferredX(tb.Left + 48f * s, tb.Right - 48f * s, c.Index % 2 == 0 ? 1 : -1);
            c.AttachedHwnd = IntPtr.Zero;
            if (TryLaunchJumpToLedge(c, tb, txb, maxFlightSec: 2.5f))
                return true;
            c.Vy = 0f; c.Vx = 0f;
            c.IsGrounded = false;
            c.State = CatAnimState.Fall;
            return true;
        }
        else
        {
            // From TASKBAR -> strongly prefer MIDDLE floors (real windows or cozy middle shelf)!
            // Only send a cat to the very TOP if NO cat is already up there (~35% chance)!
            int topCats = CountCatsAtTop(c, s, reserved);
            if (topCats >= 1 || _rng.NextDouble() < 0.65)
            {
                if (TrySendToMiddleFloor(c, s, reserved))
                    return true;
            }

            var uppers = _tracker.Ledges
                .Where(l => !l.IsTaskbar && l.Width >= (l.IsDesktopIcon ? 36 : 80) && l.Top < c.FootY - 60f * s)
                .OrderBy(l => CountCatsOnLedge(l, c, s, reserved))
                .ThenBy(l => l.IsInsideTop ? 1 : 0) // prefer middle/floating windows over the very top!
                .ThenBy(l => _rng.Next(4))
                .ToList();
            if (uppers.Count == 0) return false;

            var pick = uppers[0];
            reserved?.Add((pick.Hwnd, (int)MathF.Round(pick.Top / MathF.Max(20f, 36f * s))));
            float tx = pick.IsDesktopIcon
                ? (pick.Left + pick.Right) * 0.5f
                : PickPreferredX(pick.Left + 36f * s, Math.Max(pick.Left + 36f * s, pick.Right - 36f * s), c.Index % 2 == 0 ? 1 : -1);

            if (!pick.IsInsideTop && MathF.Abs(pick.Top - c.FootY) < 420f * s && MathF.Abs(tx - c.FootX) < 520f * s && TryLaunchJumpToLedge(c, pick, tx, maxFlightSec: 2.4f))
                return true;

            c.FootX = Math.Clamp(c.FootX, pick.Left + 36f * s, pick.Right - 36f * s);
            c.AttachedHwnd = pick.Hwnd;
            c.OnSnowInsideTop = pick.IsInsideTop;
            c.AttachedOffsetX = pick.Hwnd != IntPtr.Zero ? c.FootX - pick.Left : 0;
            c.ClimbTargetY = pick.Top;
            c.IsGrounded = false;
            c.State = CatAnimState.Climb;
            c.StateTimer = 6.0f;
            return true;
        }
    }

    public void ApplySettings()
    {
        _settings.Normalize();
        _snow.ActiveSeason = _settings.Season;
        foreach (var c in _cats)
            c.LevelSwitchTimer = Math.Min(c.LevelSwitchTimer, _settings.SwitchIntervalMaxSec);
        _audio.Pack = _settings.SoundPack;
        _tracker.Refresh(_settings.JumpOnWindows, _dpiScale, InsideTopOffsetPx, _settings.JumpOnDesktopIcons);
        SyncEntitiesFromSettings(initialPlacement: false);
        ApplyVisibility();
    }

    public void ApplyScaleRefresh()
    {
        ApplySettings();
        // Refresh ears/top clearance immediately if cat is perched on an inside-top tab bar!
        float topOff = InsideTopOffsetPx;
        foreach (var c in _cats)
        {
            if (c.IsGrounded && c.AttachedHwnd != IntPtr.Zero && c.OnSnowInsideTop && _tracker.TryGetWindowTopBounds(c.AttachedHwnd, out var wr))
                c.FootY = wr.Top + topOff;
        }
        if (_trackedSnow is SnowWindowInfo sw && _snowWin is not null)
        {
            _snow.ConfigureForWindow(sw, _dpiScale, resetForNewWindow: false, insideTopOffsetPx: topOff);
            if (_snowWin.Width != _snow.OverlayWidthPx || _snowWin.Height != _snow.OverlayHeightPx)
                _snowWin.Resize(_snow.OverlayWidthPx, _snow.OverlayHeightPx);
        }
    }

    public void AdjustScale(float deltaPercent) => SetScale(MyScalePercent + deltaPercent);

    public void SetScale(float percent)
    {
        _settings.SetScaleForMonitor(_targetDeviceName, percent, _isPrimaryMonitor);
        _settings.Save();
        ApplyScaleRefresh();
    }

    public void ResetPropsToNiceSpots()
    {
        GetMyPropList().Clear();
        _tracker.Refresh(_settings.JumpOnWindows, _dpiScale, InsideTopOffsetPx, _settings.JumpOnDesktopIcons);
        var tb = _tracker.GetPrimaryTaskbar();
        var fgWin = _tracker.GetForegroundVisibleLedge();
        float s = _dpiScale;

        if (fgWin is WalkableLedge w && _tracker.GetTargetScreen().Bounds.Contains((w.Left + w.Right) / 2, w.Top + 10))
        {
            PlacePropOnLedge(PropKind.Cactus, w, w.Left + 52f * s);
            PlacePropOnLedge(PropKind.CoffeeCup, w, w.Right - 64f * s);
        }
        else
        {
            // Default cleanly to the always-visible Windows 11 taskbar (never an occluded background window!).
            PlacePropOnLedge(PropKind.Cactus, tb, tb.Right - 250f * s);
            PlacePropOnLedge(PropKind.CoffeeCup, tb, tb.Right - 175f * s);
        }
        PlacePropOnLedge(PropKind.YarnBall, tb, tb.Right - 360f * s);
        PlacePropOnLedge(PropKind.FoodBowl, tb, tb.Right - 430f * s);
        PlacePropOnLedge(PropKind.MonsteraPlant, tb, tb.Left + 90f * s);
        PlacePropOnLedge(PropKind.DeskLamp, tb, tb.Left + 170f * s);
        SavePropPlacements();
    }

    public void SummonAllCats()
    {
        GetCursorPos(out var pt);
        var scr = _tracker.GetTargetScreen();
        var tb = _tracker.GetPrimaryTaskbar();
        bool cursorOnMe = scr.Bounds.Contains(pt.X, pt.Y);
        float baseX = cursorOnMe ? pt.X : (tb.Left + tb.Right) * 0.5f;
        float baseY = cursorOnMe ? Math.Min(pt.Y - 40f * _dpiScale, tb.Top - 90f * _dpiScale) : tb.Top - 180f * _dpiScale;
        for (int i = 0; i < _cats.Count; i++)
        {
            var c = _cats[i];
            c.AttachedHwnd = IntPtr.Zero;
            c.OnSnowInsideTop = false;
            c.FreePinnedOnWindow = false;
            c.FreePinnedOnDesktop = false;
            c.AutoPlacedMiddleShelf = false;
            c.PendingAutoMiddleShelf = false;
            c.OnDesktopIcon = false;
            c.AttachedOffsetY = 0f;
            c.CarriedSnow = 0f;
            c.WalkingToSnow = false;
            c.FootX = Math.Clamp(baseX + (i - (_cats.Count - 1) * 0.5f) * 68f * _dpiScale, tb.Left + 40, tb.Right - 40);
            c.FootY = Math.Clamp(baseY, scr.WorkingArea.Top + 90f * _dpiScale, tb.Top - 40f * _dpiScale);
            c.Vx = 0;
            c.Vy = -140f;
            c.IsGrounded = false;
            c.State = CatAnimState.Fall;
            SpawnParticles(c, 3, 4);
        }
        if (_settings.SoundEnabled) _audio.PlayMeow(_settings.SoundVolumePercent, 1.05f);
    }

    public void PetAllCats()
    {
        foreach (var c in _cats) TriggerPet(c);
    }

    public void JumpAllCats()
    {
        foreach (var c in _cats)
        {
            if (c.State == CatAnimState.Grabbed) continue;
            c.AttachedHwnd = IntPtr.Zero;
            c.OnSnowInsideTop = false;
            c.FreePinnedOnWindow = false;
            c.FreePinnedOnDesktop = false;
            c.AutoPlacedMiddleShelf = false;
            c.PendingAutoMiddleShelf = false;
            c.OnDesktopIcon = false;
            c.AttachedOffsetY = 0f;
            c.CarriedSnow = 0f;
            c.WalkingToSnow = false;
            c.IsGrounded = false;
            c.Vy = -480f * _dpiScale;
            c.Vx = c.Facing * 90f * _dpiScale;
            c.SquashX = 0.84f;
            c.SquashY = 1.20f;
            c.State = CatAnimState.Jump;
            c.StateTimer = 1.2f;
        }
    }

    public void ToggleSleepAllCats()
    {
        bool anyAwake = _cats.Any(c => c.State is not (CatAnimState.Sleep or CatAnimState.Loaf));
        foreach (var c in _cats)
        {
            c.State = anyAwake ? CatAnimState.Sleep : CatAnimState.Idle;
            c.StateTimer = anyAwake ? 12f : 2f;
        }
    }

    public void ThrowYarnBall()
    {
        if (!_settings.EnableYarn)
        {
            _settings.EnableYarn = true;
            _settings.Save();
            SyncEntitiesFromSettings(initialPlacement: false);
        }
        if (_props.TryGetValue(PropKind.YarnBall, out var yarn))
        {
            var tb = _tracker.GetPrimaryTaskbar();
            yarn.AttachedHwnd = IntPtr.Zero;
            yarn.IsGrounded = false;
            yarn.FootX = (tb.Left + tb.Right) * 0.5f;
            yarn.FootY = tb.Top - 220f * _dpiScale;
            yarn.Vx = (_rng.Next(2) == 0 ? -1 : 1) * (240f + (float)_rng.NextDouble() * 140f) * _dpiScale;
            yarn.Vy = -260f * _dpiScale;
            if (_settings.SoundEnabled) _audio.PlayBoop(_settings.SoundVolumePercent);
        }
    }

    public void TestMeow()
    {
        _audio.Pack = _settings.SoundPack;
        _audio.PlayTestCycle(_settings.SoundVolumePercent);
    }

    public void TriggerCatsPlay()
    {
        if (_settings.ActiveCatCount < 2)
        {
            _settings.ActiveCatCount = 2;
            _settings.CatsPlayTogether = true;
            _settings.Save();
            ApplySettings();
        }
        else if (!_settings.CatsPlayTogether)
        {
            _settings.CatsPlayTogether = true;
            _settings.Save();
        }
        if (_cats.Count < 2) return;
        var a = _cats[0];
        var b = _cats[1];
        // Bring both onto the same ledge right near each other and launch a playful chase!
        b.AttachedHwnd = a.AttachedHwnd;
        b.OnSnowInsideTop = a.OnSnowInsideTop;
        b.FreePinnedOnWindow = a.FreePinnedOnWindow;
        b.FreePinnedOnDesktop = false;
        b.AttachedOffsetY = a.AttachedOffsetY;
        b.OnDesktopIcon = false;
        b.FootY = a.FootY;
        var tb = _tracker.GetPrimaryTaskbar();
        float offset = a.FootX > (tb.Left + tb.Right) * 0.5f ? -140f * _dpiScale : 140f * _dpiScale;
        b.FootX = Math.Clamp(a.FootX + offset, tb.Left + 24f * _dpiScale, tb.Right - 24f * _dpiScale);
        b.AttachedOffsetX = a.AttachedOffsetX + (b.FootX - a.FootX);
        b.IsGrounded = true;
        b.Vx = b.Vy = 0f;
        StartPlayChase(a, b);
    }

    private void StartPlayChase(CatEntity chaser, CatEntity runner)
    {
        chaser.PlayPartnerIdx = runner.Index;
        chaser.SocialRole = 1; // chaser
        chaser.SocialTimer = 3.2f + (float)_rng.NextDouble() * 2.0f;
        chaser.SocialCooldown = 7.5f + (float)_rng.NextDouble() * 4.5f;
        chaser.WalkingToSnow = false;
        chaser.CarriedSnow = 0f;
        chaser.State = CatAnimState.Chase;

        runner.PlayPartnerIdx = chaser.Index;
        runner.SocialRole = 2; // runner
        runner.SocialTimer = chaser.SocialTimer;
        runner.SocialCooldown = chaser.SocialCooldown;
        runner.WalkingToSnow = false;
        runner.CarriedSnow = 0f;
        runner.State = CatAnimState.Walk;

        // Cute playful pounce hop on the chaser!
        chaser.SquashX = 0.88f;
        chaser.SquashY = 1.15f;
        SpawnParticles(chaser, 3, 2);
        runner.Particles.Add(new CatVisualParticle { Kind = 4, X = runner.Facing * 8f, Y = -56f, Vx = 0f, Vy = -14f, Age = 0f, MaxAge = 0.65f, Size = 8.5f });
        if (_settings.SoundEnabled) _audio.PlayBoop(_settings.SoundVolumePercent);
    }

    private void StartPlayBoop(CatEntity a, CatEntity b)
    {
        a.Facing = b.FootX >= a.FootX ? 1 : -1;
        b.Facing = -a.Facing;
        a.PlayPartnerIdx = b.Index;
        b.PlayPartnerIdx = a.Index;
        a.SocialRole = b.SocialRole = 3; // playful paw-boop & nuzzle!
        a.SocialTimer = b.SocialTimer = 1.9f;
        a.SocialCooldown = b.SocialCooldown = 7.0f + (float)_rng.NextDouble() * 5.0f;
        a.State = b.State = CatAnimState.Petted;
        a.StateTimer = b.StateTimer = 1.9f;
        a.SquashX = b.SquashX = 1.14f;
        a.SquashY = b.SquashY = 0.88f;
        SpawnParticles(a, 0, 2);
        SpawnParticles(b, 3, 2);
        if (_settings.SoundEnabled) _audio.PlayPurr(_settings.SoundVolumePercent);
    }

    private void EndSocial(CatEntity c)
    {
        c.SocialRole = 0;
        c.PlayPartnerIdx = -1;
        c.SocialTimer = 0f;
    }

    private void CheckCatSocialInteractions()
    {
        if (!_settings.CatsPlayTogether || _cats.Count < 2) return;
        float s = _dpiScale;

        for (int i = 0; i < _cats.Count; i++)
        {
            var a = _cats[i];
            if (!a.IsGrounded || a.SocialCooldown > 0f || a.SocialRole != 0) continue;
            if (a.State is CatAnimState.Grabbed or CatAnimState.Sleep or CatAnimState.Loaf or CatAnimState.Climb or CatAnimState.Panic or CatAnimState.PushSnow) continue;

            for (int j = i + 1; j < _cats.Count; j++)
            {
                var b = _cats[j];
                if (!b.IsGrounded || b.SocialCooldown > 0f || b.SocialRole != 0) continue;
                if (b.State is CatAnimState.Grabbed or CatAnimState.Climb or CatAnimState.Panic or CatAnimState.PushSnow) continue;
                if (MathF.Abs(a.FootY - b.FootY) > 24f * s) continue;

                float dist = MathF.Abs(a.FootX - b.FootX);

                // If partner is napping/loafing, cuddle up gently beside them!
                if (b.State is CatAnimState.Sleep or CatAnimState.Loaf && dist < 58f * s)
                {
                    a.Facing = -b.Facing;
                    a.State = CatAnimState.Loaf;
                    a.StateTimer = 4.5f;
                    a.SocialCooldown = 14f;
                    b.SocialCooldown = 14f;
                    SpawnParticles(a, 0, 2);
                    return;
                }

                // Face-to-face friendly paw-boop / nuzzle!
                if (dist < 62f * s && _rng.NextDouble() < 0.08)
                {
                    StartPlayBoop(a, b);
                    return;
                }

                // Playful tag / chase across the taskbar or window ledge!
                if (dist is >= 62f and <= 360f && _rng.NextDouble() < 0.03)
                {
                    if (_rng.Next(2) == 0) StartPlayChase(a, b);
                    else StartPlayChase(b, a);
                    return;
                }
            }
        }
    }

    public void JumpToNearestIcon()
    {
        _audio.Pack = _settings.SoundPack;
        _tracker.Refresh(_settings.JumpOnWindows, _dpiScale, InsideTopOffsetPx, _settings.JumpOnDesktopIcons);
        var icons = _tracker.Ledges.Where(l => l.IsDesktopIcon).ToList();
        if (icons.Count == 0)
        {
            JumpAllCats();
            return;
        }
        foreach (var c in _cats)
        {
            if (c.State == CatAnimState.Grabbed) continue;
            var best = icons.OrderBy(ic => MathF.Abs((ic.Left + ic.Right) * 0.5f - c.FootX) + MathF.Abs(ic.Top - c.FootY)).First();
            float tx = (best.Left + best.Right) * 0.5f;
            if (!TryLaunchJumpToLedge(c, best, tx))
            {
                c.FootX = tx;
                c.FootY = best.Top;
                c.IsGrounded = true;
                c.AttachedHwnd = IntPtr.Zero;
                c.OnSnowInsideTop = false;
                c.FreePinnedOnWindow = false;
                c.FreePinnedOnDesktop = false;
                c.OnDesktopIcon = true;
                c.DesktopIconLedge = best;
                c.State = CatAnimState.Sit;
                c.StateTimer = 1.6f;
                SpawnParticles(c, 3, 3);
            }
            if (_settings.SoundEnabled) _audio.PlayBoop(_settings.SoundVolumePercent);
        }
    }

    public void ClearSnow()
    {
        _snow.ClearSnow();
        foreach (var c in _cats)
        {
            c.CarriedSnow = 0f;
            c.WalkingToSnow = false;
            if (c.State == CatAnimState.PushSnow)
            {
                c.State = CatAnimState.Idle;
                c.StateTimer = 0.6f;
            }
        }
        if (_snowWin is not null && _trackedSnow is SnowWindowInfo sw)
        {
            int ox = (int)MathF.Round(sw.Left + _snow.WinLeftOffsetPx);
            int oy = (int)MathF.Round(sw.Top + _snow.SurfaceYOffsetPx);
            _snowWin.PresentRawBgra(ox, oy, 255, _snow.RenderBgra);
        }
    }

    public void TriggerSnowBurstOnAll()
    {
        if (_trackedSnow is not SnowWindowInfo sw) return;
        foreach (var c in _cats)
        {
            SpawnParticles(c, 3, 4);
            _snow.TriggerSnowBurstAtScreen(c.FootX, c.FootY, sw.Left, sw.Top, 12);
        }
    }

    /// <summary>
    /// Event-driven WinEventHook handler (ported from SnowCat): snaps attached cats,
    /// props, and the frosted snowbank overlay instantaneously while dragging windows,
    /// and triggers a cute panic flee reaction if the user narrows a window onto a cat!
    /// </summary>
    private void OnWinEvent(IntPtr hHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint threadId, uint timeMs)
    {
        if (_disposed || _settings.Paused || _settings.Hidden || _hiddenByFullscreen) return;
        if (eventType != EVENT_OBJECT_LOCATIONCHANGE || idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero) return;

        bool tracksSnow = _trackedSnow is SnowWindowInfo ts && ts.Hwnd == hwnd;
        bool tracksCat = _cats.Any(c => c.IsGrounded && c.AttachedHwnd == hwnd);
        bool tracksProp = _props.Values.Any(p => p.IsGrounded && !p.FreePinned && p.AttachedHwnd == hwnd);
        if (!tracksSnow && !tracksCat && !tracksProp) return;

        if (!_tracker.TryGetWindowTopBounds(hwnd, out var wr)) return;

        int? fleeDir = null;
        int leftDelta = 0;
        if (_prevWindowGeoms.TryGetValue(hwnd, out var prev) && wr.Width + 3 < prev.Width)
        {
            bool leftMovedIn = wr.Left > prev.Left + 2;
            bool rightMovedIn = wr.Right < prev.Right - 2;
            if (leftMovedIn && !rightMovedIn) { leftDelta = wr.Left - prev.Left; fleeDir = 1; }
            else if (rightMovedIn) { fleeDir = -1; }
        }
        _prevWindowGeoms[hwnd] = wr;

        if (tracksSnow && _trackedSnow is SnowWindowInfo oldSw && _snowWin is not null)
        {
            int monTop = Screen.FromRectangle(wr).Bounds.Top;
            bool insideTop = SnowWindowEngine.ComputeInsideTop(new SnowWindowInfo(hwnd, wr.Left, wr.Top, wr.Width, wr.Height, monTop, oldSw.IsMaximized, oldSw.IsFullscreen), _dpiScale);
            var updated = oldSw with { Left = wr.Left, Top = wr.Top, Width = wr.Width, Height = wr.Height, MonitorTop = monTop, IsMaximized = oldSw.IsMaximized };
            _trackedSnow = updated;
            _snow.ConfigureForWindow(updated, _dpiScale, resetForNewWindow: false, insideTopOffsetPx: InsideTopOffsetPx);
            if (_snowWin.Width != _snow.OverlayWidthPx || _snowWin.Height != _snow.OverlayHeightPx)
                _snowWin.Resize(_snow.OverlayWidthPx, _snow.OverlayHeightPx);
            int ox = (int)MathF.Round(wr.Left + _snow.WinLeftOffsetPx);
            int oy = (int)MathF.Round(wr.Top + (insideTop ? 0f : _snow.SurfaceYOffsetPx));
            _snowWin.SetPositionOnly(ox, oy);
            _snowWin.PlaceAbove(hwnd);
        }

        float topOffNow = InsideTopOffsetPx;
        foreach (var c in _cats)
        {
            if (c.IsGrounded && c.AttachedHwnd == hwnd && c.State != CatAnimState.Grabbed)
            {
                if (leftDelta != 0) c.AttachedOffsetX = MathF.Max(14f, c.AttachedOffsetX - leftDelta);
                bool insideTopNow = _tracker.TryGetSnowWindowByHwnd(hwnd, out var curSw) && SnowWindowEngine.ComputeInsideTop(curSw, _dpiScale);
                if (!c.FreePinnedOnWindow)
                {
                    c.OnSnowInsideTop = insideTopNow;
                    c.FootY = wr.Top + (insideTopNow ? topOffNow : 0f);
                }
                else
                {
                    c.FootY = Math.Clamp(wr.Top + c.AttachedOffsetY, wr.Top + topOffNow, wr.Bottom - 16f);
                }
                c.FootX = Math.Clamp(wr.Left + 10 + c.AttachedOffsetX, wr.Left + 18f, wr.Right - 18f);
                int ax = c.Window.Width / 2, ay = (int)(c.Window.Height * 0.78f);
                c.Window.SetPositionOnly((int)MathF.Round(c.FootX - ax), (int)MathF.Round(c.FootY - ay));
                if (fleeDir is int fd) TriggerPanic(c, fd);
            }
        }
        foreach (var p in _props.Values)
        {
            if (p.IsGrounded && !p.FreePinned && p.AttachedHwnd == hwnd && !p.Window.IsDragging)
            {
                p.FootX = wr.Left + 10 + p.AttachedOffsetX;
                p.FootY = wr.Top;
                int ax = p.Window.Width / 2, ay = (int)(p.Window.Height * 0.80f);
                p.Window.SetPositionOnly((int)MathF.Round(p.FootX - ax), (int)MathF.Round(p.FootY - ay));
            }
        }
    }

    private void TriggerPanic(CatEntity c, int fleeDir)
    {
        if (c.State is CatAnimState.Grabbed or CatAnimState.Climb) return;
        bool already = c.State == CatAnimState.Panic;
        c.Facing = fleeDir >= 0 ? 1 : -1;
        c.CarriedSnow = 0f;
        c.WalkingToSnow = false;
        c.State = CatAnimState.Panic;
        c.StateTimer = 0.75f + (float)_rng.NextDouble() * 0.25f;
        if (!already)
        {
            c.Particles.Add(new CatVisualParticle
            {
                Kind = 4, // coral-red '!' badge
                X = c.Facing * 10f, Y = -58f, Vx = 0f, Vy = -16f,
                Age = 0f, MaxAge = 0.82f, Size = 10f
            });
            if (_settings.SoundEnabled) _audio.PlayStartle(_settings.SoundVolumePercent);
        }
    }

    private void SyncEntitiesFromSettings(bool initialPlacement)
    {
        float es = EffectiveScale;
        int catW = Math.Clamp((int)(208 * es), 96, 400);
        int catH = Math.Clamp((int)(192 * es), 96, 380);
        _snow.ActiveSeason = _settings.Season;

        var tb = _tracker.GetPrimaryTaskbar();
        while (_cats.Count > _settings.ActiveCatCount)
        {
            int last = _cats.Count - 1;
            _cats[last].Dispose();
            _cats.RemoveAt(last);
        }
        while (_cats.Count < _settings.ActiveCatCount)
        {
            int idx = _cats.Count;
            var c = new CatEntity(idx, catW, catH, _monitorTag)
            {
                FootX = tb.Right - (165f + idx * 105f) * _dpiScale,
                FootY = tb.Top,
                IsGrounded = true,
                Facing = idx % 2 == 0 ? -1 : 1,
                State = idx == 0 ? CatAnimState.Walk : CatAnimState.Sit,
                StateTimer = 2.5f + idx * 1.1f,
                WalkSpeedBase = (68f + idx * 8f) * _dpiScale,
                BlinkTimer = 1.8f + (float)_rng.NextDouble() * 3.0f,
                LevelSwitchTimer = NextLevelSwitchDelay() * (0.65f + idx * 0.25f)
            };
            WireCatMouse(c);
            _cats.Add(c);
        }
        foreach (var c in _cats)
            c.Window.Resize(catW, catH);

        // Restore user-placed mini floating shelves on startup!
        if (initialPlacement && _settings.MonitorShelves is not null)
        {
            string shelfKey = GetShelfMonitorKey();
            var savedShelves = _settings.MonitorShelves
                .FirstOrDefault(kv => string.Equals(kv.Key, shelfKey, StringComparison.OrdinalIgnoreCase)).Value;
            if (savedShelves is not null && savedShelves.Count > 0)
            {
                var scr = _tracker.GetTargetScreen();
                foreach (var sh in savedShelves)
                {
                    if (sh.CatIndex < 0 || sh.CatIndex >= _cats.Count) continue;
                    var c = _cats[sh.CatIndex];
                    c.AttachedHwnd = IntPtr.Zero;
                    c.OnSnowInsideTop = false;
                    c.FreePinnedOnWindow = false;
                    c.FreePinnedOnDesktop = true;
                    c.AutoPlacedMiddleShelf = false;
                    c.PendingAutoMiddleShelf = false;
                    c.OnDesktopIcon = false;
                    c.DesktopShelfCenterX = Math.Clamp(sh.CenterX, scr.Bounds.Left + 80f, scr.Bounds.Right - 80f);
                    c.DesktopShelfY = Math.Clamp(sh.Y, scr.WorkingArea.Top + 72f * _dpiScale, scr.WorkingArea.Bottom - 56f * _dpiScale);
                    c.FootX = c.DesktopShelfCenterX;
                    c.FootY = c.DesktopShelfY;
                    c.Vx = c.Vy = 0f;
                    c.IsGrounded = true;
                    c.State = CatAnimState.Sit;
                    c.StateTimer = 1.6f;
                }
            }
        }

        // Props (independent per monitor!)
        var propList = GetMyPropList();
        var monBounds = _tracker.GetTargetScreen().Bounds;
        int propW = Math.Clamp((int)(120 * _dpiScale * Math.Clamp(MyScalePercent / 100f, 0.85f, 1.4f)), 72, 220);
        int propH = propW;
        foreach (PropKind kind in Enum.GetValues<PropKind>())
        {
            bool want = _settings.IsPropEnabled(kind);
            if (!want && _props.TryGetValue(kind, out var rem))
            {
                rem.Dispose();
                _props.Remove(kind);
            }
            else if (want)
            {
                if (!_props.TryGetValue(kind, out var ent))
                {
                    ent = new PropEntity(kind, propW, propH, _monitorTag);
                    WirePropMouse(ent);
                    _props[kind] = ent;

                    var saved = propList.FirstOrDefault(p => p.Kind == kind && p.Initialized);
                    if (saved is not null)
                    {
                        ent.FootX = Math.Clamp(saved.ScreenX, tb.Left + 30, tb.Right - 30);
                        ent.FootY = Math.Clamp(saved.ScreenY, monBounds.Top + 60, tb.Top);
                        if (saved.FreePinned && kind != PropKind.YarnBall && !_settings.PropGravity)
                        {
                            ent.FreePinned = true;
                            ent.IsGrounded = true;
                            ent.AttachedHwnd = IntPtr.Zero;
                        }
                        else
                        {
                            ent.IsGrounded = false;
                        }
                    }
                    else
                    {
                        PlaceDefaultProp(ent, tb);
                    }
                }
                else
                {
                    ent.Window.Resize(propW, propH);
                }
            }
        }

        // Snow / seasonal overlay (non-topmost click-through window placed directly above tracked active window!)
        if (SeasonEffectActive)
        {
            if (_snowWin is null)
                _snowWin = new LayeredSpriteWindow($"PatiDeskSnow_{_monitorTag}", 480, 125, clickThrough: true, topmost: false);
        }
        else if (_snowWin is not null)
        {
            _snow.Detach();
            _trackedSnow = null;
            _snowWin.Dispose();
            _snowWin = null;
        }

        // Laser pointer sprite
        if (_settings.BehaviorMode == CatBehaviorMode.LaserToy)
        {
            if (_laserWin is null)
            {
                int lsz = Math.Clamp((int)(48 * _dpiScale), 32, 96);
                _laserWin = new LayeredSpriteWindow($"PatiDeskLaser_{_monitorTag}", lsz, lsz, clickThrough: true);
                _laserX = _laserTargetX = (tb.Left + tb.Right) * 0.5f;
                _laserY = _laserTargetY = tb.Top - 20f * _dpiScale;
            }
        }
        else if (_laserWin is not null)
        {
            _laserWin.Dispose();
            _laserWin = null;
        }
    }

    private void PlaceDefaultProp(PropEntity p, WalkableLedge tb)
    {
        float s = _dpiScale;
        var fgWin = _tracker.GetForegroundVisibleLedge();
        switch (p.Kind)
        {
            case PropKind.Cactus:
                if (fgWin is WalkableLedge w1) PlacePropOnLedge(p.Kind, w1, w1.Left + 56f * s);
                else PlacePropOnLedge(p.Kind, tb, tb.Right - 250f * s);
                break;
            case PropKind.CoffeeCup:
                if (fgWin is WalkableLedge w2) PlacePropOnLedge(p.Kind, w2, w2.Right - 64f * s);
                else PlacePropOnLedge(p.Kind, tb, tb.Right - 175f * s);
                break;
            case PropKind.YarnBall:
                PlacePropOnLedge(p.Kind, tb, tb.Right - 360f * s);
                break;
            case PropKind.FoodBowl:
                PlacePropOnLedge(p.Kind, tb, tb.Right - 430f * s);
                break;
            case PropKind.MonsteraPlant:
                PlacePropOnLedge(p.Kind, tb, tb.Left + 92f * s);
                break;
            case PropKind.DeskLamp:
                PlacePropOnLedge(p.Kind, tb, tb.Left + 172f * s);
                break;
        }
    }

    private void PlacePropOnLedge(PropKind kind, WalkableLedge l, float x)
    {
        if (!_props.TryGetValue(kind, out var ent)) return;
        ent.FootX = Math.Clamp(x, l.Left + 16, l.Right - 16);
        ent.FootY = l.Top;
        ent.Vx = ent.Vy = 0;
        ent.IsGrounded = true;
        ent.FreePinned = false;
        ent.AttachedHwnd = l.Hwnd;
        ent.AttachedOffsetX = l.Hwnd != IntPtr.Zero ? ent.FootX - l.Left : 0;
    }

    private void WireCatMouse(CatEntity c)
    {
        c.Window.OnMouseDown = pt =>
        {
            c.DragStartX = pt.X; c.DragStartY = pt.Y;
            c.LastDragX = pt.X; c.LastDragY = pt.Y;
            c.DragVelX = c.DragVelY = 0;
            c.DragMoved = false;
            c.GrabOffsetX = c.FootX - pt.X;
            c.GrabOffsetY = c.FootY - pt.Y;
        };
        c.Window.OnMouseMove = pt =>
        {
            float moved = MathF.Abs(pt.X - c.DragStartX) + MathF.Abs(pt.Y - c.DragStartY);
            if (!c.DragMoved && moved > 10f * _dpiScale)
            {
                c.DragMoved = true;
                c.AttachedHwnd = IntPtr.Zero;
                c.OnSnowInsideTop = false;
                c.FreePinnedOnWindow = false;
                c.FreePinnedOnDesktop = false;
                c.OnDesktopIcon = false;
                c.AttachedOffsetY = 0f;
                c.CarriedSnow = 0f;
                c.WalkingToSnow = false;
                c.IsGrounded = false;
                c.State = CatAnimState.Grabbed;
                if (_settings.SoundEnabled) _audio.PlayMeow(_settings.SoundVolumePercent, 1.18f);
            }
            if (c.DragMoved)
            {
                var scrB = _tracker.GetTargetScreen().Bounds;
                c.DragVelX = c.DragVelX * 0.45f + (pt.X - c.LastDragX) * 0.55f;
                c.DragVelY = c.DragVelY * 0.45f + (pt.Y - c.LastDragY) * 0.55f;
                c.FootX = Math.Clamp(pt.X + c.GrabOffsetX, scrB.Left + 24f, scrB.Right - 24f);
                c.FootY = Math.Clamp(pt.Y + c.GrabOffsetY, scrB.Top + 48f, scrB.Bottom - 8f);
                c.LastDragX = pt.X;
                c.LastDragY = pt.Y;
                RequestTickPost();
            }
        };
        c.Window.OnMouseUp = pt =>
        {
            if (!c.DragMoved)
            {
                TriggerPet(c);
            }
            else
            {
                c.DragMoved = false;
                c.GrabTiltDeg = 0;

                // Snap onto a nearby visible Windows 11 desktop icon if dropped over the desktop!
                if (_settings.JumpOnDesktopIcons && MathF.Abs(c.DragVelY) < 24f)
                {
                    var nearIcon = _tracker.Ledges
                        .Where(l => l.IsDesktopIcon && c.FootX >= l.Left - 24f && c.FootX <= l.Right + 24f && MathF.Abs(c.FootY - l.Top) <= 58f * _dpiScale)
                        .OrderBy(l => MathF.Abs(c.FootY - l.Top))
                        .FirstOrDefault();
                    if (nearIcon.IsDesktopIcon)
                    {
                        c.AttachedHwnd = IntPtr.Zero;
                        c.OnSnowInsideTop = false;
                        c.FreePinnedOnWindow = false;
                        c.FreePinnedOnDesktop = false;
                        c.OnDesktopIcon = true;
                        c.DesktopIconLedge = nearIcon;
                        c.FootX = (nearIcon.Left + nearIcon.Right) * 0.5f;
                        c.FootY = nearIcon.Top;
                        c.Vx = c.Vy = 0f;
                        c.IsGrounded = true;
                        c.SquashX = 1.22f;
                        c.SquashY = 0.80f;
                        c.State = CatAnimState.Sit;
                        c.StateTimer = 1.6f;
                        SpawnParticles(c, 3, 3);
                        return;
                    }
                }

                // Drop-onto-window/tab pinning: dropping near the top tab bar snaps onto the tab/snow ledge;
                // dropping further inside the window/tab keeps the cat walking right where you placed it!
                var targetScr = _tracker.GetTargetScreen();
                if (_tracker.TryGetSnowWindowAtPoint((int)c.FootX, (int)c.FootY, out var dropWin)
                    && MathF.Abs(c.DragVelY) < 28f
                    && targetScr.Bounds.IntersectsWith(Rectangle.FromLTRB(dropWin.Left, dropWin.Top, dropWin.Right, dropWin.Top + dropWin.Height)))
                {
                    var scr = targetScr;
                    float topOff = InsideTopOffsetPx;
                    bool insideTop = SnowWindowEngine.ComputeInsideTop(dropWin, _dpiScale);
                    float ledgeTop = dropWin.Top + (insideTop ? topOff : 0f);
                    int winClipL = Math.Max(dropWin.Left + 24, targetScr.Bounds.Left + 24);
                    int winClipR = Math.Min(dropWin.Right - 24, targetScr.Bounds.Right - 24);
                    float clampX = Math.Clamp(c.FootX, winClipL, Math.Max(winClipL, winClipR));

                    if (c.FootY <= ledgeTop + 135f * _dpiScale)
                    {
                        _pinnedSnowHwnd = dropWin.Hwnd;
                        c.AttachedHwnd = dropWin.Hwnd;
                        c.OnSnowInsideTop = insideTop;
                        c.FreePinnedOnWindow = false;
                        c.FreePinnedOnDesktop = false;
                        c.AttachedOffsetY = 0f;
                        c.FootX = clampX;
                        c.AttachedOffsetX = c.FootX - (dropWin.Left + 10f);
                        c.FootY = ledgeTop;
                        c.Vx = c.Vy = 0f;
                        c.IsGrounded = true;
                        c.SquashX = 1.20f;
                        c.SquashY = 0.82f;
                        c.State = CatAnimState.Sit;
                        c.StateTimer = 0.65f;
                        c.LevelSwitchTimer = NextLevelSwitchDelay();
                        SpawnParticles(c, 2, 3);
                        return;
                    }
                    else if (c.FootY < scr.WorkingArea.Bottom - 52f * _dpiScale)
                    {
                        _pinnedSnowHwnd = dropWin.Hwnd;
                        c.AttachedHwnd = dropWin.Hwnd;
                        c.OnSnowInsideTop = false;
                        c.FreePinnedOnWindow = true;
                        c.FreePinnedOnDesktop = false;
                        c.FootX = clampX;
                        c.AttachedOffsetX = c.FootX - (dropWin.Left + 10f);
                        c.FootY = Math.Clamp(c.FootY, dropWin.Top + topOff, dropWin.Top + dropWin.Height - 16f);
                        c.AttachedOffsetY = c.FootY - dropWin.Top;
                        c.Vx = c.Vy = 0f;
                        c.IsGrounded = true;
                        c.SquashX = 1.18f;
                        c.SquashY = 0.84f;
                        c.State = CatAnimState.Sit;
                        c.StateTimer = 0.7f;
                        c.LevelSwitchTimer = NextLevelSwitchDelay();
                        SpawnParticles(c, 2, 2);
                        return;
                    }
                }

                // Calm drop anywhere on empty desktop space: place the cat on its own cute tiny floating pastel shelf!
                if (MathF.Abs(c.DragVelY) < 22f && c.FootY < targetScr.WorkingArea.Bottom - 56f * _dpiScale)
                {
                    c.AttachedHwnd = IntPtr.Zero;
                    c.OnSnowInsideTop = false;
                    c.FreePinnedOnWindow = false;
                    c.FreePinnedOnDesktop = true;
                    c.AutoPlacedMiddleShelf = false;
                    c.PendingAutoMiddleShelf = false;
                    c.OnDesktopIcon = false;
                    c.DesktopShelfCenterX = Math.Clamp(c.FootX, targetScr.Bounds.Left + 80f, targetScr.Bounds.Right - 80f);
                    c.DesktopShelfY = Math.Clamp(c.FootY, targetScr.WorkingArea.Top + 72f * _dpiScale, targetScr.WorkingArea.Bottom - 56f * _dpiScale);
                    c.FootX = c.DesktopShelfCenterX;
                    c.FootY = c.DesktopShelfY;
                    c.Vx = c.Vy = 0f;
                    c.IsGrounded = true;
                    c.SquashX = 1.18f;
                    c.SquashY = 0.84f;
                    c.State = CatAnimState.Sit;
                    c.StateTimer = 1.4f;
                    c.LevelSwitchTimer = NextLevelSwitchDelay();
                    SpawnParticles(c, 3, 3);
                    SaveDesktopShelves(saveToDisk: true);
                    return;
                }

                c.Vx = Math.Clamp(c.DragVelX * 14f, -480f, 480f);
                c.Vy = Math.Clamp(c.DragVelY * 10f, -380f, 160f);
                c.Facing = c.Vx > 8 ? 1 : (c.Vx < -8 ? -1 : c.Facing);
                c.State = CatAnimState.Fall;
            }
        };
        c.Window.OnDoubleClick = _ =>
        {
            bool wasUserShelf = c.FreePinnedOnDesktop && !c.AutoPlacedMiddleShelf;
            c.AttachedHwnd = IntPtr.Zero;
            c.OnSnowInsideTop = false;
            c.FreePinnedOnWindow = false;
            c.FreePinnedOnDesktop = false;
            c.AutoPlacedMiddleShelf = false;
            c.PendingAutoMiddleShelf = false;
            c.OnDesktopIcon = false;
            c.AttachedOffsetY = 0f;
            c.IsGrounded = false;
            c.Vy = -460f * _dpiScale;
            c.Vx = c.Facing * 110f * _dpiScale;
            c.State = CatAnimState.Jump;
            SpawnParticles(c, 3, 5);
            if (SeasonEffectActive && _trackedSnow is SnowWindowInfo sw)
                _snow.TriggerSnowBurstAtScreen(c.FootX, c.FootY, sw.Left, sw.Top, 14);
            if (_settings.SoundEnabled) _audio.PlayMeow(_settings.SoundVolumePercent, 1.12f);
            if (wasUserShelf) SaveDesktopShelves(saveToDisk: true);
        };
        c.Window.OnRightClick = pt => _onRequestContextMenu?.Invoke(pt, c.Index);
        c.Window.OnMouseWheel = delta =>
        {
            float step = delta > 0 ? 5f : -5f;
            if (OnRequestScaleDelta is not null) OnRequestScaleDelta(_targetDeviceName, step);
            else AdjustScale(step);
        };
    }

    private void WirePropMouse(PropEntity p)
    {
        p.Window.OnMouseDown = pt =>
        {
            if (_settings.LockProps) return;
            p.GrabOffX = p.FootX - pt.X;
            p.GrabOffY = p.FootY - pt.Y;
            p.LastDragX = pt.X; p.LastDragY = pt.Y;
            p.DragVx = p.DragVy = 0;
            p.AttachedHwnd = IntPtr.Zero;
            p.FreePinned = false;
            p.IsGrounded = false;
        };
        p.Window.OnMouseMove = pt =>
        {
            if (_settings.LockProps) return;
            var scrB = _tracker.GetTargetScreen().Bounds;
            p.DragVx = pt.X - p.LastDragX;
            p.DragVy = pt.Y - p.LastDragY;
            p.FootX = Math.Clamp(pt.X + p.GrabOffX, scrB.Left + 20f, scrB.Right - 20f);
            p.FootY = Math.Clamp(pt.Y + p.GrabOffY, scrB.Top + 32f, scrB.Bottom - 8f);
            p.LastDragX = pt.X; p.LastDragY = pt.Y;
        };
        p.Window.OnMouseUp = _ =>
        {
            if (_settings.LockProps) return;
            // Magnetic snap onto nearby visible window title bar or taskbar (±32 px).
            var near = _tracker.Ledges.FirstOrDefault(l =>
                p.FootX >= l.Left - 14 && p.FootX <= l.Right + 14 && MathF.Abs(p.FootY - l.Top) <= 32f * _dpiScale);
            if (near.Width > 0 && MathF.Abs(p.DragVy) < 14f)
            {
                PlacePropOnLedge(p.Kind, near, p.FootX);
            }
            else if (p.Kind != PropKind.YarnBall && !_settings.PropGravity)
            {
                // Keep decorative props calmly pinned right where dropped (no unexpected falling!).
                p.Vx = p.Vy = 0f;
                p.AttachedHwnd = IntPtr.Zero;
                p.FreePinned = true;
                p.IsGrounded = true;
            }
            else
            {
                p.FreePinned = false;
                p.Vx = p.Kind == PropKind.YarnBall ? Math.Clamp(p.DragVx * 18f, -640f, 640f) : 0f;
                p.Vy = p.Kind == PropKind.YarnBall ? Math.Clamp(p.DragVy * 14f, -480f, 180f) : 0f;
            }
            SavePropPlacements();
        };
        p.Window.OnRightClick = pt => _onRequestContextMenu?.Invoke(pt, null);
    }

    private void TriggerPet(CatEntity c)
    {
        if (c.State == CatAnimState.Grabbed) return;
        c.PetCount++;
        c.PetDecayTimer = 5.5f;
        c.CarriedSnow = 0f;
        c.WalkingToSnow = false;
        c.SquashX = 1.12f;
        c.SquashY = 0.89f;
        SpawnParticles(c, 0, 4);

        // SnowCat touch: petting 4 times in a row makes the cat stretch & fall into a cozy nap!
        if (c.PetCount >= 4)
        {
            c.PetCount = 0;
            c.PendingNapAfterStretch = true;
            c.State = CatAnimState.Stretch;
            c.StateTimer = 1.35f;
        }
        else
        {
            c.State = CatAnimState.Petted;
            c.StateTimer = 2.0f;
        }

        if (_settings.SoundEnabled)
        {
            _audio.Pack = _settings.SoundPack;
            // Odd clicks (incl. 1st pet!) give a sweet meow/trill; even clicks give a warm audible purr!
            if (c.PetCount % 2 == 0) _audio.PlayPurr(_settings.SoundVolumePercent, bypassCooldown: true);
            else _audio.PlayMeow(_settings.SoundVolumePercent, 0.96f + (float)_rng.NextDouble() * 0.16f, bypassCooldown: true);
        }
    }

    private void SpawnParticles(CatEntity c, int kind, int count)
    {
        for (int i = 0; i < count; i++)
        {
            float px = kind == 1 ? 24f : ((float)_rng.NextDouble() - 0.5f) * 32f;
            float py = kind == 2 ? -2f : (kind == 1 ? -48f : -46f - (float)_rng.NextDouble() * 14f);
            float vx = kind == 2 ? ((float)_rng.NextDouble() - 0.5f) * 44f : (kind == 1 ? 10f : ((float)_rng.NextDouble() - 0.5f) * 18f);
            float vy = kind == 2 ? -10f - (float)_rng.NextDouble() * 14f : (kind == 1 ? -22f : -30f - (float)_rng.NextDouble() * 20f);
            c.Particles.Add(new CatVisualParticle
            {
                Kind = kind,
                X = px, Y = py, Vx = vx, Vy = vy,
                Age = 0,
                MaxAge = kind == 2 ? 0.35f : (kind == 1 ? 1.55f : 1.15f),
                Size = kind == 1 ? 10.5f : (kind == 2 ? 4.5f : 6.2f)
            });
        }
    }

    private void ApplyVisibility()
    {
        bool vis = !_settings.Hidden && !_hiddenByFullscreen;
        foreach (var c in _cats)
            c.Window.SetVisible(vis);
        foreach (var p in _props.Values) p.Window.SetVisible(vis);
        _laserWin?.SetVisible(vis && _settings.BehaviorMode == CatBehaviorMode.LaserToy);
        _snowWin?.SetVisible(vis && !_settings.Paused && SeasonEffectActive && _trackedSnow.HasValue);
    }

    private void OnTick()
    {
        Interlocked.Exchange(ref _tickPending, 0);
        if (_disposed) return;

        double now = _clock.Elapsed.TotalSeconds;
        float dt = (float)Math.Clamp(now - _lastTickSec, 0.002, 0.05);
        _lastTickSec = now;
        _time += dt;

        // Check fullscreen pause & refresh visible window ledges periodically (~5 Hz)
        if (now - _lastWindowScanSec >= 0.20)
        {
            _lastWindowScanSec = now;
            bool covered = _settings.PauseWhenFullscreen && _tracker.IsCoveredByFullscreen();
            if (covered != _hiddenByFullscreen)
            {
                _hiddenByFullscreen = covered;
                ApplyVisibility();
            }
            if (!_hiddenByFullscreen && !_settings.Hidden)
            {
                float topOff = InsideTopOffsetPx;
                _tracker.Refresh(_settings.JumpOnWindows, _dpiScale, topOff, _settings.JumpOnDesktopIcons);
                // Keep cats smoothly on top of maximized/top-edge windows, and drop cleanly if a desktop icon gets covered!
                foreach (var c in _cats)
                {
                    if (c.IsGrounded && c.OnDesktopIcon && !_tracker.IsDesktopIconVisible(c.FootX, c.FootY))
                    {
                        c.OnDesktopIcon = false;
                        c.IsGrounded = false;
                        c.State = CatAnimState.Fall;
                        continue;
                    }
                    if (c.IsGrounded && c.AttachedHwnd != IntPtr.Zero && !c.FreePinnedOnWindow)
                    {
                        if (_tracker.TryGetSnowWindowByHwnd(c.AttachedHwnd, out var winInfo))
                        {
                            bool insideTopNow = SnowWindowEngine.ComputeInsideTop(winInfo, _dpiScale);
                            if (insideTopNow != c.OnSnowInsideTop)
                            {
                                c.OnSnowInsideTop = insideTopNow;
                                c.FootY = winInfo.Top + (insideTopNow ? topOff : 0f);
                            }
                        }
                        if (!c.OnSnowInsideTop && !_tracker.IsWindowEdgeVisible(c.AttachedHwnd, c.FootX, out _))
                        {
                            // If a new maximized window took over foreground, transfer cat right onto its top tab bar!
                            if (_settings.JumpOnWindows && _tracker.TryGetActiveWindowForSnow(out var fg) && !fg.IsFullscreen && SnowWindowEngine.ComputeInsideTop(fg, _dpiScale))
                            {
                                c.AttachedHwnd = fg.Hwnd;
                                c.OnSnowInsideTop = true;
                                c.FootX = Math.Clamp(c.FootX, fg.Left + 28f, fg.Right - 28f);
                                c.AttachedOffsetX = c.FootX - (fg.Left + 10f);
                                c.FootY = fg.Top + topOff;
                            }
                            else
                            {
                                c.AttachedHwnd = IntPtr.Zero;
                                c.IsGrounded = false;
                                c.State = CatAnimState.Fall;
                            }
                        }
                    }
                }
                foreach (var p in _props.Values)
                {
                    if (p.IsGrounded && !p.FreePinned && p.AttachedHwnd != IntPtr.Zero && !_tracker.IsWindowEdgeVisible(p.AttachedHwnd, p.FootX, out _))
                    {
                        p.AttachedHwnd = IntPtr.Zero;
                        p.IsGrounded = false;
                    }
                }

                UpdateTrackedSnowWindow();
            }
        }

        if (_settings.Hidden || _hiddenByFullscreen || _settings.Paused) return;

        GetCursorPos(out var cursor);

        // Seasonal window-edge simulation & direct premultiplied BGRA upload (~30 FPS for ultra-low CPU!)
        _snow.ActiveSeason = _settings.Season;
        if (SeasonEffectActive && _snowWin is not null && _trackedSnow is SnowWindowInfo sw && now - _lastSnowTickSec >= 0.032)
        {
            float sdt = (float)Math.Clamp(now - _lastSnowTickSec, 0.004, 0.05);
            _lastSnowTickSec = now;
            _snow.Step(sdt, _settings.SnowIntensity);
            int ox = (int)MathF.Round(sw.Left + _snow.WinLeftOffsetPx);
            int oy = (int)MathF.Round(sw.Top + _snow.SurfaceYOffsetPx);
            _snowWin.PresentRawBgra(ox, oy, 255, _snow.RenderBgra);
            _snowWin.PlaceAbove(sw.Hwnd);
        }

        // Laser update
        UpdateLaser(dt, cursor);

        // Update props (ride on moving windows, gravity, yarn bounce!)
        foreach (var p in _props.Values)
            UpdateProp(p, dt);

        // Cat-to-cat playful interactions (chase tag, paw-boop, cuddle nap!)
        CheckCatSocialInteractions();

        // Update cats
        foreach (var c in _cats)
            UpdateCat(c, dt, cursor);

        // Occasional spontaneous ambient cat voice (single shared timer across ALL monitors & cats!)
        MaybePlayAmbientCatSound();

        // Re-assert topmost softly once a second (keeps cats above new popup apps!)
        if (now - _lastTopmostSec >= 1.2)
        {
            _lastTopmostSec = now;
            foreach (var c in _cats)
                c.Window.EnsureTopmost();
            foreach (var p in _props.Values) p.Window.EnsureTopmost();
            _laserWin?.EnsureTopmost();
        }

        // Throttle GDI+ rendering per monitor & idle state while keeping simulation/drag responsive!
        double calmHz = HasAmbientPropAnimation ? 30.0 : 24.0;
        double minRenderInterval = _settings.TargetFps > 0
            ? 1.0 / Math.Clamp(_settings.TargetFps, 15, 240)
            : (NeedsHighRefresh ? 1.0 / Math.Max(30, _monitorHz) : 1.0 / calmHz);
        if (now - _lastRenderSec < minRenderInterval) return;
        _lastRenderSec = now;

        // Render layered windows!
        byte masterAlpha = (byte)Math.Clamp(_settings.OpacityPercent * 2.55f, 120, 255);
        float catScale = EffectiveScale;
        float propScale = _dpiScale * Math.Clamp(MyScalePercent / 100f, 0.85f, 1.4f);

        foreach (var p in _props.Values)
        {
            int ax = p.Window.Width / 2;
            int ay = (int)(p.Window.Height * 0.80f);
            p.Window.RenderAndPresent((int)MathF.Round(p.FootX - ax), (int)MathF.Round(p.FootY - ay), masterAlpha,
                (g, _, _) => CatRenderer.DrawProp(g, p.Kind, ax, ay, propScale, _time, p.WobbleDeg, p.SpinRad));
        }

        foreach (var c in _cats)
        {
            var prof = _settings.Cats[Math.Clamp(c.Index, 0, _settings.Cats.Count - 1)];
            int ax = c.Window.Width / 2;
            int ay = (int)(c.Window.Height * 0.78f);
            List<CatPawPrint>? pawMapped = null;
            if (_settings.EnableMiniLadderAndSpots && c.PawTrail.Count > 0)
            {
                pawMapped = new List<CatPawPrint>(c.PawTrail.Count);
                foreach (var pr in c.PawTrail)
                    pawMapped.Add(new CatPawPrint(pr.X - c.FootX, pr.Y - c.FootY, Math.Clamp(1f - pr.Age / 1.8f, 0f, 1f)));
            }
            var inp = new CatRenderInput
            {
                Breed = prof.Breed,
                Accessory = prof.Accessory,
                Name = prof.Name,
                ShowName = _settings.ShowCatNames,
                ShowShadow = _settings.ShowShadow,
                State = c.State,
                Facing = c.Facing,
                Time = _time,
                AnimPhase = c.AnimPhase,
                Blink = c.BlinkValue,
                LookX = c.LookX,
                LookY = c.LookY,
                SquashX = c.SquashX,
                SquashY = c.SquashY,
                GrabTiltDeg = c.GrabTiltDeg,
                Scale = catScale,
                IsGrounded = c.IsGrounded,
                CarriedSnowballRadius = c.State == CatAnimState.PushSnow && c.CarriedSnow > 0.3f
                    ? 2.0f + Math.Clamp(c.CarriedSnow / 24.0f, 0f, 1f) * 6.0f
                    : 0f,
                SnowballAngle = c.SnowballAngle,
                Season = _settings.Season,
                SpotAlpha = _settings.EnableMiniLadderAndSpots ? c.SpotAlpha : 0f,
                SpotThemeIdx = c.Index,
                FreeShelf = c.FreePinnedOnDesktop,
                FreeShelfOffsetX = c.FreePinnedOnDesktop ? (c.DesktopShelfCenterX - c.FootX) : 0f,
                ShowDreamBubble = _settings.EnableMiniLadderAndSpots,
                PawTrail = pawMapped,
                Particles = c.Particles
            };
            c.Window.RenderAndPresent((int)MathF.Round(c.FootX - ax), (int)MathF.Round(c.FootY - ay), masterAlpha,
                (g, _, _) => CatRenderer.DrawCat(g, ax, ay, inp));
        }

        if (_laserWin is not null)
        {
            int lx = _laserWin.Width / 2, ly = _laserWin.Height / 2;
            _laserWin.RenderAndPresent((int)MathF.Round(_laserX - lx), (int)MathF.Round(_laserY - ly), 255,
                (g, _, _) => CatRenderer.DrawLaserDot(g, lx, ly, _dpiScale, _settings.LaserColor, _time));
        }
    }

    private void MaybePlayAmbientCatSound()
    {
        if (!_settings.SoundEnabled || !_settings.AmbientCatSounds || _cats.Count == 0) return;
        if (_settings.Hidden || _hiddenByFullscreen || _settings.Paused) return;

        double now = GlobalAmbientClock.Elapsed.TotalSeconds;
        bool fire = false;
        lock (AmbientSoundLock)
        {
            if (now >= _nextGlobalAmbientSec)
            {
                int lo = Math.Clamp(_settings.AmbientSoundMinSec, 10, 240);
                int hi = Math.Clamp(_settings.AmbientSoundMaxSec, lo, 360);
                _nextGlobalAmbientSec = now + lo + _rng.NextDouble() * (hi - lo);
                fire = true;
            }
        }
        if (!fire) return;

        var candidates = _cats.Where(c => c.State is not (CatAnimState.Grabbed or CatAnimState.Panic)).ToList();
        if (candidates.Count == 0) return;
        var speaker = candidates[_rng.Next(candidates.Count)];
        bool resting = speaker.State is CatAnimState.Sleep or CatAnimState.Loaf;
        _audio.Pack = _settings.SoundPack;
        _audio.PlayAmbient(_settings.SoundVolumePercent, resting);

        // Subtle visual cue above the speaking kitten so the user spots which one chirped!
        SpawnParticles(speaker, resting ? 0 : 3, 1);
    }

    private void UpdateTrackedSnowWindow()
    {
        if (!SeasonEffectActive || _snowWin is null)
        {
            if (_trackedSnow.HasValue) { _snow.Detach(); _trackedSnow = null; }
            _snowWin?.SetVisible(false);
            return;
        }

        bool found = _tracker.TryGetActiveWindowForSnow(out var nextWin);
        if (_pinnedSnowHwnd != IntPtr.Zero)
        {
            if (found && nextWin.Hwnd == _pinnedSnowHwnd)
                _pinnedSnowHwnd = IntPtr.Zero;
            else if (_tracker.TryGetSnowWindowByHwnd(_pinnedSnowHwnd, out var pinWin))
            {
                nextWin = pinWin;
                found = true;
            }
            else
                _pinnedSnowHwnd = IntPtr.Zero;
        }

        if (!found || nextWin.IsFullscreen)
        {
            if (_trackedSnow.HasValue) { _snow.Detach(); _trackedSnow = null; }
            _snowWin.SetVisible(false);
            return;
        }

        bool changedWin = !_trackedSnow.HasValue || _trackedSnow.Value.Hwnd != nextWin.Hwnd;
        _snow.ActiveSeason = _settings.Season;
        _snow.ConfigureForWindow(nextWin, _dpiScale, resetForNewWindow: changedWin, insideTopOffsetPx: InsideTopOffsetPx);
        if (_snowWin.Width != _snow.OverlayWidthPx || _snowWin.Height != _snow.OverlayHeightPx)
            _snowWin.Resize(_snow.OverlayWidthPx, _snow.OverlayHeightPx);
        _trackedSnow = nextWin;
        _prevWindowGeoms[nextWin.Hwnd] = Rectangle.FromLTRB(nextWin.Left, nextWin.Top, nextWin.Left + nextWin.Width, nextWin.Top + nextWin.Height);
        _snowWin.SetVisible(true);
        _snowWin.PlaceAbove(nextWin.Hwnd);
    }

    private void UpdateLaser(float dt, POINT cursor)
    {
        if (_laserWin is null) return;
        if (_settings.AutoLaserMode)
        {
            _laserRetargetTimer -= dt;
            if (_laserRetargetTimer <= 0f)
            {
                _laserRetargetTimer = 0.7f + (float)_rng.NextDouble() * 1.1f;
                var ledges = _tracker.Ledges;
                if (ledges.Count > 0)
                {
                    var pick = ledges[_rng.Next(ledges.Count)];
                    _laserTargetX = pick.Left + 30 + (float)_rng.NextDouble() * Math.Max(20, pick.Width - 60);
                    _laserTargetY = pick.Top - 4f * _dpiScale;
                }
            }
        }
        else
        {
            var tb = _tracker.GetPrimaryTaskbar();
            _laserTargetX = Math.Clamp(cursor.X, tb.Left + 12f, tb.Right - 12f);
            _laserTargetY = Math.Clamp(cursor.Y, _tracker.GetTargetScreen().Bounds.Top + 12f, tb.Top - 4f * _dpiScale);
        }
        float lerp = 1f - MathF.Exp(-dt * 12f);
        _laserX += (_laserTargetX - _laserX) * lerp;
        _laserY += (_laserTargetY - _laserY) * lerp;
    }

    private void UpdateProp(PropEntity p, float dt)
    {
        // Spring wobble decay (cups/cactus gently wobble when nudged!)
        p.WobbleVel -= p.WobbleDeg * 48f * dt;
        p.WobbleVel *= MathF.Exp(-dt * 6f);
        p.WobbleDeg += p.WobbleVel * dt;

        if (p.Window.IsDragging) return;

        // Ride attached window smoothly
        if (p.IsGrounded && p.AttachedHwnd != IntPtr.Zero)
        {
            if (_tracker.TryGetWindowTopBounds(p.AttachedHwnd, out var wr))
            {
                p.FootX = wr.Left + 10 + p.AttachedOffsetX;
                p.FootY = wr.Top;
                if (p.FootX < wr.Left + 10 || p.FootX > wr.Right - 10)
                {
                    p.AttachedHwnd = IntPtr.Zero;
                    p.IsGrounded = false;
                }
            }
            else
            {
                p.AttachedHwnd = IntPtr.Zero;
                p.IsGrounded = false;
            }
        }

        if (p.Kind == PropKind.YarnBall && p.IsGrounded && MathF.Abs(p.Vx) > 2f)
        {
            p.FootX += p.Vx * dt;
            p.SpinRad += p.Vx * dt / (13f * _dpiScale);
            p.Vx *= MathF.Exp(-dt * 1.45f);
            var tb = _tracker.GetPrimaryTaskbar();
            if (p.FootX < tb.Left + 18) { p.FootX = tb.Left + 18; p.Vx = MathF.Abs(p.Vx) * 0.72f; }
            if (p.FootX > tb.Right - 18) { p.FootX = tb.Right - 18; p.Vx = -MathF.Abs(p.Vx) * 0.72f; }
            if (p.AttachedHwnd != IntPtr.Zero && _tracker.TryGetWindowTopBounds(p.AttachedHwnd, out var r))
            {
                p.AttachedOffsetX = p.FootX - (r.Left + 10);
                if (p.FootX < r.Left + 10 || p.FootX > r.Right - 10)
                {
                    p.AttachedHwnd = IntPtr.Zero;
                    p.IsGrounded = false;
                }
            }
        }

        if (!p.IsGrounded)
        {
            float prevY = p.FootY;
            p.Vy += Gravity * _dpiScale * dt;
            p.FootX += p.Vx * dt;
            p.FootY += p.Vy * dt;
            if (p.Kind == PropKind.YarnBall) p.SpinRad += p.Vx * dt / (13f * _dpiScale);

            var tb = _tracker.GetPrimaryTaskbar();
            if (p.FootX < tb.Left + 18) { p.FootX = tb.Left + 18; p.Vx = MathF.Abs(p.Vx) * 0.6f; }
            if (p.FootX > tb.Right - 18) { p.FootX = tb.Right - 18; p.Vx = -MathF.Abs(p.Vx) * 0.6f; }

            if (p.Vy >= 0 && _tracker.TryFindLandingLedge(p.FootX, prevY, p.FootY, out var hit))
            {
                p.FootY = hit.Top;
                if (p.Kind == PropKind.YarnBall && MathF.Abs(p.Vy) > 130f * _dpiScale)
                {
                    p.Vy = -p.Vy * 0.56f;
                    p.Vx *= 0.85f;
                    if (_settings.SoundEnabled) _audio.PlayBoop(_settings.SoundVolumePercent);
                }
                else
                {
                    p.Vy = 0;
                    p.IsGrounded = true;
                    p.AttachedHwnd = hit.Hwnd;
                    p.AttachedOffsetX = hit.Hwnd != IntPtr.Zero ? p.FootX - hit.Left : 0;
                }
            }
            else if (p.FootY > tb.Top + 40)
            {
                p.FootY = tb.Top;
                p.Vy = 0; p.Vx = 0;
                p.IsGrounded = true;
                p.AttachedHwnd = IntPtr.Zero;
            }
        }
    }

    private void UpdateCat(CatEntity c, float dt, POINT cursor)
    {
        float s = _dpiScale;
        float speedMul = _settings.SpeedMultiplier;
        c.HoverCooldown = Math.Max(0, c.HoverCooldown - dt);
        c.YarnBatCooldown = Math.Max(0, c.YarnBatCooldown - dt);
        c.PropBumpCooldown = Math.Max(0, c.PropBumpCooldown - dt);
        c.NibbleCooldown = Math.Max(0, c.NibbleCooldown - dt);
        c.SocialCooldown = Math.Max(0, c.SocialCooldown - dt);
        if (c.PetDecayTimer > 0f)
        {
            c.PetDecayTimer -= dt;
            if (c.PetDecayTimer <= 0f) c.PetCount = 0;
        }

        // Smooth squash-and-stretch recovery
        float sqLerp = 1f - MathF.Exp(-dt * 14f);
        c.SquashX += (1f - c.SquashX) * sqLerp;
        c.SquashY += (1f - c.SquashY) * sqLerp;

        // Blinking
        c.BlinkTimer -= dt;
        if (c.BlinkTimer <= 0f)
        {
            c.BlinkValue = 1f;
            if (c.BlinkTimer <= -0.14f)
            {
                c.BlinkValue = 0f;
                c.BlinkTimer = 2.4f + (float)_rng.NextDouble() * 3.8f;
            }
        }

        // Smooth cursor look tracking
        if (_settings.LookAtCursor && c.State is not (CatAnimState.Sleep or CatAnimState.Loaf))
        {
            float dx = (cursor.X - c.FootX) * c.Facing;
            float dy = cursor.Y - (c.FootY - 36f * s);
            float len = MathF.Sqrt(dx * dx + dy * dy) + 1f;
            c.LookX = Math.Clamp(dx / len, -1f, 1f);
            c.LookY = Math.Clamp(dy / len, -1f, 1f);
        }
        else { c.LookX = c.LookY = 0; }

        // Particles update
        for (int i = c.Particles.Count - 1; i >= 0; i--)
        {
            var pt = c.Particles[i];
            pt.Age += dt;
            pt.X += pt.Vx * dt;
            pt.Y += pt.Vy * dt;
            if (pt.Age >= pt.MaxAge) c.Particles.RemoveAt(i);
        }

        // Grabbed swing inertia
        if (c.State == CatAnimState.Grabbed)
        {
            float targetTilt = Math.Clamp(-c.DragVelX * 1.4f, -26f, 26f);
            c.GrabTiltDeg += (targetTilt - c.GrabTiltDeg) * (1f - MathF.Exp(-dt * 10f));
            c.DragVelX *= MathF.Exp(-dt * 8f);
            return;
        }

        // Follow attached window while grounded
        WalkableLedge activeLedge = _tracker.GetPrimaryTaskbar();
        if (c.IsGrounded && c.AttachedHwnd != IntPtr.Zero)
        {
            if (_tracker.TryGetWindowTopBounds(c.AttachedHwnd, out var wr))
            {
                if (_prevWindowGeoms.TryGetValue(c.AttachedHwnd, out var prevR) && wr.Width + 3 < prevR.Width)
                {
                    bool lIn = wr.Left > prevR.Left + 2;
                    bool rIn = wr.Right < prevR.Right - 2;
                    if (lIn && !rIn) { c.AttachedOffsetX = MathF.Max(14f, c.AttachedOffsetX - (wr.Left - prevR.Left)); TriggerPanic(c, 1); }
                    else if (rIn) { TriggerPanic(c, -1); }
                }
                _prevWindowGeoms[c.AttachedHwnd] = wr;

                bool insideTopNow = _tracker.TryGetSnowWindowByHwnd(c.AttachedHwnd, out var curSw) && SnowWindowEngine.ComputeInsideTop(curSw, _dpiScale);
                float topOff = InsideTopOffsetPx;
                float surfY;
                if (c.FreePinnedOnWindow)
                {
                    surfY = Math.Clamp(wr.Top + c.AttachedOffsetY, wr.Top + topOff, wr.Bottom - 16f);
                }
                else
                {
                    c.OnSnowInsideTop = insideTopNow;
                    surfY = wr.Top + (insideTopNow ? topOff : 0f);
                }
                c.FootX = Math.Clamp(wr.Left + 10 + c.AttachedOffsetX, wr.Left + 18f, wr.Right - 18f);
                c.FootY = surfY;
                activeLedge = new WalkableLedge(c.AttachedHwnd, wr.Left + 10, wr.Right - 10, (int)surfY, false, IsInsideTop: c.OnSnowInsideTop);
                if (c.FootX < activeLedge.Left - 8 || c.FootX > activeLedge.Right + 8)
                {
                    c.AttachedHwnd = IntPtr.Zero;
                    c.OnSnowInsideTop = false;
                    c.FreePinnedOnWindow = false;
                    c.IsGrounded = false;
                    c.State = CatAnimState.Fall;
                }
            }
            else
            {
                c.AttachedHwnd = IntPtr.Zero;
                c.OnSnowInsideTop = false;
                c.FreePinnedOnWindow = false;
                c.IsGrounded = false;
                c.State = CatAnimState.Fall;
            }
        }
        else if (c.IsGrounded && c.FreePinnedOnDesktop)
        {
            float half = 50f * EffectiveScale;
            activeLedge = new WalkableLedge(IntPtr.Zero, (int)(c.DesktopShelfCenterX - half), (int)(c.DesktopShelfCenterX + half), (int)c.DesktopShelfY, false);
            c.FootY = c.DesktopShelfY;
            c.FootX = Math.Clamp(c.FootX, activeLedge.Left + 10f * EffectiveScale, activeLedge.Right - 10f * EffectiveScale);
        }
        else if (c.IsGrounded && c.OnDesktopIcon)
        {
            activeLedge = c.DesktopIconLedge;
            c.FootY = activeLedge.Top;
            c.FootX = Math.Clamp(c.FootX, activeLedge.Left + 8f, activeLedge.Right - 8f);
        }
        else if (c.IsGrounded)
        {
            var wa = _tracker.GetTargetScreen().WorkingArea;
            activeLedge = new WalkableLedge(IntPtr.Zero, wa.Left + 12, wa.Right - 12, wa.Bottom, true);
            c.FootY = activeLedge.Top;
            c.FootX = Math.Clamp(c.FootX, activeLedge.Left + 16f, activeLedge.Right - 16f);
        }

        // Update cozy spot vignette fade-in & fading paw-print trail
        for (int i = c.PawTrail.Count - 1; i >= 0; i--)
        {
            var pt = c.PawTrail[i];
            float nAge = pt.Age + dt;
            if (nAge >= 1.8f) c.PawTrail.RemoveAt(i);
            else c.PawTrail[i] = (pt.X, pt.Y, nAge);
        }
        if (c.IsGrounded && c.State is CatAnimState.Sleep or CatAnimState.Loaf or CatAnimState.Sit or CatAnimState.Idle or CatAnimState.Petted)
        {
            c.SpotStayTime += dt;
            float targetAl = c.State is CatAnimState.Sleep or CatAnimState.Loaf ? 1f : (c.SpotStayTime >= 0.7f ? 1f : 0f);
            c.SpotAlpha += (targetAl - c.SpotAlpha) * (1f - MathF.Exp(-dt * 4.5f));
        }
        else
        {
            c.SpotStayTime = 0f;
            c.SpotAlpha *= MathF.Exp(-dt * 6f);
        }
        if (c.IsGrounded && _settings.EnableMiniLadderAndSpots && c.State is CatAnimState.Walk or CatAnimState.Chase && !c.FreePinnedOnDesktop)
        {
            c.PawEmitAccum += dt;
            if (c.PawEmitAccum >= 0.28f)
            {
                c.PawEmitAccum = 0f;
                c.PawTrail.Add((c.FootX - c.Facing * 10f * s, c.FootY - 1f * s, 0f));
                if (c.PawTrail.Count > 5) c.PawTrail.RemoveAt(0);
            }
        }

        // Vertical climb fallback (e.g. climbing up to tab bar OR cozy auto middle shelf!)
        if (c.State == CatAnimState.Climb)
        {
            c.FootY -= 220f * s * speedMul * dt;
            if (c.FootY <= c.ClimbTargetY)
            {
                c.FootY = c.ClimbTargetY;
                if (c.PendingAutoMiddleShelf)
                {
                    c.PendingAutoMiddleShelf = false;
                    c.FreePinnedOnDesktop = true;
                    c.AutoPlacedMiddleShelf = true;
                }
                c.IsGrounded = true;
                c.State = CatAnimState.Sit;
                c.StateTimer = 1.8f;
                SpawnParticles(c, 3, 2);
            }
            return;
        }

        // Airborne gravity physics
        if (!c.IsGrounded)
        {
            float prevY = c.FootY;
            c.Vy += Gravity * s * dt;
            c.FootX += c.Vx * dt;
            c.FootY += c.Vy * dt;
            c.AnimPhase += dt * 10f;

            // Landing onto a targeted auto middle-floor pastel shelf from above!
            if (c.PendingAutoMiddleShelf && c.Vy >= 0 && prevY <= c.DesktopShelfY + 10f && c.FootY >= c.DesktopShelfY)
            {
                c.FootY = c.DesktopShelfY;
                c.FootX = c.DesktopShelfCenterX;
                c.Vy = 0; c.Vx = 0;
                c.PendingAutoMiddleShelf = false;
                c.FreePinnedOnDesktop = true;
                c.AutoPlacedMiddleShelf = true;
                c.IsGrounded = true;
                c.SquashX = 1.18f;
                c.SquashY = 0.84f;
                c.State = CatAnimState.Sit;
                c.StateTimer = 1.8f;
                SpawnParticles(c, 3, 2);
                return;
            }

            var vs = _tracker.GetTargetScreen().Bounds;
            if (c.FootX < vs.Left + 24) { c.FootX = vs.Left + 24; c.Vx = MathF.Abs(c.Vx) * 0.6f; }
            if (c.FootX > vs.Right - 24) { c.FootX = vs.Right - 24; c.Vx = -MathF.Abs(c.Vx) * 0.6f; }

            if (c.Vy >= 0 && _tracker.TryFindLandingLedge(c.FootX, prevY, c.FootY, out var hit))
            {
                c.FootY = hit.Top;
                c.Vy = 0; c.Vx = 0;
                c.IsGrounded = true;
                c.AttachedHwnd = hit.Hwnd;
                c.OnSnowInsideTop = hit.IsInsideTop;
                c.FreePinnedOnWindow = false;
                c.OnDesktopIcon = hit.IsDesktopIcon;
                if (hit.IsDesktopIcon) c.DesktopIconLedge = hit;
                c.AttachedOffsetX = hit.Hwnd != IntPtr.Zero ? c.FootX - hit.Left : 0;
                c.SquashX = 1.24f;
                c.SquashY = 0.78f;
                c.State = CatAnimState.Sit;
                c.StateTimer = 0.9f + (float)_rng.NextDouble() * 1.4f;
                SpawnParticles(c, hit.IsDesktopIcon ? 3 : 2, 3);
            }
            else if (c.FootY > activeLedge.Top + 40)
            {
                c.FootY = activeLedge.Top;
                c.Vy = 0; c.Vx = 0;
                c.IsGrounded = true;
                c.AttachedHwnd = IntPtr.Zero;
                c.SquashX = 1.22f;
                c.SquashY = 0.80f;
            }
            return;
        }

        // Sleep / Zzz particles (only during actual Sleep, not awake Loaf lounging!)
        if (c.State == CatAnimState.Sleep)
        {
            c.ParticleAccum += dt;
            if (c.ParticleAccum >= 1.25f)
            {
                c.ParticleAccum = 0;
                SpawnParticles(c, 1, 1);
            }
        }

        // Hover excitement reaction
        if (_settings.ReactToHover && c.HoverCooldown <= 0f && c.State is CatAnimState.Sit or CatAnimState.Idle)
        {
            float d = MathF.Sqrt((cursor.X - c.FootX) * (cursor.X - c.FootX) + (cursor.Y - (c.FootY - 24f * s)) * (cursor.Y - (c.FootY - 24f * s)));
            if (d < 46f * s)
            {
                c.HoverCooldown = 4.5f;
                c.Facing = cursor.X >= c.FootX ? 1 : -1;
                c.SquashX = 0.92f;
                c.SquashY = 1.12f;
                SpawnParticles(c, 3, 2);
            }
        }

        // Interactive prop nudging & yarn batting!
        CheckPropInteractions(c, activeLedge, s);

        // Active cat-to-cat social play state (tag chase / paw boop)!
        if (c.SocialRole != 0)
        {
            c.SocialTimer -= dt;
            var partner = (c.PlayPartnerIdx >= 0 && c.PlayPartnerIdx < _cats.Count) ? _cats[c.PlayPartnerIdx] : null;
            bool invalid = partner is null || partner == c || !partner.IsGrounded || MathF.Abs(partner.FootY - c.FootY) > 40f * s || partner.State == CatAnimState.Grabbed || c.SocialTimer <= 0f;
            if (invalid)
            {
                EndSocial(c);
            }
            else if (c.SocialRole == 3)
            {
                // Playful nose-boop / paw-tap — cute little hop/wiggle mid-pet!
                if (_rng.NextDouble() < dt * 2.2)
                {
                    c.SquashX = 0.92f;
                    c.SquashY = 1.10f;
                    SpawnParticles(c, 0, 1);
                }
                return;
            }
            else if (c.SocialRole == 1 && partner is not null)
            {
                // Chaser sprints toward runner! If caught up closely, playfully boop & swap or end!
                float dx = partner.FootX - c.FootX;
                if (MathF.Abs(dx) < 38f * s)
                {
                    StartPlayBoop(c, partner);
                    return;
                }
                c.Facing = dx >= 0 ? 1 : -1;
                c.FootX = Math.Clamp(c.FootX + c.Facing * 138f * s * speedMul * dt, activeLedge.Left + 22f * s, activeLedge.Right - 22f * s);
                if (c.AttachedHwnd != IntPtr.Zero) c.AttachedOffsetX = c.FootX - activeLedge.Left;
                c.State = CatAnimState.Chase;
                c.AnimPhase += dt * 18f * speedMul;
                if (_rng.NextDouble() < dt * 6.0) SpawnParticles(c, 2, 1);
                return;
            }
            else if (c.SocialRole == 2 && partner is not null)
            {
                // Runner dashes playfully away from chaser (bouncing back off ledge edges!)
                int runDir = c.FootX >= partner.FootX ? 1 : -1;
                if (c.FootX <= activeLedge.Left + 34f * s) runDir = 1;
                else if (c.FootX >= activeLedge.Right - 34f * s) runDir = -1;
                c.Facing = runDir;
                c.FootX = Math.Clamp(c.FootX + c.Facing * 124f * s * speedMul * dt, activeLedge.Left + 22f * s, activeLedge.Right - 22f * s);
                if (c.AttachedHwnd != IntPtr.Zero) c.AttachedOffsetX = c.FootX - activeLedge.Left;
                c.State = CatAnimState.Walk;
                c.AnimPhase += dt * 17f * speedMul;
                return;
            }
        }

        // Behavior mode overrides
        if (_settings.BehaviorMode == CatBehaviorMode.CozySleep)
        {
            if (c.State is not (CatAnimState.Sleep or CatAnimState.Loaf or CatAnimState.Petted))
                c.State = _rng.Next(2) == 0 ? CatAnimState.Loaf : CatAnimState.Sleep;
            if (c.State == CatAnimState.Petted) { c.StateTimer -= dt; if (c.StateTimer <= 0) c.State = CatAnimState.Sleep; }
            return;
        }

        if (_settings.BehaviorMode == CatBehaviorMode.LaserToy || _settings.BehaviorMode == CatBehaviorMode.FollowCursor || _settings.FollowCursorAlways)
        {
            float tx = _settings.BehaviorMode == CatBehaviorMode.LaserToy ? _laserX : cursor.X;
            float ty = _settings.BehaviorMode == CatBehaviorMode.LaserToy ? _laserY : cursor.Y;
            if (c.State != CatAnimState.Petted)
            {
                UpdateChaseTarget(c, tx, ty, activeLedge, dt, s, speedMul, isLaser: _settings.BehaviorMode == CatBehaviorMode.LaserToy);
                return;
            }
        }

        // Timed automatic roaming across bottom / MIDDLE / top floors!
        // Keep user-placed window/desktop-shelf cats put and let resting cats finish their naps!
        if (_settings.AutoSwitchTopBottom && _settings.BehaviorMode == CatBehaviorMode.Autonomous
            && !c.FreePinnedOnWindow && (!c.FreePinnedOnDesktop || c.AutoPlacedMiddleShelf) && !c.OnDesktopIcon && c.SocialRole == 0
            && c.State is not (CatAnimState.Grabbed or CatAnimState.Climb or CatAnimState.Panic or CatAnimState.PushSnow or CatAnimState.Petted or CatAnimState.Sleep or CatAnimState.Loaf))
        {
            c.LevelSwitchTimer -= dt;
            if (c.LevelSwitchTimer <= 0f)
            {
                c.LevelSwitchTimer = NextLevelSwitchDelay();
                if (TriggerTopBottomSwitch(c, s))
                    return;
            }
        }

        // Autonomous state machine
        c.StateTimer -= dt;
        bool onSnowWindow = SeasonEffectActive && _trackedSnow is SnowWindowInfo sWin && c.AttachedHwnd == sWin.Hwnd;

        if (c.State == CatAnimState.Panic)
        {
            float spd = 152f * s * speedMul;
            c.FootX += c.Facing * spd * dt;
            c.AnimPhase += dt * 22f * speedMul;
            if (onSnowWindow && _trackedSnow is SnowWindowInfo swP && _rng.NextDouble() < dt * 20.0)
                _snow.KickPuffAtScreen(c.FootX, swP.Left, c.Facing, 1);
            else if (_rng.NextDouble() < dt * 14.0)
                SpawnParticles(c, 2, 1);

            float minX = activeLedge.Left + 22f * s, maxX = activeLedge.Right - 22f * s;
            bool hitEdge = (c.Facing > 0 && c.FootX >= maxX) || (c.Facing < 0 && c.FootX <= minX);
            c.FootX = Math.Clamp(c.FootX, minX, maxX);
            if (c.AttachedHwnd != IntPtr.Zero) c.AttachedOffsetX = c.FootX - activeLedge.Left;
            if (hitEdge || c.StateTimer <= 0f) { c.State = CatAnimState.Idle; c.StateTimer = 0.55f; }
            return;
        }

        if (c.State == CatAnimState.PushSnow && onSnowWindow && _trackedSnow is SnowWindowInfo swPush)
        {
            c.Facing = c.SnowPushDir >= 0 ? 1 : -1;
            float spdLog = 52f * speedMul;
            c.FootX += c.Facing * spdLog * s * dt;
            c.AnimPhase += dt * 11f * speedMul;
            float catCol = _snow.ScreenToCol(c.FootX, swPush.Left);
            _snow.ScoopSnowAt(catCol, c.SnowPushDir, spdLog, dt, ref c.CarriedSnow, ref c.SnowballAngle);

            bool atEdge = (c.SnowPushDir > 0 && c.FootX >= activeLedge.Right - 24f * s)
                       || (c.SnowPushDir < 0 && c.FootX <= activeLedge.Left + 24f * s);
            if (c.AttachedHwnd != IntPtr.Zero) c.AttachedOffsetX = c.FootX - activeLedge.Left;
            if (atEdge)
            {
                c.FootX = Math.Clamp(c.FootX, activeLedge.Left + 24f * s, activeLedge.Right - 24f * s);
                _snow.LaunchSnowball(c.SnowPushDir, ref c.CarriedSnow, ref c.SnowballAngle);
                c.PushesSinceNap++;
                c.State = CatAnimState.Sit;
                c.StateTimer = 0.7f;
                SpawnParticles(c, 3, 2);
            }
            return;
        }

        if (c.WalkingToSnow && onSnowWindow && _trackedSnow is SnowWindowInfo swWalk && c.State == CatAnimState.Walk)
        {
            float approachOff = -c.SnowPushDir * 20f * s;
            float tx = Math.Clamp(_snow.ColToScreenX(c.SnowTargetCol, swWalk.Left) + approachOff, activeLedge.Left + 28f * s, activeLedge.Right - 28f * s);
            float dx = tx - c.FootX;
            c.AnimPhase += dt * 12.5f * speedMul;
            if (MathF.Abs(dx) <= 6f * s)
            {
                c.FootX = tx;
                c.WalkingToSnow = false;
                c.Facing = c.SnowPushDir >= 0 ? 1 : -1;
                c.CarriedSnow = 0f;
                c.SnowballAngle = 0f;
                c.State = CatAnimState.PushSnow;
                c.StateTimer = 10f;
            }
            else
            {
                c.Facing = dx >= 0 ? 1 : -1;
                c.FootX += MathF.Sign(dx) * 76f * s * speedMul * dt;
                if (c.AttachedHwnd != IntPtr.Zero) c.AttachedOffsetX = c.FootX - activeLedge.Left;
            }
            return;
        }

        if (c.State == CatAnimState.Walk)
        {
            // Never ping-pong/spin rapidly on narrow ledges (desktop icons or small mini shelf)!
            float margin = c.FreePinnedOnDesktop
                ? 14f * EffectiveScale
                : MathF.Min(22f * s, activeLedge.Width * 0.25f);
            float minWalkX = activeLedge.Left + margin;
            float maxWalkX = activeLedge.Right - margin;
            if (maxWalkX - minWalkX < 28f * s)
            {
                c.FootX = (activeLedge.Left + activeLedge.Right) * 0.5f;
                c.State = CatAnimState.Sit;
                c.StateTimer = 1.8f + (float)_rng.NextDouble() * 2.0f;
                return;
            }

            float paceMul = c.FreePinnedOnDesktop ? 0.52f : 1.0f;
            float step = c.WalkSpeedBase * speedMul * paceMul * dt;
            c.FootX += c.Facing * step;
            c.AnimPhase += dt * (c.FreePinnedOnDesktop ? 8.5f : 11.5f) * speedMul;

            if (c.FootX <= minWalkX)
            {
                c.FootX = minWalkX;
                c.Facing = 1;
                if (c.FreePinnedOnDesktop)
                {
                    c.State = CatAnimState.Sit;
                    c.StateTimer = 1.6f + (float)_rng.NextDouble() * 1.8f;
                }
            }
            else if (c.FootX >= maxWalkX)
            {
                c.FootX = maxWalkX;
                c.Facing = -1;
                if (c.FreePinnedOnDesktop)
                {
                    c.State = CatAnimState.Sit;
                    c.StateTimer = 1.6f + (float)_rng.NextDouble() * 1.8f;
                }
            }
            if (c.AttachedHwnd != IntPtr.Zero) c.AttachedOffsetX = c.FootX - activeLedge.Left;
        }
        else if (c.State == CatAnimState.Chase)
        {
            c.AnimPhase += dt * 16f * speedMul;
        }

        if (c.StateTimer <= 0f)
        {
            if (c.State == CatAnimState.Stretch && c.PendingNapAfterStretch)
            {
                c.PendingNapAfterStretch = false;
                c.State = CatAnimState.Sleep;
                c.StateTimer = 10f + (float)_rng.NextDouble() * 4f;
                return;
            }
            ChooseNextAutonomousState(c, activeLedge, s);
        }
    }

    private void UpdateChaseTarget(CatEntity c, float tx, float ty, WalkableLedge ledge, float dt, float s, float speedMul, bool isLaser)
    {
        float dx = tx - c.FootX;
        float dy = ty - (c.FootY - 12f * s);
        float absDx = MathF.Abs(dx);

        if (absDx > 24f * s)
        {
            c.Facing = dx >= 0 ? 1 : -1;
            float spd = (isLaser ? 165f : 112f) * s * speedMul;
            float m = MathF.Min(20f * s, ledge.Width * 0.25f);
            float lo = ledge.Left + m, hi = Math.Max(lo, ledge.Right - m);
            c.FootX = Math.Clamp(c.FootX + c.Facing * spd * dt, lo, hi);
            if (c.AttachedHwnd != IntPtr.Zero) c.AttachedOffsetX = c.FootX - ledge.Left;
            c.State = isLaser ? CatAnimState.Chase : CatAnimState.Walk;
            c.AnimPhase += dt * (isLaser ? 18f : 13f) * speedMul;
        }
        else
        {
            c.State = CatAnimState.Sit;
            if (isLaser && MathF.Abs(dy) < 42f * s && c.HoverCooldown <= 0f)
            {
                c.HoverCooldown = 1.1f;
                c.SquashX = 1.18f; c.SquashY = 0.84f;
                SpawnParticles(c, 3, 3);
                if (_settings.SoundEnabled) _audio.PlayBoop(_settings.SoundVolumePercent);
            }
        }

        // Hop toward higher window if laser/cursor is right above on another ledge!
        if (_settings.JumpOnWindows && ty < c.FootY - 75f * s && absDx < 220f * s && c.HoverCooldown <= 0f)
        {
            var upper = _tracker.Ledges.FirstOrDefault(l => l.Top < c.FootY - 50f * s && l.Top >= ty - 60f * s && tx >= l.Left && tx <= l.Right);
            if (upper.Hwnd != IntPtr.Zero || upper.IsTaskbar)
            {
                if (upper.Width > 0 && TryLaunchJumpToLedge(c, upper, Math.Clamp(tx, upper.Left + 24, upper.Right - 24)))
                    c.HoverCooldown = 1.4f;
            }
        }
    }

    private void CheckPropInteractions(CatEntity c, WalkableLedge ledge, float s)
    {
        if (c.State is CatAnimState.Sleep or CatAnimState.Loaf or CatAnimState.Grabbed) return;

        foreach (var p in _props.Values)
        {
            if (MathF.Abs(p.FootY - c.FootY) > 18f * s) continue;
            float dist = MathF.Abs(p.FootX - c.FootX);

            if (p.Kind == PropKind.YarnBall && dist < 34f * s && c.YarnBatCooldown <= 0f)
            {
                c.YarnBatCooldown = 1.8f;
                p.Vx = c.Facing * (180f + (float)_rng.NextDouble() * 140f) * s;
                p.Vy = -110f * s;
                p.IsGrounded = false;
                p.AttachedHwnd = IntPtr.Zero;
                SpawnParticles(c, 3, 2);
                if (_settings.SoundEnabled) _audio.PlayBoop(_settings.SoundVolumePercent);
            }
            else if (p.Kind == PropKind.FoodBowl && dist < 26f * s && c.NibbleCooldown <= 0f && c.State == CatAnimState.Walk)
            {
                c.NibbleCooldown = 18f;
                c.State = CatAnimState.Nibble;
                c.StateTimer = 2.6f;
                c.Facing = p.FootX >= c.FootX ? 1 : -1;
                SpawnParticles(c, 0, 1);
            }
            else if (p.Kind is PropKind.Cactus or PropKind.CoffeeCup && dist < 22f * s && c.PropBumpCooldown <= 0f && c.State == CatAnimState.Walk)
            {
                c.PropBumpCooldown = 4.5f;
                p.WobbleVel += c.Facing * 42f;
            }
        }
    }

    private void ChooseNextAutonomousState(CatEntity c, WalkableLedge activeLedge, float s)
    {
        bool justRested = c.State is CatAnimState.Sleep or CatAnimState.Loaf;
        float restFrac = Math.Clamp(_settings.RestRatioPercent / 100f, 0f, 1f);
        float durMul = PatiSettings.StateDurationMultiplier(_settings.StateDurationPreset);

        // SnowCat behavior: if perched on the snow-covered active window ledge and snow piled up, sweep it into a snowball!
        if (SeasonEffectActive && !c.FreePinnedOnWindow && _trackedSnow is SnowWindowInfo sw && c.AttachedHwnd == sw.Hwnd && !justRested && restFrac < 0.92f)
        {
            if (c.PushesSinceNap < 3 && _snow.FindBestSnowTarget(_snow.ScreenToCol(c.FootX, sw.Left), out int tCol, out int pDir))
            {
                c.SnowTargetCol = tCol;
                c.SnowPushDir = pDir;
                c.WalkingToSnow = true;
                c.State = CatAnimState.Walk;
                c.StateTimer = 8f * MathF.Min(durMul, 2f);
                return;
            }
            if (c.PushesSinceNap >= 3)
            {
                c.PushesSinceNap = 0;
                c.State = CatAnimState.Loaf;
                c.StateTimer = (9f + (float)_rng.NextDouble() * 6f) * durMul;
                return;
            }
        }

        // Playful desktop-icon parkour! Scaled gently by how active the user wants the cat to be.
        if (_settings.JumpOnDesktopIcons && !c.FreePinnedOnWindow && !c.FreePinnedOnDesktop && !c.OnSnowInsideTop && restFrac < 0.92f)
        {
            var iconCandidates = _tracker.Ledges.Where(l =>
                l.IsDesktopIcon &&
                MathF.Sqrt((l.Left - c.FootX) * (l.Left - c.FootX) + (l.Top - c.FootY) * (l.Top - c.FootY)) is > 28f and < 680f).ToList();
            double iconProb = (c.OnDesktopIcon ? 0.68 : 0.45) * (1.0 - restFrac * 0.80);
            if (iconCandidates.Count > 0 && _rng.NextDouble() < iconProb)
            {
                var pick = iconCandidates[_rng.Next(iconCandidates.Count)];
                float tx = (pick.Left + pick.Right) * 0.5f;
                if (TryLaunchJumpToLedge(c, pick, tx))
                {
                    c.OnDesktopIcon = false;
                    return;
                }
            }
        }

        // Actively hop/climb across bottom, MIDDLE (real windows OR cozy auto middle shelves!), and top (max 1 cat!).
        // Keep user-placed window/desktop-shelf cats calmly where placed and tone down jumps at high rest ratios.
        bool userLocked = c.FreePinnedOnWindow || (c.FreePinnedOnDesktop && !c.AutoPlacedMiddleShelf);
        double baseJumpProb = userLocked ? 0.0 : (c.AutoPlacedMiddleShelf ? 0.14 : (c.OnSnowInsideTop ? 0.24 : (justRested ? 0.36 : 0.26)));
        double jumpProb = baseJumpProb * (1.0 - restFrac * 0.85);
        if (_settings.JumpOnWindows && _rng.NextDouble() < jumpProb)
        {
            int topCats = CountCatsAtTop(c, s);
            // Strongly bias toward middle floors (real middle windows OR cozy temporary shelves!) when top already has a cat or on coin flip!
            if (!c.AutoPlacedMiddleShelf && (topCats >= 1 || _rng.NextDouble() < 0.60) && TrySendToMiddleFloor(c, s))
                return;

            var candidates = _tracker.Ledges.Where(l =>
                (l.Hwnd != c.AttachedHwnd || l.IsTaskbar != activeLedge.IsTaskbar) &&
                l.Width >= 90 &&
                MathF.Abs(l.Top - c.FootY) > 26f * s &&
                (!l.IsInsideTop || topCats == 0) &&
                (l.IsInsideTop || MathF.Abs(l.Top - c.FootY) < 420f * s))
                .OrderBy(l => CountCatsOnLedge(l, c, s))
                .ThenBy(l => l.IsInsideTop ? 1 : 0)
                .ThenBy(_ => _rng.Next(3))
                .ToList();

            if (candidates.Count > 0)
            {
                var pick = candidates[0];
                c.FreePinnedOnDesktop = false;
                c.AutoPlacedMiddleShelf = false;
                c.PendingAutoMiddleShelf = false;
                float nearEdgeX = MathF.Abs(pick.Left - c.FootX) < MathF.Abs(pick.Right - c.FootX) ? pick.Left + 24f * s : pick.Right - 24f * s;
                // Climb straight up if a floating window edge is slightly higher OR if climbing up to a maximized tab bar!
                if (pick.Top < c.FootY - 26f * s && (pick.IsInsideTop || (pick.Top > c.FootY - 220f * s && MathF.Abs(nearEdgeX - c.FootX) < 68f * s)))
                {
                    if (pick.IsInsideTop)
                        c.FootX = Math.Clamp(c.FootX, pick.Left + 36f * s, pick.Right - 36f * s);
                    else
                        c.FootX = nearEdgeX;
                    c.AttachedHwnd = pick.Hwnd;
                    c.OnSnowInsideTop = pick.IsInsideTop;
                    c.FreePinnedOnWindow = false;
                    c.AttachedOffsetX = pick.Hwnd != IntPtr.Zero ? c.FootX - pick.Left : 0;
                    c.ClimbTargetY = pick.Top;
                    c.IsGrounded = false;
                    c.State = CatAnimState.Climb;
                    c.StateTimer = 5.0f;
                    return;
                }
                float tx = PickPreferredX(pick.Left + 34f * s, Math.Max(pick.Left + 34f * s, pick.Right - 34f * s), c.Index % 2 == 0 ? 1 : -1);
                if (MathF.Abs(tx - c.FootX) < 520f * s && TryLaunchJumpToLedge(c, pick, tx))
                    return;
            }
        }

        // After waking from a nap: stretch gracefully or take a calm stroll (unless super sleepy!)
        if (justRested)
        {
            if (restFrac >= 0.85f && _rng.NextDouble() < 0.60)
            {
                c.State = _rng.NextDouble() < 0.65 ? CatAnimState.Sleep : CatAnimState.Loaf;
                c.StateTimer = (14f + (float)_rng.NextDouble() * 14f) * durMul;
            }
            else if (_rng.NextDouble() < 0.45)
            {
                c.State = CatAnimState.Stretch;
                c.StateTimer = 1.8f;
            }
            else
            {
                c.State = CatAnimState.Walk;
                c.StateTimer = (4.0f + (float)_rng.NextDouble() * 5.0f) * durMul;
                c.Facing = _rng.Next(2) == 0 ? 1 : -1;
            }
            return;
        }

        // User-controlled natural rhythm: RestRatioPercent (0..100) + StateDurationPreset (0.6x..3x)
        double roll = _rng.NextDouble();
        double sleepProb = restFrac * 0.55;
        double loafProb = restFrac * 0.45;
        double activeFrac = 1.0 - restFrac;
        double walkProb = activeFrac * 0.62;
        double sitProb = activeFrac * 0.25;

        if (roll < sleepProb)
        {
            c.State = CatAnimState.Sleep;
            c.StateTimer = (14.0f + (float)_rng.NextDouble() * 14.0f) * durMul;
        }
        else if (roll < sleepProb + loafProb)
        {
            c.State = CatAnimState.Loaf;
            c.StateTimer = (10.0f + (float)_rng.NextDouble() * 10.0f) * durMul;
        }
        else if (roll < sleepProb + loafProb + walkProb)
        {
            c.State = CatAnimState.Walk;
            c.StateTimer = (4.0f + (float)_rng.NextDouble() * 5.0f) * durMul;
            // Gently steer cats back toward the left/right edges when inside the middle of a wide ledge!
            var wa = _tracker.GetTargetScreen().WorkingArea;
            bool inMiddle = c.FootX > wa.Left + wa.Width * 0.28f && c.FootX < wa.Right - wa.Width * 0.28f;
            if (!c.FreePinnedOnWindow && !c.FreePinnedOnDesktop && inMiddle && activeLedge.Width >= wa.Width * 0.45f
                && _rng.Next(100) < _settings.EdgePreferencePercent)
            {
                c.Facing = c.FootX < wa.Left + wa.Width * 0.5f ? -1 : 1;
            }
            else if (_rng.NextDouble() < 0.45)
            {
                c.Facing = -c.Facing;
            }
        }
        else if (roll < sleepProb + loafProb + walkProb + sitProb)
        {
            c.State = CatAnimState.Sit;
            c.StateTimer = (4.0f + (float)_rng.NextDouble() * 5.0f) * durMul;
        }
        else
        {
            c.State = CatAnimState.Stretch;
            c.StateTimer = 1.8f;
        }
    }

    private bool TryLaunchJumpToLedge(CatEntity c, WalkableLedge target, float tx, float maxFlightSec = 2.2f)
    {
        float s = _dpiScale;
        float g = Gravity * s;
        float dy = target.Top - c.FootY;
        float dx = tx - c.FootX;
        float apex = MathF.Min(0f, dy) - (58f + MathF.Min(65f, MathF.Abs(dy) * 0.25f)) * s;
        float vy0 = -MathF.Sqrt(MathF.Max(1000f, 2f * g * (-apex)));
        float tUp = -vy0 / g;
        float drop = MathF.Max(4f, target.Top - (c.FootY + apex));
        float tDown = MathF.Sqrt(2f * drop / g);
        float totalT = tUp + tDown;
        if (totalT < 0.15f || totalT > maxFlightSec) return false;

        c.Vx = dx / totalT;
        c.Vy = vy0;
        c.Facing = dx >= 0 ? 1 : -1;
        c.AttachedHwnd = IntPtr.Zero;
        c.OnDesktopIcon = false;
        c.IsGrounded = false;
        c.SquashX = 0.84f;
        c.SquashY = 1.18f;
        c.State = CatAnimState.Jump;
        c.StateTimer = totalT + 0.5f;
        return true;
    }

    private string GetShelfMonitorKey() => _targetDeviceName ?? _tracker.GetTargetScreen().DeviceName;

    private void SaveDesktopShelves(bool saveToDisk)
    {
        _settings.MonitorShelves ??= new();
        string key = GetShelfMonitorKey();
        string? existingKey = _settings.MonitorShelves.Keys
            .FirstOrDefault(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));

        var items = new List<SavedShelfPlacement>();
        foreach (var c in _cats)
        {
            if (c.FreePinnedOnDesktop && !c.AutoPlacedMiddleShelf)
            {
                items.Add(new SavedShelfPlacement
                {
                    CatIndex = c.Index,
                    CenterX = c.DesktopShelfCenterX,
                    Y = c.DesktopShelfY
                });
            }
        }

        if (items.Count == 0)
        {
            if (existingKey is not null) _settings.MonitorShelves.Remove(existingKey);
        }
        else
        {
            _settings.MonitorShelves[existingKey ?? key] = items;
        }

        if (saveToDisk) _settings.Save();
    }

    private void SavePropPlacements()
    {
        var list = GetMyPropList();
        list.Clear();
        foreach (var kv in _props)
        {
            list.Add(new PropPlacement
            {
                Kind = kv.Key,
                Enabled = true,
                ScreenX = kv.Value.FootX,
                ScreenY = kv.Value.FootY,
                FreePinned = kv.Value.FreePinned,
                Initialized = true
            });
        }
        SaveDesktopShelves(saveToDisk: false);
        _settings.Save();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stop = true;
        _pacerThread?.Join(300);
        if (_winEventHook != IntPtr.Zero)
        {
            try { UnhookWinEvent(_winEventHook); } catch (Exception ex) { PatiLog.Warn("DesktopWorld.UnhookWinEvent", ex); }
            _winEventHook = IntPtr.Zero;
        }
        if (_timerPeriodActive)
        {
            try { timeEndPeriod(1); } catch (Exception ex) { PatiLog.Warn("DesktopWorld.timeEndPeriod", ex); }
            _timerPeriodActive = false;
        }
        SavePropPlacements();
        _snow.Detach();
        _snowWin?.Dispose();
        foreach (var c in _cats) c.Dispose();
        _cats.Clear();
        foreach (var p in _props.Values) p.Dispose();
        _props.Clear();
        _laserWin?.Dispose();
        _pump.Dispose();
    }
}
