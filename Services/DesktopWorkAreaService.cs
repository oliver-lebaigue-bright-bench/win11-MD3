using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Win11Md3.Models;

namespace Win11Md3.Services;

/// <summary>
/// Reserves the desktop work area on each active monitor using Windows' native AppBar API
/// (SHAppBarMessage: ABM_NEW / ABM_QUERYPOS / ABM_SETPOS / ABM_REMOVE).
///
/// Using a registered AppBar cooperates directly with Windows Explorer's AppBar manager instead
/// of fighting it via SPI_SETWORKAREA — eliminating window resize flicker, automatically resizing
/// maximized Windows apps via the OS's native work-area mechanism, and guaranteeing instant
/// work-area restoration on clean exit or process termination.
/// </summary>
public sealed class DesktopWorkAreaService : IDisposable
{
    private const uint AbmNew = 0x00000000;
    private const uint AbmRemove = 0x00000001;
    private const uint AbmQueryPos = 0x00000002;
    private const uint AbmSetPos = 0x00000003;

    private const uint AbeLeft = 0;
    private const uint AbeTop = 1;
    private const uint AbeRight = 2;
    private const uint AbeBottom = 3;

    private const int WsPopup = unchecked((int)0x80000000);
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;

    private static readonly object s_staticLock = new();
    private static readonly HashSet<nint> s_registeredHwnds = [];

    private sealed class MonitorAppBar : IDisposable
    {
        public required string DeviceName { get; init; }
        public required HwndSource WindowSource { get; init; }
        public nint Hwnd => WindowSource.Handle;
        public bool IsRegistered { get; set; }
        public uint LastEdge { get; set; }
        public Rectangle LastRect { get; set; }

        public void Unregister()
        {
            if (!IsRegistered || Hwnd == nint.Zero) return;
            var abd = new APPBARDATA
            {
                cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
                hWnd = Hwnd
            };
            SHAppBarMessage(AbmRemove, ref abd);
            IsRegistered = false;
            LastRect = Rectangle.Empty;
            lock (s_staticLock)
            {
                s_registeredHwnds.Remove(Hwnd);
            }
        }

        public void Dispose()
        {
            Unregister();
            WindowSource.Dispose();
        }
    }

    private readonly Dictionary<string, MonitorAppBar> _bars = new(StringComparer.OrdinalIgnoreCase);
    private readonly uint _callbackMsg;
    private bool _isActive;
    private bool _disposed;

    public bool IsActive => _isActive;

    public DesktopWorkAreaService()
    {
        _callbackMsg = RegisterWindowMessageW("Windows11MD3_AppBar_Callback");
    }

    /// <summary>
    /// Computes the physical pixel thickness reserved for the floating taskbar (pill thickness + edge gap + breathing margin).
    /// </summary>
    public static int ComputeReservedThicknessPx(MonitorInfo monitor, TaskbarLayoutSettings layout)
    {
        double breathingGap = layout.EdgeMargin > 0 ? 6 : 4;
        double reservedDip = layout.GetEffectiveThickness() + layout.EdgeMargin + breathingGap;
        return Math.Max(1, (int)Math.Round(reservedDip * monitor.DpiScale));
    }

    public static int ComputeReservedHeightPx(MonitorInfo monitor, TaskbarLayoutSettings layout)
        => ComputeReservedThicknessPx(monitor, layout);

    public void ApplyWorkAreas(
        IReadOnlyList<MonitorInfo> allMonitors,
        IReadOnlyList<MonitorInfo> activeBarMonitors,
        TaskbarLayoutSettings layout,
        bool hideNativeTaskbar,
        bool resizeExistingWindows = true)
    {
        if (_disposed) return;

        if (!layout.ReserveWorkArea)
        {
            RestoreWorkAreas();
            return;
        }

        var activeByDevice = activeBarMonitors.ToDictionary(m => m.DeviceName, m => m, StringComparer.OrdinalIgnoreCase);

        // Remove AppBars for monitors that no longer host an active MD3 taskbar
        foreach (var staleKey in _bars.Keys.Where(k => !activeByDevice.ContainsKey(k)).ToList())
        {
            _bars[staleKey].Dispose();
            _bars.Remove(staleKey);
        }

        uint targetEdge = layout.Position switch
        {
            "Top" => AbeTop,
            "Left" => AbeLeft,
            "Right" => AbeRight,
            _ => AbeBottom
        };

        foreach (var monitor in activeBarMonitors)
        {
            if (!_bars.TryGetValue(monitor.DeviceName, out var bar))
            {
                bar = CreateMonitorAppBar(monitor.DeviceName);
                _bars[monitor.DeviceName] = bar;
            }

            ApplyAppBarPosition(bar, monitor, targetEdge, layout);
        }

        _isActive = _bars.Values.Any(b => b.IsRegistered);
    }

