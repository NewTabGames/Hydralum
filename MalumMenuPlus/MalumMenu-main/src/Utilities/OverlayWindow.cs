using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MalumMenu;

// Streamer Mode: a see-through window that sits on top of the game, lets every click through, and is left out of recordings.
// It lives on its own thread; Submit is called from the game's thread.
internal sealed unsafe class OverlayWindow
{
    public volatile string Error;

    private readonly object _lock = new();
    private readonly AutoResetEvent _frame = new(false);
    private readonly ManualResetEvent _ready = new(false);
    private volatile bool _stop;
    private Thread _thread;
    private IntPtr _game, _window;

    private IntPtr _dc, _bitmap, _oldBitmap, _bits;
    private int _w, _h;
    private IntPtr _scaledDc, _scaledBitmap, _scaledOld;
    private int _sw, _sh;

    public bool Start()
    {
        _game = FindGameWindow();
        if (_game == IntPtr.Zero) { Error = "Couldn't find the game window"; return false; }

        _thread = new Thread(Run) { IsBackground = true, Name = "Hydralum overlay" };
        _thread.Start();
        if (!_ready.WaitOne(3000)) { Error = "The overlay window took too long to open"; return false; }
        return Error == null;
    }

    public void Stop()
    {
        _stop = true;
        _frame.Set();
    }

    // Copies one frame. Returns false if the last one is still being shown (this one is skipped).
    public bool Submit(uint* source, int w, int h, bool flipped, bool swapRedBlue)
    {
        if (_stop || !Monitor.TryEnter(_lock)) return false;
        try
        {
            if (_stop) return false;
            if (w != _w || h != _h)
            {
                FreeBitmap(ref _dc, ref _bitmap, ref _oldBitmap);
                if (!MakeBitmap(w, h, out _dc, out _bitmap, out _oldBitmap, out _bits)) { Error = "Couldn't make the overlay picture"; return false; }
                _w = w; _h = h;
            }

            uint* dest = (uint*)_bits;
            long rowBytes = w * 4L;
            if (!flipped && !swapRedBlue)
            {
                Buffer.MemoryCopy(source, dest, rowBytes * h, rowBytes * h);
            }
            else
            {
                for (int y = 0; y < h; y++)
                {
                    uint* from = source + (long)(flipped ? h - 1 - y : y) * w;
                    uint* to = dest + (long)y * w;
                    if (!swapRedBlue) { Buffer.MemoryCopy(from, to, rowBytes, rowBytes); continue; }
                    for (int x = 0; x < w; x++)
                    {
                        uint c = from[x];
                        to[x] = (c & 0xFF00FF00) | ((c & 0xFF) << 16) | ((c >> 16) & 0xFF);
                    }
                }
            }
        }
        finally { Monitor.Exit(_lock); }
        _frame.Set();
        return true;
    }

