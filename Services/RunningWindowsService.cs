using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Win11Md3.Models;

namespace Win11Md3.Services;

/// <summary>
/// Tracks live top-level Windows application windows via documented Win32 EnumWindows/DWM APIs,
/// detects active fullscreen apps, and activates/minimizes/closes windows cleanly.
/// </summary>
public sealed class RunningWindowsService
{
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExAppWindow = 0x00040000L;
    private const int DwmwaCloaked = 14;
    private const uint WmGetIcon = 0x007F;
    private const uint WmClose = 0x0010;
    private const int SwRestore = 9;
    private const int SwMinimize = 6;
    private const uint MonitorDefaultToNearest = 2;

    private readonly int _ownProcessId = Environment.ProcessId;
    private readonly Dictionary<string, ImageSource?> _iconCache = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<RunningWindowInfo> GetRunningWindows()
    {
        var results = new List<RunningWindowInfo>();
        nint foreground = GetForegroundWindow();

        EnumWindows((hwnd, lParam) =>
        {
            if (!IsTaskbarCandidateWindow(hwnd)) return true;

            int len = GetWindowTextLengthW(hwnd);
            if (len <= 0) return true;

            var sb = new StringBuilder(len + 1);
            _ = GetWindowTextW(hwnd, sb, sb.Capacity);
            string title = sb.ToString().Trim();
            if (string.IsNullOrWhiteSpace(title)) return true;

            _ = GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == _ownProcessId) return true;

            string processName = "App";
            string? exePath = null;
            try
            {
                using var proc = Process.GetProcessById((int)pid);
                processName = proc.ProcessName;
                try { exePath = proc.MainModule?.FileName; } catch { /* Protected process */ }
            }
            catch
            {
                return true;
            }

            // Skip shell helper hosts that have no user window meaning
            if (processName.Equals("TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                processName.Equals("ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                processName.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                processName.Equals("SearchHost", StringComparison.OrdinalIgnoreCase) ||
                processName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) && title == "Program Manager")
            {
                return true;
            }

            ImageSource? icon = GetWindowIcon(hwnd, exePath, processName);

            results.Add(new RunningWindowInfo
            {
                Hwnd = hwnd,
                Title = title,
                ProcessName = processName,
                ExecutablePath = exePath,
                ProcessId = (int)pid,
                IsForeground = hwnd == foreground,
                IsMinimized = IsIconic(hwnd),
                Icon = icon
            });

            return true;
        }, nint.Zero);

        return results;
    }

    public bool IsForegroundWindowFullscreenOnScreen(System.Drawing.Rectangle screenBounds)
    {
        nint fg = GetForegroundWindow();
        if (fg == nint.Zero) return false;

        _ = GetWindowThreadProcessId(fg, out uint pid);
        if (pid == _ownProcessId) return false;

        var cls = new StringBuilder(64);
        _ = GetClassNameW(fg, cls, cls.Capacity);
        string className = cls.ToString();
        if (className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
        {
            return false;
        }

        if (!GetWindowRect(fg, out RECT rect)) return false;

        // Must cover entire physical monitor bounds (exclusive or borderless fullscreen)
        bool coversScreen = rect.Left <= screenBounds.Left + 2 &&
                            rect.Top <= screenBounds.Top + 2 &&
                            rect.Right >= screenBounds.Right - 2 &&
                            rect.Bottom >= screenBounds.Bottom - 2;

        return coversScreen;
    }

    public static void ActivateOrToggleWindow(RunningWindowInfo window)
    {
        if (window.Hwnd == nint.Zero) return;
        if (IsIconic(window.Hwnd))
        {
            ShowWindow(window.Hwnd, SwRestore);
            SetForegroundWindow(window.Hwnd);
        }
        else if (GetForegroundWindow() == window.Hwnd)
        {
            ShowWindow(window.Hwnd, SwMinimize);
        }
        else
        {
            SetForegroundWindow(window.Hwnd);
        }
    }

    public static void ActivateWindow(nint hwnd)
    {
        if (hwnd == nint.Zero) return;
        if (IsIconic(hwnd))
        {
            ShowWindow(hwnd, SwRestore);
        }
        SetForegroundWindow(hwnd);
    }

    public static void CloseWindow(nint hwnd)
    {
        if (hwnd == nint.Zero) return;
        PostMessageW(hwnd, WmClose, nint.Zero, nint.Zero);
    }

    private bool IsTaskbarCandidateWindow(nint hwnd)
    {
        if (!IsWindowVisible(hwnd)) return false;

        long exStyle = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        if ((exStyle & WsExToolWindow) != 0 && (exStyle & WsExAppWindow) == 0)
        {
            return false;
        }

        // Exclude owned windows unless explicitly marked WS_EX_APPWINDOW
        if (GetWindow(hwnd, 4 /* GW_OWNER */) != nint.Zero && (exStyle & WsExAppWindow) == 0)
        {
            return false;
        }

        // Exclude DWM-cloaked windows (suspended UWP apps or windows on other virtual desktops)
        if (DwmGetWindowAttribute(hwnd, DwmwaCloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
        {
            return false;
        }

        return true;
    }

    private ImageSource? GetWindowIcon(nint hwnd, string? exePath, string processName)
    {
        string cacheKey = !string.IsNullOrWhiteSpace(exePath) ? exePath : processName;
        if (_iconCache.TryGetValue(cacheKey, out var cached) && cached is not null)
        {
            return cached;
        }

        ImageSource? icon = null;
        if (!string.IsNullOrWhiteSpace(exePath))
        {
            icon = AppDiscoveryService.ExtractIconForPath(exePath);
        }

        if (icon is null)
        {
            nint hIcon = SendMessageTimeoutIcon(hwnd, 1 /* ICON_BIG */);
            if (hIcon == nint.Zero) hIcon = SendMessageTimeoutIcon(hwnd, 0 /* ICON_SMALL */);
            if (hIcon != nint.Zero)
            {
                try
                {
                    var bmp = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
                    bmp.Freeze();
                    icon = bmp;
                }
                catch { /* ignore invalid icon handle */ }
            }
        }

        if (icon is not null)
        {
            _iconCache[cacheKey] = icon;
        }

        return icon;
    }

    private static nint SendMessageTimeoutIcon(nint hwnd, nint iconType)
    {
        _ = SendMessageTimeoutW(hwnd, WmGetIcon, iconType, nint.Zero, 2 /* SMTO_ABORTIFHUNG */, 60, out nint result);
        return result;
    }

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint uCmd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out RECT lpRect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLengthW(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(nint hwnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint hwnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint lpdwProcessId);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int nIndex);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeoutW(nint hwnd, uint msg, nint wParam, nint lParam, uint fuFlags, uint uTimeout, out nint lpdwResult);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessageW(nint hwnd, uint msg, nint wParam, nint lParam);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
}