    private MonitorAppBar CreateMonitorAppBar(string deviceName)
    {
        var parameters = new HwndSourceParameters($"Win11Md3_AppBar_{deviceName}")
        {
            Width = 1,
            Height = 1,
            PositionX = -32000,
            PositionY = -32000,
            WindowStyle = WsPopup,
            ExtendedWindowStyle = WsExToolWindow | WsExNoActivate
        };

        var source = new HwndSource(parameters);
        return new MonitorAppBar
        {
            DeviceName = deviceName,
            WindowSource = source
        };
    }

    private void ApplyAppBarPosition(MonitorAppBar bar, MonitorInfo monitor, uint edge, TaskbarLayoutSettings layout)
    {
        if (bar.Hwnd == nint.Zero) return;

        Rectangle bounds = monitor.PhysicalBounds;
        int desiredReservePx = ComputeReservedThicknessPx(monitor, layout);

        // Ensure AppBar is registered before querying position
        if (!bar.IsRegistered)
        {
            var regData = new APPBARDATA
            {
                cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
                hWnd = bar.Hwnd,
                uCallbackMessage = _callbackMsg
            };
            if (SHAppBarMessage(AbmNew, ref regData) == nint.Zero)
            {
                return;
            }
            bar.IsRegistered = true;
            lock (s_staticLock)
            {
                s_registeredHwnds.Add(bar.Hwnd);
            }
        }

        // Ask Explorer where our edge strip fits after accounting for Shell_TrayWnd and any other AppBars
        int desiredWorkLeft = bounds.Left + desiredReservePx;
        int desiredWorkTop = bounds.Top + desiredReservePx;
        int desiredWorkRight = bounds.Right - desiredReservePx;
        int desiredWorkBottom = bounds.Bottom - desiredReservePx;

        var abd = new APPBARDATA
        {
            cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
            hWnd = bar.Hwnd,
            uEdge = edge,
            rc = edge switch
            {
                AbeLeft => new RECT { Left = bounds.Left, Top = bounds.Top, Right = desiredWorkLeft, Bottom = bounds.Bottom },
                AbeRight => new RECT { Left = desiredWorkRight, Top = bounds.Top, Right = bounds.Right, Bottom = bounds.Bottom },
                AbeTop => new RECT { Left = bounds.Left, Top = bounds.Top, Right = bounds.Right, Bottom = desiredWorkTop },
                _ => new RECT { Left = bounds.Left, Top = desiredWorkBottom, Right = bounds.Right, Bottom = bounds.Bottom }
            }
        };

        SHAppBarMessage(AbmQueryPos, ref abd);

        // Claim only the differential space beyond what Shell_TrayWnd already reserves on that edge
        int neededExtra = edge switch
        {
            AbeLeft => Math.Max(0, desiredWorkLeft - abd.rc.Left),
            AbeRight => Math.Max(0, abd.rc.Right - desiredWorkRight),
            AbeTop => Math.Max(0, desiredWorkTop - abd.rc.Top),
            _ => Math.Max(0, abd.rc.Bottom - desiredWorkBottom)
        };

        if (neededExtra <= 0)
        {
            // Existing reservation (e.g. native taskbar) already covers or exceeds desired thickness
            bar.Unregister();
            return;
        }

        switch (edge)
        {
            case AbeLeft:
                abd.rc.Right = abd.rc.Left + neededExtra;
                break;
            case AbeRight:
                abd.rc.Left = abd.rc.Right - neededExtra;
                break;
            case AbeTop:
                abd.rc.Bottom = abd.rc.Top + neededExtra;
                break;
            default:
                abd.rc.Top = abd.rc.Bottom - neededExtra;
                break;
        }

        var finalRect = Rectangle.FromLTRB(abd.rc.Left, abd.rc.Top, abd.rc.Right, abd.rc.Bottom);
        if (bar.LastEdge == edge && bar.LastRect == finalRect)
        {
            return;
        }

        SHAppBarMessage(AbmSetPos, ref abd);
        bar.LastEdge = edge;
        bar.LastRect = Rectangle.FromLTRB(abd.rc.Left, abd.rc.Top, abd.rc.Right, abd.rc.Bottom);
    }

    public void RestoreWorkAreas(bool resizeExistingWindows = true)
    {
        _isActive = false;
        foreach (var bar in _bars.Values)
        {
            bar.Dispose();
        }
        _bars.Clear();
    }

    /// <summary>
    /// Fail-safe static restoration called on process exit, unhandled exceptions, or session end.
    /// </summary>
    public static void RestoreOriginalWorkAreasStatic()
    {
        List<nint> handles;
        lock (s_staticLock)
        {
            handles = [.. s_registeredHwnds];
            s_registeredHwnds.Clear();
        }

        foreach (var hwnd in handles)
        {
            if (hwnd == nint.Zero) continue;
            try
            {
                var abd = new APPBARDATA
                {
                    cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
                    hWnd = hwnd
                };
                SHAppBarMessage(AbmRemove, ref abd);
            }
            catch
            {
                // Best-effort cleanup on crash/exit; Windows also auto-cleans destroyed AppBar HWNDs.
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        RestoreWorkAreas();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public uint cbSize;
        public nint hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public nint lParam;
    }

    [DllImport("shell32.dll")]
    private static extern nint SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);
}