    private void Run()
    {
        try
        {
            const int layered = 0x80000, clickThrough = 0x20, toolWindow = 0x80, noActivate = 0x8000000;
            const uint popup = 0x80000000;
            // Owned by the game window: always right above it, never above other programs, and minimizes with it
            _window = CreateWindowExW(layered | clickThrough | toolWindow | noActivate, "Static", "", popup, 0, 0, 1, 1, _game, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (_window == IntPtr.Zero) Error = "Couldn't open the overlay window (" + Marshal.GetLastWin32Error() + ")";
            else if (!SetWindowDisplayAffinity(_window, 0x11)) Error = "This Windows version can't hide a window from recordings (" + Marshal.GetLastWin32Error() + ")";
            _ready.Set();

            bool shown = false;
            while (!_stop && Error == null)
            {
                while (PeekMessageW(out MSG msg, IntPtr.Zero, 0, 0, 1)) DispatchMessageW(ref msg);
                if (!IsWindow(_game)) break;
                if (!_frame.WaitOne(5) || _stop) continue;

                lock (_lock) Present();
                if (!shown && Error == null)
                {
                    shown = true;
                    ShowWindow(_window, 8);
                }
            }
        }
        catch (Exception ex) { Error = ex.Message; }
        finally
        {
            _stop = true;
            _ready.Set();
            if (_window != IntPtr.Zero) DestroyWindow(_window);
            lock (_lock)
            {
                FreeBitmap(ref _dc, ref _bitmap, ref _oldBitmap);
                FreeBitmap(ref _scaledDc, ref _scaledBitmap, ref _scaledOld);
            }
        }
    }

    private void Present()
    {
        if (_dc == IntPtr.Zero || !GetClientRect(_game, out RECT rect)) return;
        int cw = rect.right - rect.left, ch = rect.bottom - rect.top;
        if (cw <= 0 || ch <= 0) return;   // minimized

        var position = new POINT();
        ClientToScreen(_game, ref position);

        IntPtr from = _dc;
        if (cw != _w || ch != _h)
        {
            // The game runs at a lower resolution than its window: stretch to match
            if (cw != _sw || ch != _sh || _scaledDc == IntPtr.Zero)
            {
                FreeBitmap(ref _scaledDc, ref _scaledBitmap, ref _scaledOld);
                if (!MakeBitmap(cw, ch, out _scaledDc, out _scaledBitmap, out _scaledOld, out _)) { Error = "Couldn't resize the overlay picture"; return; }
                _sw = cw; _sh = ch;
            }
            SetStretchBltMode(_scaledDc, 3);
            StretchBlt(_scaledDc, 0, 0, cw, ch, _dc, 0, 0, _w, _h, 0x00CC0020);
            from = _scaledDc;
        }

        var size = new SIZE { cx = cw, cy = ch };
        var zero = new POINT();
        var blend = new BLENDFUNCTION { SourceConstantAlpha = 255, AlphaFormat = 1 };
        if (!UpdateLayeredWindow(_window, IntPtr.Zero, ref position, ref size, from, ref zero, 0, ref blend, 2))
            Error = "Couldn't update the overlay (" + Marshal.GetLastWin32Error() + ")";
    }

    private static bool MakeBitmap(int w, int h, out IntPtr dc, out IntPtr bitmap, out IntPtr old, out IntPtr bits)
    {
        old = IntPtr.Zero;
        var info = new BITMAPINFOHEADER { biSize = sizeof(BITMAPINFOHEADER), biWidth = w, biHeight = h, biPlanes = 1, biBitCount = 32 };
        dc = CreateCompatibleDC(IntPtr.Zero);
        bitmap = CreateDIBSection(dc, ref info, 0, out bits, IntPtr.Zero, 0);
        if (dc == IntPtr.Zero || bitmap == IntPtr.Zero || bits == IntPtr.Zero) return false;
        old = SelectObject(dc, bitmap);
        return true;
    }

    private static void FreeBitmap(ref IntPtr dc, ref IntPtr bitmap, ref IntPtr old)
    {
        if (dc != IntPtr.Zero && old != IntPtr.Zero) SelectObject(dc, old);
        if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
        if (dc != IntPtr.Zero) DeleteDC(dc);
        dc = bitmap = old = IntPtr.Zero;
    }

    private static IntPtr FindGameWindow()
    {
        uint me = GetCurrentProcessId();
        IntPtr window = IntPtr.Zero;
        while ((window = FindWindowExW(IntPtr.Zero, window, "UnityWndClass", null)) != IntPtr.Zero)
        {
            GetWindowThreadProcessId(window, out uint owner);
            if (owner == me) return window;
        }
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowExW(int exStyle, string className, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string className, string name);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out RECT rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref POINT point);
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out MSG msg, IntPtr window, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessageW(ref MSG msg);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screenDc, ref POINT position, ref SIZE size, IntPtr sourceDc, ref POINT source, int key, ref BLENDFUNCTION blend, int flags);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr dc, int x, int y, int w, int h, IntPtr source, int sx, int sy, int sw, int sh, uint op);
}
