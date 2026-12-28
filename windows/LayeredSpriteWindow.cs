using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PatiDesk;

/// <summary>
/// Tiny, zero-focus-steal, pixel-exact click-through Win32 layered sprite window using
/// CreateDIBSection + UpdateLayeredWindow (ULW_ALPHA). Only opaque pixels receive mouse events!
/// </summary>
public sealed class LayeredSpriteWindow : NativeWindow, IDisposable
{
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_VISIBLE = 0x10000000;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_TRANSPARENT = 0x00000020;

    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int MA_NOACTIVATE = 3;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_MOUSEMOVE = 0x0200;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int WM_CAPTURECHANGED = 0x0215;

    private const uint ULW_ALPHA = 2;
    private const byte AC_SRC_OVER = 0;
    private const byte AC_SRC_ALPHA = 1;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_HIDEWINDOW = 0x0080;
    private const uint SWP_NOOWNERZORDER = 0x0200;
    private const uint GW_HWNDPREV = 3;
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth, biHeight;
        public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage;
        public int biXPelsPerMeter, biYPelsPerMeter;
        public uint biClrUsed, biClrImportant;
    }

    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT pt);

    private IntPtr _memDc;
    private IntPtr _hDib;
    private IntPtr _oldObj;
    private IntPtr _bits;
    private Bitmap? _bmp;
    private Graphics? _g;
    private bool _visible = true;
    private bool _clickThrough;
    private bool _topmost;
    private bool _disposed;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public int ScreenX { get; private set; }
    public int ScreenY { get; private set; }
    public bool IsDragging { get; private set; }

    public Action<Point>? OnMouseDown;
    public Action<Point>? OnMouseMove;
    public Action<Point>? OnMouseUp;
    public Action<Point>? OnDoubleClick;
    public Action<Point>? OnRightClick;
    public Action<int>? OnMouseWheel;

    public LayeredSpriteWindow(string caption, int width, int height, bool clickThrough = false, bool topmost = true)
    {
        Width = Math.Max(8, width);
        Height = Math.Max(8, height);
        _clickThrough = clickThrough;
        _topmost = topmost;

        int ex = WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        if (topmost) ex |= WS_EX_TOPMOST;
        if (clickThrough) ex |= WS_EX_TRANSPARENT;

        CreateHandle(new CreateParams
        {
            Caption = caption,
            X = 0, Y = 0, Width = Width, Height = Height,
            Style = WS_POPUP | WS_VISIBLE,
            ExStyle = ex
        });

        AllocateBuffer(Width, Height);
    }

    private void AllocateBuffer(int w, int h)
    {
        FreeBuffer();
        IntPtr screenDc = GetDC(IntPtr.Zero);
        _memDc = CreateCompatibleDC(screenDc);
        ReleaseDC(IntPtr.Zero, screenDc);

        var bmi = new BITMAPINFOHEADER
        {
            biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = w,
            biHeight = -h, // top-down DIB matching GDI+
            biPlanes = 1,
            biBitCount = 32,
            biCompression = 0
        };
        _hDib = CreateDIBSection(_memDc, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
        if (_hDib == IntPtr.Zero || bits == IntPtr.Zero) return;

        _bits = bits;
        _oldObj = SelectObject(_memDc, _hDib);
        _bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
        _bmp.SetResolution(96f, 96f);
        _g = Graphics.FromImage(_bmp);
        _g.SmoothingMode = SmoothingMode.AntiAlias;
        _g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        _g.PixelOffsetMode = PixelOffsetMode.Half;
    }

    private void FreeBuffer()
    {
        _g?.Dispose(); _g = null;
        _bmp?.Dispose(); _bmp = null;
        if (_memDc != IntPtr.Zero && _oldObj != IntPtr.Zero) SelectObject(_memDc, _oldObj);
        _oldObj = IntPtr.Zero;
        if (_hDib != IntPtr.Zero) DeleteObject(_hDib);
        _hDib = IntPtr.Zero;
        _bits = IntPtr.Zero;
        if (_memDc != IntPtr.Zero) DeleteDC(_memDc);
        _memDc = IntPtr.Zero;
    }

    public void Resize(int width, int height)
    {
        width = Math.Max(8, width);
        height = Math.Max(8, height);
        if (width == Width && height == Height) return;
        Width = width;
        Height = height;
        AllocateBuffer(width, height);
    }

    public void SetVisible(bool visible)
    {
        if (_disposed || Handle == IntPtr.Zero || _visible == visible) return;
        _visible = visible;
        uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | (visible ? SWP_SHOWWINDOW : SWP_HIDEWINDOW);
        if (!_topmost) flags |= SWP_NOZORDER | SWP_NOOWNERZORDER;
        SetWindowPos(Handle, _topmost ? HWND_TOPMOST : IntPtr.Zero, 0, 0, 0, 0, flags);
    }

    public void EnsureTopmost()
    {
        if (_disposed || !_visible || !_topmost || Handle == IntPtr.Zero) return;
        SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    /// <summary>
    /// Fast zero-redraw move for synchronous WinEventHook window dragging!
    /// </summary>
    public void SetPositionOnly(int screenX, int screenY)
    {
        if (_disposed || Handle == IntPtr.Zero) return;
        if (ScreenX == screenX && ScreenY == screenY) return;
        ScreenX = screenX;
        ScreenY = screenY;
        SetWindowPos(Handle, IntPtr.Zero, screenX, screenY, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
    }

    /// <summary>
    /// Places a non-topmost overlay immediately above `targetHwnd` in Z-order (SnowCat technique)
    /// so it stays pinned to its window without covering popups or menus sitting above it!
    /// </summary>
    public void PlaceAbove(IntPtr targetHwnd)
    {
        if (_disposed || !_visible || Handle == IntPtr.Zero || targetHwnd == IntPtr.Zero) return;
        IntPtr prev = GetWindow(targetHwnd, GW_HWNDPREV);
        if (prev == Handle) return;
        IntPtr insertAfter = prev == IntPtr.Zero ? HWND_TOP : prev;
        SetWindowPos(Handle, insertAfter, 0, 0, 0, 0, SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE | SWP_NOOWNERZORDER);
    }

    /// <summary>
    /// Direct premultiplied BGRA pixel upload bypassing GDI+ overhead (&lt;0.5ms for full window snow!).
    /// </summary>
    public void PresentRawBgra(int screenX, int screenY, byte masterAlpha, Action<IntPtr, int, int> writePixels)
    {
        if (_disposed || Handle == IntPtr.Zero || _bits == IntPtr.Zero || _memDc == IntPtr.Zero) return;
        ScreenX = screenX;
        ScreenY = screenY;
        writePixels(_bits, Width, Height);

        IntPtr screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) return;
        try
        {
            var ptDst = new POINT { X = screenX, Y = screenY };
            var sz = new SIZE { cx = Width, cy = Height };
            var ptSrc = new POINT { X = 0, Y = 0 };
            var bf = new BLENDFUNCTION
            {
                BlendOp = AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = masterAlpha,
                AlphaFormat = AC_SRC_ALPHA
            };
            UpdateLayeredWindow(Handle, screenDc, ref ptDst, ref sz, _memDc, ref ptSrc, 0, ref bf, ULW_ALPHA);
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    public void RenderAndPresent(int screenX, int screenY, byte masterAlpha, Action<Graphics, int, int> draw)
    {
        if (_disposed || Handle == IntPtr.Zero || _g is null || _memDc == IntPtr.Zero) return;
        ScreenX = screenX;
        ScreenY = screenY;

        _g.CompositingMode = CompositingMode.SourceCopy;
        _g.Clear(Color.Transparent);
        _g.CompositingMode = CompositingMode.SourceOver;
        _g.ResetTransform();
        draw(_g, Width, Height);
        _g.Flush(FlushIntention.Sync);

        IntPtr screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) return;
        try
        {
            var ptDst = new POINT { X = screenX, Y = screenY };
            var sz = new SIZE { cx = Width, cy = Height };
            var ptSrc = new POINT { X = 0, Y = 0 };
            var bf = new BLENDFUNCTION
            {
                BlendOp = AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = masterAlpha,
                AlphaFormat = AC_SRC_ALPHA
            };
            UpdateLayeredWindow(Handle, screenDc, ref ptDst, ref sz, _memDc, ref ptSrc, 0, ref bf, ULW_ALPHA);
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEACTIVATE)
        {
            m.Result = new IntPtr(MA_NOACTIVATE);
            return;
        }
        if (!_clickThrough)
        {
            if (m.Msg == WM_LBUTTONDOWN)
            {
                GetCursorPos(out var pt);
                IsDragging = true;
                SetCapture(Handle);
                OnMouseDown?.Invoke(new Point(pt.X, pt.Y));
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_MOUSEMOVE && IsDragging)
            {
                GetCursorPos(out var pt);
                OnMouseMove?.Invoke(new Point(pt.X, pt.Y));
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_LBUTTONUP && IsDragging)
            {
                GetCursorPos(out var pt);
                IsDragging = false;
                ReleaseCapture();
                OnMouseUp?.Invoke(new Point(pt.X, pt.Y));
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_CAPTURECHANGED)
            {
                IsDragging = false;
            }
            if (m.Msg == WM_LBUTTONDBLCLK)
            {
                GetCursorPos(out var pt);
                OnDoubleClick?.Invoke(new Point(pt.X, pt.Y));
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_RBUTTONUP)
            {
                GetCursorPos(out var pt);
                OnRightClick?.Invoke(new Point(pt.X, pt.Y));
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_MOUSEWHEEL)
            {
                int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                OnMouseWheel?.Invoke(delta);
                m.Result = IntPtr.Zero;
                return;
            }
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        FreeBuffer();
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}
