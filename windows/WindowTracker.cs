using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace PatiDesk;

public readonly record struct WalkableLedge(IntPtr Hwnd, int Left, int Right, int Top, bool IsTaskbar, bool IsInsideTop = false, bool IsDesktopIcon = false)
{
    public int Width => Right - Left;
}

public readonly record struct SnowWindowInfo(
    IntPtr Hwnd,
    int Left,
    int Top,
    int Width,
    int Height,
    int MonitorTop,
    bool IsMaximized,
    bool IsFullscreen)
{
    public int Right => Left + Width;
}

/// <summary>
/// Occlusion-aware Windows 11 window title-bar and taskbar ledge tracker using
/// DWMWA_EXTENDED_FRAME_BOUNDS + DWMWA_CLOAKED so cats walk exactly along visible edges!
/// </summary>
public sealed class WindowTracker
{
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int DWMWA_CLOAKED = 14;
    private const int GWL_EXSTYLE = -20;
    private const int GWL_STYLE = -16;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const long WS_EX_NOACTIVATE = 0x08000000;
    private const long WS_EX_TRANSPARENT = 0x00000020;
    private const long WS_POPUP = 0x80000000;
    private const long WS_CAPTION = 0x00C00000;
    private const long WS_THICKFRAME = 0x00040000;
    private const uint GW_OWNER = 4;
    private const uint GA_ROOT = 2;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT pt);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    private const uint LVM_GETITEMCOUNT = 0x1004;
    private const uint LVM_GETITEMRECT = 0x100E;
    private const int LVIR_ICON = 1;
    private const uint PROCESS_VM_OPERATION = 0x0008;
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_VM_WRITE = 0x0020;
    private const uint MEM_COMMIT_RESERVE = 0x3000;
    private const uint MEM_RELEASE = 0x8000;
    private const uint PAGE_READWRITE = 0x04;

    [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string cls, string? name);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern IntPtr VirtualAllocEx(IntPtr proc, IntPtr addr, nuint size, uint allocType, uint protect);
    [DllImport("kernel32.dll")] private static extern bool VirtualFreeEx(IntPtr proc, IntPtr addr, nuint size, uint freeType);
    [DllImport("kernel32.dll")] private static extern bool WriteProcessMemory(IntPtr proc, IntPtr addr, byte[] buffer, nuint size, out nuint written);
    [DllImport("kernel32.dll")] private static extern bool ReadProcessMemory(IntPtr proc, IntPtr addr, byte[] buffer, nuint size, out nuint read);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private readonly List<WalkableLedge> _ledges = new();
    private readonly List<Rectangle> _rawDesktopIcons = new();
    private readonly Dictionary<IntPtr, Rectangle> _windowRects = new();
    private long _lastIconScanTick;

    public string? TargetDeviceName { get; set; }

    public Screen GetTargetScreen()
    {
        if (!string.IsNullOrEmpty(TargetDeviceName))
        {
            foreach (var scr in Screen.AllScreens)
                if (string.Equals(scr.DeviceName, TargetDeviceName, StringComparison.OrdinalIgnoreCase))
                    return scr;
        }
        return Screen.PrimaryScreen ?? Screen.AllScreens[0];
    }

    public IReadOnlyList<WalkableLedge> Ledges => _ledges;
    public int RawDesktopIconCount => _rawDesktopIcons.Count;
    public int VisibleDesktopIconCount => _ledges.Count(l => l.IsDesktopIcon);

    public bool IsDesktopIconVisible(float x, float y)
    {
        foreach (var l in _ledges)
        {
            if (l.IsDesktopIcon && MathF.Abs(l.Top - y) <= 6f && x >= l.Left - 14 && x <= l.Right + 14)
                return true;
        }
        return false;
    }

    private void RefreshDesktopIconsCache()
    {
        long now = Environment.TickCount64;
        if (_rawDesktopIcons.Count > 0 && now - _lastIconScanTick < 2200) return;
        _lastIconScanTick = now;
        _rawDesktopIcons.Clear();

        try
        {
            IntPtr defView = IntPtr.Zero;
            IntPtr progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero) defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (defView == IntPtr.Zero)
            {
                EnumWindows((h, _) =>
                {
                    IntPtr dv = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (dv != IntPtr.Zero) { defView = dv; return false; }
                    return true;
                }, IntPtr.Zero);
            }
            IntPtr lv = defView != IntPtr.Zero ? FindWindowEx(defView, IntPtr.Zero, "SysListView32", "FolderView") : IntPtr.Zero;
            if (lv == IntPtr.Zero || !IsWindowVisible(lv)) return;

            int count = (int)SendMessage(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero);
            if (count <= 0) return;
            count = Math.Min(count, 160);

            GetWindowThreadProcessId(lv, out uint explorerPid);
            if (explorerPid == 0) return;
            if (!GetWindowRect(lv, out var wr)) return;

            IntPtr proc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, explorerPid);
            if (proc == IntPtr.Zero) return;
            IntPtr remoteMem = IntPtr.Zero;
            try
            {
                remoteMem = VirtualAllocEx(proc, IntPtr.Zero, 64, MEM_COMMIT_RESERVE, PAGE_READWRITE);
                if (remoteMem == IntPtr.Zero) return;
                byte[] buf = new byte[16];
                for (int i = 0; i < count; i++)
                {
                    Array.Clear(buf, 0, 16);
                    BitConverter.GetBytes(LVIR_ICON).CopyTo(buf, 0);
                    if (!WriteProcessMemory(proc, remoteMem, buf, 16, out _)) break;
                    if (SendMessage(lv, LVM_GETITEMRECT, (IntPtr)i, remoteMem) == IntPtr.Zero) continue;
                    if (!ReadProcessMemory(proc, remoteMem, buf, 16, out _)) continue;
                    int l = BitConverter.ToInt32(buf, 0);
                    int t = BitConverter.ToInt32(buf, 4);
                    int r = BitConverter.ToInt32(buf, 8);
                    int b = BitConverter.ToInt32(buf, 12);
                    int w = r - l, h = b - t;
                    if (w is >= 24 and <= 240 && h is >= 24 and <= 240)
                        _rawDesktopIcons.Add(Rectangle.FromLTRB(wr.Left + l, wr.Top + t, wr.Left + r, wr.Top + b));
                }
            }
            finally
            {
                if (remoteMem != IntPtr.Zero) VirtualFreeEx(proc, remoteMem, 0, MEM_RELEASE);
                CloseHandle(proc);
            }
        }
        catch (Exception ex) { PatiLog.Warn("RefreshDesktopIconsCache", ex); }
    }

    public bool IsWindowEdgeVisible(IntPtr hwnd, float x, out WalkableLedge visibleLedge)
    {
        visibleLedge = default;
        if (hwnd == IntPtr.Zero) return false;
        foreach (var l in _ledges)
        {
            if (l.Hwnd == hwnd && x >= l.Left - 14 && x <= l.Right + 14)
            {
                visibleLedge = l;
                return true;
            }
        }
        return false;
    }

    public bool TryGetActiveWindowForSnow(out SnowWindowInfo info)
    {
        info = default;
        bool scoped = !string.IsNullOrEmpty(TargetDeviceName);
        var targetBounds = scoped ? GetTargetScreen().Bounds : Rectangle.Empty;

        IntPtr fg = GetForegroundWindow();
        if (TryInspectSnowWindow(fg, out var fgInfo))
        {
            if (!scoped || targetBounds.Contains(fgInfo.Left + fgInfo.Width / 2, fgInfo.Top + fgInfo.Height / 2))
            {
                info = fgInfo;
                return true;
            }
        }

        if (!scoped) return false;

        // Multi-monitor: when foreground app is on another monitor, track the topmost visible window on THIS monitor!
        SnowWindowInfo found = default;
        bool ok = false;
        EnumWindows((hwnd, _) =>
        {
            if (!TryInspectSnowWindow(hwnd, out var candidate)) return true;
            int cx = candidate.Left + candidate.Width / 2;
            int cy = candidate.Top + candidate.Height / 2;
            if (targetBounds.Contains(cx, cy))
            {
                found = candidate;
                ok = true;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        if (ok) { info = found; return true; }
        return false;
    }

    public bool TryGetSnowWindowByHwnd(IntPtr hwnd, out SnowWindowInfo info)
        => TryInspectSnowWindow(hwnd, out info);

    public bool TryGetSnowWindowAtPoint(int screenX, int screenY, out SnowWindowInfo info)
    {
        info = default;
        IntPtr hit = WindowFromPoint(new POINT { X = screenX, Y = screenY });
        if (hit == IntPtr.Zero) return false;
        IntPtr root = GetAncestor(hit, GA_ROOT);
        return TryInspectSnowWindow(root, out info);
    }

    private bool TryInspectSnowWindow(IntPtr hwnd, out SnowWindowInfo info)
    {
        info = default;
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd))
            return false;

        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == _ownPid) return false;

        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;

        if (GetWindow(hwnd, GW_OWNER) != IntPtr.Zero)
            return false;

        long ex = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
        if ((ex & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT)) != 0)
            return false;

        long style = GetWindowLongPtr64(hwnd, GWL_STYLE).ToInt64();
        if ((style & WS_POPUP) != 0 && (style & WS_CAPTION) == 0 && (style & WS_THICKFRAME) == 0)
            return false;

        string cls = GetClass(hwnd);
        if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW"
            or "#32768" or "#32770" or "tooltips_class32"
            or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland"
            or "Xaml_WindowedPopupClass" or "Windows.UI.Core.CoreWindow"
            or "MultitaskingViewFrame" or "TaskListThumbnailWnd")
            return false;

        if (!TryGetFrameRect(hwnd, out var r) || r.Width < 300 || r.Height < 180)
            return false;

        bool isZoomed = IsZoomed(hwnd);
        var scr = Screen.FromHandle(hwnd).Bounds;
        bool isFullscreen = false;
        if (!isZoomed && GetWindowRect(hwnd, out var raw))
        {
            var inter = Rectangle.Intersect(Rectangle.FromLTRB(raw.Left, raw.Top, raw.Right, raw.Bottom), scr);
            long area = (long)inter.Width * inter.Height;
            long total = (long)scr.Width * scr.Height;
            if (total > 0 && area >= total * 0.97)
                isFullscreen = true;
        }

        info = new SnowWindowInfo(hwnd, r.Left, r.Top, r.Width, r.Height, scr.Top, isZoomed, isFullscreen);
        return true;
    }

    public bool TryGetWindowTopBounds(IntPtr hwnd, out Rectangle bounds)
    {
        bounds = Rectangle.Empty;
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd))
            return false;
        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;
        if (!TryGetFrameRect(hwnd, out bounds)) return false;
        return bounds.Width >= 140 && bounds.Height >= 60;
    }

    public bool IsCoveredByFullscreen()
    {
        if (string.IsNullOrEmpty(TargetDeviceName))
            return IsWindowFullscreenOnScreen(GetForegroundWindow(), null);

        var targetScr = GetTargetScreen();
        var targetBounds = targetScr.Bounds;
        bool covered = false;
        EnumWindows((hwnd, _) =>
        {
            if (IsWindowFullscreenOnScreen(hwnd, targetBounds))
            {
                covered = true;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return covered;
    }

    private bool IsWindowFullscreenOnScreen(IntPtr hwnd, Rectangle? fixedBounds)
    {
        if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return false;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == _ownPid) return false;

        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;

        long ex = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
        if ((ex & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT)) != 0)
            return false;

        string cls = GetClass(hwnd);
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
            or "MultitaskingViewFrame" or "TaskListThumbnailWnd" or "Windows.UI.Core.CoreWindow"
            or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland"
            or "XamlExplorerHostIslandWindow" or "EdgeUiInputTopWndClass")
            return false;

        // Only hide for TRUE borderless/exclusive fullscreen apps/games/videos covering the taskbar too!
        // Normal maximized Chrome/VS Code/WhatsApp windows keep the taskbar visible, so the cat stays!
        if (IsZoomed(hwnd)) return false;
        if (!TryGetFrameRect(hwnd, out var wr)) return false;
        var screen = fixedBounds ?? Screen.FromHandle(hwnd).Bounds;
        var inter = Rectangle.Intersect(wr, screen);
        long area = (long)inter.Width * inter.Height;
        long total = (long)screen.Width * screen.Height;
        return total > 0 && area >= total * 0.97;
    }

    public void Refresh(bool includeAppWindows, float dpiScale = 1.25f, float insideTopOffsetPx = -1f, bool includeDesktopIcons = true)
    {
        _ledges.Clear();
        _windowRects.Clear();

        bool scoped = !string.IsNullOrEmpty(TargetDeviceName);
        var targetScr = GetTargetScreen();
        var targetBounds = targetScr.Bounds;
        var targetWa = targetScr.WorkingArea;

        // Emit taskbar top edge(s): scoped to target monitor in multi-monitor mode!
        if (scoped)
        {
            _ledges.Add(new WalkableLedge(IntPtr.Zero, targetWa.Left + 8, targetWa.Right - 8, targetWa.Bottom, IsTaskbar: true));
        }
        else
        {
            foreach (var scr in Screen.AllScreens)
            {
                var wa = scr.WorkingArea;
                _ledges.Add(new WalkableLedge(IntPtr.Zero, wa.Left + 8, wa.Right - 8, wa.Bottom, IsTaskbar: true));
            }
        }

        var occluders = new List<Rectangle>();
        if (includeAppWindows || includeDesktopIcons)
        {
            int insideTopOff = insideTopOffsetPx > 0f
                ? (int)MathF.Round(insideTopOffsetPx)
                : (int)MathF.Round(SnowWindowEngine.ComputeInsideTopOffsetPx(dpiScale, 100f));
            EnumWindows((hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == _ownPid) return true;

                if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                    return true;

                string cls = GetClass(hwnd);
                if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
                    or "Windows.UI.Core.CoreWindow" or "MultitaskingViewFrame" or "TaskListThumbnailWnd"
                    or "TopLevelWindowForOverflowXamlIsland" or "XamlExplorerHostIslandWindow"
                    or "EdgeUiInputTopWndClass" or "DummyDWMListenerWindow")
                    return true;

                long ex = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
                if ((ex & (WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT)) != 0) return true;
                if ((ex & WS_EX_NOACTIVATE) != 0 && cls != "ApplicationFrameWindow") return true;

                if (!TryGetFrameRect(hwnd, out var r)) return true;
                if (r.Width < 160 || r.Height < 90) return true;

                _windowRects[hwnd] = r;

                if (includeAppWindows && (!scoped || targetBounds.IntersectsWith(r)))
                {
                    var scr = scoped ? targetScr : Screen.FromRectangle(r);
                    bool zoomed = IsZoomed(hwnd);
                    bool nearTop = (r.Top - scr.WorkingArea.Top) < (int)MathF.Round(SnowWindowEngine.TopHeightLogical * dpiScale);
                    bool insideTop = zoomed || nearTop;
                    int ledgeY = insideTop ? (r.Top + insideTopOff) : r.Top;

                    if (ledgeY >= scr.WorkingArea.Top + 28 && ledgeY <= scr.WorkingArea.Bottom - 26)
                    {
                        int clipL = scoped ? Math.Max(r.Left + 10, targetBounds.Left + 10) : r.Left + 10;
                        int clipR = scoped ? Math.Min(r.Right - 10, targetBounds.Right - 10) : r.Right - 10;
                        if (clipR - clipL >= 58)
                        {
                            var visibleSegs = SubtractOccluders(clipL, clipR, ledgeY, occluders);
                            foreach (var (segL, segR) in visibleSegs)
                            {
                                if (segR - segL >= 58)
                                    _ledges.Add(new WalkableLedge(hwnd, segL, segR, ledgeY, IsTaskbar: false, IsInsideTop: insideTop));
                            }
                        }
                    }
                }

                // Track occluders so covered windows AND covered desktop icons never become ghost perches!
                occluders.Add(Rectangle.Inflate(r, 2, 2));
                return true;
            }, IntPtr.Zero);
        }

        // Emit visible (unoccluded) Windows 11 desktop icons as playful stepping-stone ledges!
        if (includeDesktopIcons)
        {
            RefreshDesktopIconsCache();
            int minIconTopOff = (int)MathF.Round(66f * dpiScale);
            foreach (var ir in _rawDesktopIcons)
            {
                if (scoped && !targetBounds.IntersectsWith(ir)) continue;
                var scr = scoped ? targetScr : Screen.FromRectangle(ir);
                if (ir.Top < scr.WorkingArea.Top + minIconTopOff || ir.Top > scr.WorkingArea.Bottom - 36)
                    continue;
                int cx = (ir.Left + ir.Right) / 2;
                bool blocked = false;
                foreach (var occ in occluders)
                {
                    if (occ.Contains(cx, ir.Top + 4) || occ.IntersectsWith(new Rectangle(ir.Left + 8, ir.Top, Math.Max(8, ir.Width - 16), Math.Max(8, ir.Height / 2))))
                    {
                        blocked = true;
                        break;
                    }
                }
                if (!blocked)
                    _ledges.Add(new WalkableLedge(IntPtr.Zero, ir.Left + 4, ir.Right - 4, ir.Top + 4, IsTaskbar: false, IsInsideTop: false, IsDesktopIcon: true));
            }
        }
    }

    public static List<(int L, int R)> SubtractOccluders(int left, int right, int y, List<Rectangle> occluders)
    {
        var segs = new List<(int L, int R)> { (left, right) };
        foreach (var occ in occluders)
        {
            if (y < occ.Top - 2 || y > occ.Bottom) continue;
            if (occ.Right <= left || occ.Left >= right) continue;
            for (int i = segs.Count - 1; i >= 0; i--)
            {
                var (sl, sr) = segs[i];
                if (occ.Right <= sl || occ.Left >= sr) continue;
                segs.RemoveAt(i);
                if (occ.Left > sl) segs.Add((sl, occ.Left - 4));
                if (occ.Right < sr) segs.Add((occ.Right + 4, sr));
            }
            if (segs.Count == 0) break;
        }
        return segs;
    }

    public WalkableLedge? GetForegroundVisibleLedge()
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || IsZoomed(fg)) return null;
        WalkableLedge? best = null;
        foreach (var l in _ledges)
        {
            if (l.Hwnd == fg && l.Width >= 220 && (best is null || l.Width > best.Value.Width))
                best = l;
        }
        return best;
    }

    public WalkableLedge GetPrimaryTaskbar()
    {
        var wa = GetTargetScreen().WorkingArea;
        return new WalkableLedge(IntPtr.Zero, wa.Left + 8, wa.Right - 8, wa.Bottom, IsTaskbar: true);
    }

    public bool TryFindLandingLedge(float x, float prevFootY, float newFootY, out WalkableLedge hit)
    {
        hit = default;
        float bestY = float.MaxValue;
        bool found = false;
        foreach (var l in _ledges)
        {
            if (x < l.Left - 6 || x > l.Right + 6) continue;
            if (prevFootY <= l.Top + 10 && newFootY >= l.Top)
            {
                if (l.Top < bestY)
                {
                    bestY = l.Top;
                    hit = l;
                    found = true;
                }
            }
        }
        return found;
    }

    public bool TryGetLedgeByHwnd(IntPtr hwnd, float x, out WalkableLedge ledge)
    {
        ledge = default;
        if (hwnd == IntPtr.Zero) return false;
        foreach (var l in _ledges)
        {
            if (l.Hwnd == hwnd && x >= l.Left - 14 && x <= l.Right + 14)
            {
                ledge = l;
                return true;
            }
        }
        // Fallback: check live window rect if slightly near corner
        if (_windowRects.TryGetValue(hwnd, out var r) && x >= r.Left && x <= r.Right)
        {
            ledge = new WalkableLedge(hwnd, r.Left + 10, r.Right - 10, r.Top, false);
            return true;
        }
        return false;
    }

    private static bool TryGetFrameRect(IntPtr hwnd, out Rectangle rect)
    {
        rect = Rectangle.Empty;
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT r, Marshal.SizeOf<RECT>()) == 0 && r.Right > r.Left && r.Bottom > r.Top)
        {
            rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return true;
        }
        if (GetWindowRect(hwnd, out r) && r.Right > r.Left && r.Bottom > r.Top)
        {
            rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return true;
        }
        return false;
    }

    private static string GetClass(IntPtr hwnd)
    {
        var sb = new StringBuilder(128);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }
}
