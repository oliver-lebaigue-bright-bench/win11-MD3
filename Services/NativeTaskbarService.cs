using System.Runtime.InteropServices;
using System.Text;

namespace Win11Md3.Services;

/// <summary>
/// Safely hides the native Windows 11 taskbar windows (Shell_TrayWnd and multi-monitor
/// Shell_SecondaryTrayWnd) using standard user-mode ShowWindow(SW_HIDE) while Windows 11 MD3
/// is active, and unconditionally restores them with ShowWindow(SW_SHOW) when the app exits,
/// restores defaults, or encounters an unhandled exception / session end.
/// Does not patch Explorer, inject DLLs, or modify system registry keys.
/// </summary>
public sealed class NativeTaskbarService : IDisposable
{
    private const int SwHide = 0;
    private const int SwShow = 5;

    private bool _hiddenByUs;
    private bool _restoring;

    public bool IsHiddenByUs => _hiddenByUs;

    public bool HideTaskbar()
    {
        _restoring = false;
        var handles = FindAllTaskbarHandles();
        if (handles.Count == 0)
        {
            return false;
        }

        foreach (var hwnd in handles)
        {
            if (IsWindow(hwnd))
            {
                ShowWindow(hwnd, SwHide);
            }
        }

        _hiddenByUs = true;
        return true;
    }

    /// <summary>
    /// Re-hides the taskbar if Windows/Explorer temporarily re-surfaced it while MD3 is active.
    /// </summary>
    public void EnsureHidden()
    {
        if (!_hiddenByUs || _restoring) return;

        foreach (var hwnd in FindAllTaskbarHandles())
        {
            if (IsWindow(hwnd) && IsWindowVisible(hwnd))
            {
                ShowWindow(hwnd, SwHide);
            }
        }
    }

    public bool RestoreTaskbar()
    {
        _restoring = true;
        _hiddenByUs = false;
        return RestoreAllTaskbarsStatic();
    }

    public static bool RestoreAllTaskbarsStatic()
    {
        var handles = FindAllTaskbarHandles();
        if (handles.Count == 0)
        {
            return false;
        }

        foreach (var hwnd in handles)
        {
            if (IsWindow(hwnd))
            {
                ShowWindow(hwnd, SwShow);
            }
        }

        return true;
    }

    public static bool IsPrimaryTaskbarVisible()
    {
        nint primary = FindWindowW("Shell_TrayWnd", null);
        return primary != nint.Zero && IsWindowVisible(primary);
    }

    private static List<nint> FindAllTaskbarHandles()
    {
        var handles = new List<nint>();

        nint primary = FindWindowW("Shell_TrayWnd", null);
        if (primary != nint.Zero)
        {
            handles.Add(primary);
        }

        // Multi-monitor secondary taskbars
        EnumWindows((hwnd, lParam) =>
        {
            var sb = new StringBuilder(64);
            if (GetClassNameW(hwnd, sb, sb.Capacity) > 0)
            {
                string cls = sb.ToString();
                if (cls.Equals("Shell_SecondaryTrayWnd", StringComparison.Ordinal))
                {
                    handles.Add(hwnd);
                }
            }
            return true;
        }, nint.Zero);

        return handles;
    }

    public void Dispose()
    {
        if (_hiddenByUs)
        {
            RestoreTaskbar();
        }
    }

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowW(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(nint hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hWnd);
}
