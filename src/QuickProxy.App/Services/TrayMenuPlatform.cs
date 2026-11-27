using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Brushes = System.Windows.Media.Brushes;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;

namespace QuickProxy.App.Services;

/// <summary>
/// Hidden 1x1 foreground window used only while the WPF tray menu is open. The
/// notification-area click must leave this process foreground or Windows will
/// not deliver the outside click/keyboard dismissal correctly; the menu itself
/// is still a real WPF ContextMenu popup.
/// </summary>
internal sealed class TrayMenuPlatform : ITrayMenuPlatform
{
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080L;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private const uint MonitorDefaultToNearest = 0x00000002;
    private static readonly IntPtr HwndTop = IntPtr.Zero;

    private readonly Window _window;
    private readonly IntPtr _handle;
    private bool _disposed;

    public TrayMenuPlatform()
    {
        _window = new Window
        {
            Width = 1,
            Height = 1,
            MinWidth = 0,
            MinHeight = 0,
            MaxWidth = 1,
            MaxHeight = 1,
            SizeToContent = SizeToContent.Manual,
            Left = -32000,
            Top = -32000,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = true,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Opacity = 0.01,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Focusable = true,
        };

        _handle = new WindowInteropHelper(_window).EnsureHandle();
        var extendedStyle = GetWindowLongPtr(_handle, GwlExStyle).ToInt64();
        _ = SetWindowLongPtr(
            _handle,
            GwlExStyle,
            new IntPtr(extendedStyle | WsExToolWindow));
    }

    public FrameworkElement PlacementTarget => _window;

    public TrayMenuScreenContext Prepare()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _window.VerifyAccess();

        if (!GetCursorPos(out var cursor))
        {
            cursor = new NativePoint(0, 0);
        }

        var monitor = MonitorFromPoint(cursor, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
        {
            info.Work = new NativeRect(0, 0, 1920, 1080);
        }

        if (!_window.IsVisible)
        {
            _window.Show();
        }

        // Window.StartupLocation can only be set in WPF DIPs; SetWindowPos places
        // this hidden anchor at the exact physical cursor pixel instead.
        _ = SetWindowPos(
            _handle,
            HwndTop,
            cursor.X,
            cursor.Y,
            1,
            1,
            SwpNoActivate | SwpShowWindow);
        _window.Activate();
        ActivateForegroundWindow(_handle);

        var dpi = GetDpiForWindowCount(_handle);
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;
        return new TrayMenuScreenContext(
            new Point(cursor.X, cursor.Y),
            new Rect(
                info.Work.Left,
                info.Work.Top,
                Math.Max(1, info.Work.Right - info.Work.Left),
                Math.Max(1, info.Work.Bottom - info.Work.Top)),
            scale);
    }

    public void Release()
    {
        if (_disposed)
        {
            return;
        }

        _window.VerifyAccess();
        if (_window.IsVisible)
        {
            _window.Hide();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _window.VerifyAccess();
            if (_window.IsVisible)
            {
                _window.Hide();
            }

            _window.Close();
        }
        catch (InvalidOperationException exception)
        {
            // The dispatcher can already be shutting down during process exit.
            Debug.WriteLine($"QuickProxy tray menu anchor was already unavailable: {exception.Message}");
        }
    }

    private static void ActivateForegroundWindow(IntPtr window)
    {
        if (window == IntPtr.Zero || SetForegroundWindow(window))
        {
            return;
        }

        // Windows can deny SetForegroundWindow when the shell is the foreground
        // process. Attach to its input queue just long enough to transfer focus;
        // this is the standard notification-area popup workaround.
        var foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return;
        }

        var foregroundThread = GetWindowThreadProcessId(foreground, out _);
        var currentThread = GetCurrentThreadId();
        if (foregroundThread == 0 || foregroundThread == currentThread)
        {
            return;
        }

        if (!AttachThreadInput(currentThread, foregroundThread, true))
        {
            return;
        }

        try
        {
            _ = BringWindowToTop(window);
            _ = SetForegroundWindow(window);
        }
        finally
        {
            _ = AttachThreadInput(currentThread, foregroundThread, false);
        }
    }

    private static uint GetDpiForWindowCount(IntPtr window)
    {
        try
        {
            return GetDpiForWindow(window);
        }
        catch (EntryPointNotFoundException)
        {
            return 96;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint(int x, int y)
    {
        public int X = x;

        public int Y = y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect(int left, int top, int right, int bottom)
    {
        public int Left = left;

        public int Top = top;

        public int Right = right;

        public int Bottom = bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;

        public NativeRect Monitor;

        public NativeRect Work;

        public uint Flags;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(
        NativePoint point,
        uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(
        IntPtr monitor,
        ref MonitorInfo monitorInfo);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr window,
        IntPtr insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtr(
        IntPtr window,
        int index);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowLongPtr(
        IntPtr window,
        int index,
        IntPtr newValue);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(
        IntPtr window,
        out uint processId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(
        uint idAttach,
        uint idAttachTo,
        [MarshalAs(UnmanagedType.Bool)] bool attach);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BringWindowToTop(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);
}
