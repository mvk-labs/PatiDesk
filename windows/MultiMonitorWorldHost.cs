using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PatiDesk;

/// <summary>
/// Manages one independent DesktopWorldController per connected monitor, sharing a
/// single DwmFlush VSync frame pacer thread so multi-monitor rigs stay ultra-smooth at low CPU.
/// Hot-plug/unplug safe via SystemEvents.DisplaySettingsChanged.
/// </summary>
public sealed class MultiMonitorWorldHost : IDisposable
{
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint uPeriod);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint uPeriod);

    private readonly PatiSettings _settings;
    private readonly Action<Point, int?> _onRequestContextMenu;
    private readonly Control _uiMarshal;
    private readonly List<DesktopWorldController> _worlds = new();
    private volatile DesktopWorldController[] _worldsSnapshot = Array.Empty<DesktopWorldController>();
    private readonly object _worldsLock = new();
    private readonly Thread _pacerThread;
    private volatile bool _stop;
    private bool _timerPeriodActive;
    private int _monitorHz = 60;
    private bool _disposed;

    public int ActiveWorldCount => _worldsSnapshot.Length;

    public MultiMonitorWorldHost(PatiSettings settings, Action<Point, int?> onRequestContextMenu)
    {
        _settings = settings;
        _onRequestContextMenu = onRequestContextMenu;

        // Lightweight hidden message target so DisplaySettingsChanged always marshals onto the WinForms UI thread.
        _uiMarshal = new Control();
        _ = _uiMarshal.Handle;

        SyncMonitorWorlds();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        try { timeBeginPeriod(1); _timerPeriodActive = true; } catch (Exception ex) { PatiLog.Warn("MultiMonitor.timeBeginPeriod", ex); }
        _pacerThread = new Thread(PacerLoop)
        {
            IsBackground = true,
            Name = "PatiDesk.MultiMonitorPacer",
            Priority = ThreadPriority.AboveNormal
        };
        _pacerThread.Start();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (_disposed || _uiMarshal.IsDisposed) return;
        try
        {
            _uiMarshal.BeginInvoke(() =>
            {
                if (_disposed) return;
                SyncMonitorWorlds();
                foreach (var w in _worldsSnapshot)
                    w.RefreshDisplayMetrics();
            });
        }
        catch (Exception ex) { PatiLog.Warn("OnDisplaySettingsChanged", ex); }
    }

    public void SyncMonitorWorlds()
    {
        var primary = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        var desiredScreens = _settings.EnableAllMonitors
            ? Screen.AllScreens
            : new[] { primary };
        var desiredSet = desiredScreens
            .Select(s => s.DeviceName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        lock (_worldsLock)
        {
            // Dispose worlds whose monitor was disconnected or disabled
            for (int i = _worlds.Count - 1; i >= 0; i--)
            {
                var w = _worlds[i];
                if (w.TargetDeviceName is null || !desiredSet.Contains(w.TargetDeviceName))
                {
                    w.Dispose();
                    _worlds.RemoveAt(i);
                }
            }

            // Spawn independent worlds for new monitors
            foreach (var scr in desiredScreens)
            {
                bool exists = _worlds.Any(w => string.Equals(w.TargetDeviceName, scr.DeviceName, StringComparison.OrdinalIgnoreCase));
                if (!exists)
                {
                    bool isPrim = string.Equals(scr.DeviceName, primary.DeviceName, StringComparison.OrdinalIgnoreCase);
                    var world = new DesktopWorldController(
                        _settings,
                        _onRequestContextMenu,
                        targetDeviceName: scr.DeviceName,
                        isPrimaryMonitor: isPrim,
                        useExternalPacer: true);
                    world.OnRequestScaleDelta = (dev, delta) => AdjustScaleForMonitor(dev ?? world.TargetDeviceName, delta);
                    _worlds.Add(world);
                }
            }

            _worldsSnapshot = _worlds.ToArray();
            _monitorHz = _worldsSnapshot.Length > 0
                ? _worldsSnapshot.Max(w => w.MonitorRefreshHz)
                : 60;
        }
    }

    private void PacerLoop()
    {
        long vsync = 0;
        var sw = Stopwatch.StartNew();
        double nextMs = sw.Elapsed.TotalMilliseconds;

        while (!_stop)
        {
            var worlds = _worldsSnapshot;
            bool anyFast = false;
            if (!_settings.Hidden && !_settings.Paused)
            {
                for (int i = 0; i < worlds.Length; i++)
                {
                    if (worlds[i].WantsFastTick) { anyFast = true; break; }
                }
            }

            if (!anyFast)
            {
                // Keep waking gently so fullscreen exit / resume responds promptly across every monitor!
                Thread.Sleep(120);
                for (int i = 0; i < worlds.Length; i++)
                    worlds[i].RequestTickPost();
                nextMs = sw.Elapsed.TotalMilliseconds;
                continue;
            }

            // Smart idle pacing: drop from high-Hz DwmFlush (e.g. 165 Hz) to ~30 Hz when every cat is resting!
            int desired = _settings.TargetFps;
            bool anyHighRefresh = false;
            if (desired <= 0)
            {
                for (int i = 0; i < worlds.Length; i++)
                {
                    if (worlds[i].NeedsHighRefresh) { anyHighRefresh = true; break; }
                }
                if (!anyHighRefresh)
                {
                    Thread.Sleep(33);
                    for (int i = 0; i < worlds.Length; i++)
                        worlds[i].RequestTickPost();
                    nextMs = sw.Elapsed.TotalMilliseconds;
                    continue;
                }
            }

            int hz = Math.Max(30, _monitorHz);
            int target = desired <= 0 ? hz : Math.Clamp(desired, 15, 240);

            if (desired <= 0 || (hz % target == 0 && hz / target is >= 1 and <= 4))
            {
                int div = desired <= 0 ? 1 : Math.Max(1, hz / target);
                if (DwmFlush() == 0)
                {
                    vsync++;
                    if (vsync % div != 0) continue;
                    for (int i = 0; i < worlds.Length; i++)
                        worlds[i].RequestTickPost();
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

            for (int i = 0; i < worlds.Length; i++)
                worlds[i].RequestTickPost();
        }
    }

    public void ApplySettings()
    {
        _settings.Normalize();
        SyncMonitorWorlds();
        foreach (var w in _worldsSnapshot)
            w.ApplySettings();
    }

    public float GetScaleForMonitor(string? deviceName) => _settings.GetScaleForMonitor(deviceName);

    public void AdjustScale(float deltaPercent) => SetScale(_settings.ScalePercent + deltaPercent, saveNow: true);

    public void SetScale(float percent, bool saveNow = true)
    {
        float clamped = Math.Clamp(MathF.Round(percent), 55f, 180f);
        _settings.ScalePercent = clamped;
        foreach (var scr in Screen.AllScreens)
            _settings.SetScaleForMonitor(scr.DeviceName, clamped, scr.Primary);
        if (saveNow) _settings.Save();
        foreach (var w in _worldsSnapshot)
            w.ApplyScaleRefresh();
    }

    public void AdjustScaleForMonitor(string? deviceName, float deltaPercent)
        => SetScaleForMonitor(deviceName, _settings.GetScaleForMonitor(deviceName) + deltaPercent, saveNow: true);

    public void SetScaleForMonitor(string? deviceName, float percent, bool saveNow = true)
    {
        if (string.IsNullOrEmpty(deviceName))
        {
            SetScale(percent, saveNow);
            return;
        }
        var primary = Screen.PrimaryScreen;
        bool isPrim = primary is not null && string.Equals(primary.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase);
        _settings.SetScaleForMonitor(deviceName, percent, isPrim);
        if (saveNow) _settings.Save();
        foreach (var w in _worldsSnapshot)
        {
            if (string.Equals(w.TargetDeviceName, deviceName, StringComparison.OrdinalIgnoreCase))
                w.ApplyScaleRefresh();
        }
    }

    public void SummonAllCats()
    {
        foreach (var w in _worldsSnapshot) w.SummonAllCats();
    }

    public void PetAllCats()
    {
        foreach (var w in _worldsSnapshot) w.PetAllCats();
    }

    public void JumpAllCats()
    {
        foreach (var w in _worldsSnapshot) w.JumpAllCats();
    }

    public void ToggleSleepAllCats()
    {
        foreach (var w in _worldsSnapshot) w.ToggleSleepAllCats();
    }

    public void ThrowYarnBall()
    {
        if (!_settings.EnableYarn)
        {
            _settings.EnableYarn = true;
            _settings.Save();
            ApplySettings();
        }
        foreach (var w in _worldsSnapshot) w.ThrowYarnBall();
    }

    public void ResetPropsToNiceSpots()
    {
        foreach (var w in _worldsSnapshot) w.ResetPropsToNiceSpots();
    }

    public void ClearSnow()
    {
        foreach (var w in _worldsSnapshot) w.ClearSnow();
    }

    public void TriggerSnowBurstOnAll()
    {
        foreach (var w in _worldsSnapshot) w.TriggerSnowBurstOnAll();
    }

    public void JumpToNearestIcon()
    {
        foreach (var w in _worldsSnapshot) w.JumpToNearestIcon();
    }

    public void TriggerCatsPlay()
    {
        bool changed = false;
        if (_settings.ActiveCatCount < 2)
        {
            _settings.ActiveCatCount = 2;
            changed = true;
        }
        if (!_settings.CatsPlayTogether)
        {
            _settings.CatsPlayTogether = true;
            changed = true;
        }
        if (changed)
        {
            _settings.Save();
            ApplySettings();
        }
        foreach (var w in _worldsSnapshot) w.TriggerCatsPlay();
    }

    public void SwitchLevelNow()
    {
        foreach (var w in _worldsSnapshot) w.SwitchLevelNow();
    }

    public void TestMeow()
    {
        var worlds = _worldsSnapshot;
        if (worlds.Length > 0) worlds[0].TestMeow();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _stop = true;
        _pacerThread.Join(350);
        if (_timerPeriodActive)
        {
            try { timeEndPeriod(1); } catch (Exception ex) { PatiLog.Warn("MultiMonitor.timeEndPeriod", ex); }
            _timerPeriodActive = false;
        }
        lock (_worldsLock)
        {
            foreach (var w in _worlds) w.Dispose();
            _worlds.Clear();
            _worldsSnapshot = Array.Empty<DesktopWorldController>();
        }
        _uiMarshal.Dispose();
    }
}
