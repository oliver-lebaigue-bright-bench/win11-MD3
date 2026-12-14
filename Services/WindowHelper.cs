using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Win11Md3.Services;

public sealed record MonitorInfo(
    nint HMonitor,
    string DeviceName,
    bool IsPrimary,
    Rectangle PhysicalBounds,
    Rectangle PhysicalWorkArea,
    double DpiScale
)
{
    public double DipWidth => PhysicalBounds.Width / DpiScale;
    public double DipHeight => PhysicalBounds.Height / DpiScale;
}

public static class WindowHelper
{
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExNoActivate = 0x08000000L;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint MonitorInfoPrimary = 0x00000001;

    public const int WmSettingChange = 0x001A;
    public const int WmDisplayChange = 0x007E;

    public static void ConfigureAsFloatingShellBar(Window window, bool noActivate = false)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == nint.Zero) return;

        long exStyle = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        exStyle |= WsExToolWindow;
        if (noActivate)
        {
            exStyle |= WsExNoActivate;
        }
        SetWindowLongPtr(hwnd, GwlExStyle, new nint(exStyle));
    }

    public static void BringToFront(Window window)
    {
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }
        if (!window.IsVisible)
        {
            window.Show();
        }
        bool wasTopmost = window.Topmost;
        window.Topmost = true;
        window.Activate();
        window.Topmost = wasTopmost;
        window.Focus();

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != nint.Zero)
        {
            SetForegroundWindow(hwnd);
        }
    }

    /// <summary>
    /// Enumerates all connected physical displays with exact PerMonitorV2 DPI scale factors.
    /// </summary>
    public static List<MonitorInfo> GetAllMonitors()
    {
        var monitors = new List<MonitorInfo>();

        EnumDisplayMonitors(nint.Zero, nint.Zero, (hMon, hdc, ref rect, lParam) =>
        {
            var mi = new MONITORINFOEX { cbSize = (uint)Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfoW(hMon, ref mi))
            {
                double scale = 1.0;
                if (GetDpiForMonitor(hMon, 0 /* MDT_EFFECTIVE_DPI */, out uint dpiX, out _) == 0 && dpiX >= 96)
                {
                    scale = dpiX / 96.0;
                }

                var bounds = Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);
                var work = Rectangle.FromLTRB(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom);
                bool primary = (mi.dwFlags & MonitorInfoPrimary) != 0;

                monitors.Add(new MonitorInfo(hMon, mi.szDevice, primary, bounds, work, scale));
            }
            return true;
        }, nint.Zero);

        if (monitors.Count == 0)
        {
            var primary = System.Windows.Forms.Screen.PrimaryScreen!;
            monitors.Add(new MonitorInfo(nint.Zero, primary.DeviceName, true, primary.Bounds, primary.WorkingArea, 1.0));
        }

        return monitors.OrderByDescending(m => m.IsPrimary).ThenBy(m => m.PhysicalBounds.Left).ToList();
    }

    public static MonitorInfo GetPrimaryMonitor() => GetAllMonitors().First();

    /// <summary>
    /// Moves a WPF window directly in physical desktop coordinates (immune to mixed-DPI multi-monitor drift).
    /// Also triggers a second pass if the window crossed onto a monitor with a different DPI scale.
    /// </summary>
    public static void PlaceWindowPhysical(Window window, MonitorInfo monitor, Func<double, double, (int PxX, int PxY)> computePhysicalOrigin)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == nint.Zero)
        {
            hwnd = new WindowInteropHelper(window).EnsureHandle();
        }

        double s = monitor.DpiScale;
        double dipW = window.ActualWidth > 0 ? window.ActualWidth : (double.IsNaN(window.Width) ? 200 : window.Width);
        double dipH = window.ActualHeight > 0 ? window.ActualHeight : (double.IsNaN(window.Height) ? 68 : window.Height);

        var (pxX, pxY) = computePhysicalOrigin(dipW * s, dipH * s);
        SetWindowPos(hwnd, nint.Zero, pxX, pxY, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);

        // If moving to a monitor with a different DPI changed ActualWidth/Height, re-snap once accurately
        window.UpdateLayout();
        if (GetWindowRect(hwnd, out RECT actualRect))
        {
            double realPxW = actualRect.Right - actualRect.Left;
            double realPxH = actualRect.Bottom - actualRect.Top;
            var (pxX2, pxY2) = computePhysicalOrigin(realPxW, realPxH);
            if (Math.Abs(pxX2 - pxX) > 1 || Math.Abs(pxY2 - pxY) > 1)
            {
                SetWindowPos(hwnd, nint.Zero, pxX2, pxY2, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
            }
        }
    }

    private delegate bool MonitorEnumProc(nint hMonitor, nint hdcMonitor, ref RECT lprcMonitor, nint dwData);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(nint hdc, nint lprcClip, MonitorEnumProc lpfnEnum, nint dwData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(nint hMonitor, ref MONITORINFOEX lpmi);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hWnd);
}
