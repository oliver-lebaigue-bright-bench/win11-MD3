using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Win11Md3.Services;

/// <summary>
/// Safely hides the native Windows 11 taskbar windows (Shell_TrayWnd and multi-monitor
/// Shell_SecondaryTrayWnd) using standard user-mode ShowWindow(SW_HIDE) and temporarily
/// releases their reserved bottom work area via documented SHAppBarMessage(ABM_SETSTATE, ABS_AUTOHIDE)
/// so Top, Left, Right, and Bottom custom taskbars never leave a phantom bottom gap.
///
/// Unconditionally restores both visibility and the user's exact original taskbar auto-hide
/// state on exit, Restore Defaults, unhandled exception, or session end (with a lightweight
/// recovery marker in %LocalAppData%\Windows11MD3 in case of unexpected termination).
/// Does not patch Explorer or inject DLLs.
/// </summary>
public sealed class NativeTaskbarService : IDisposable
{
    private const int SwHide = 0;
    private const int SwShow = 5;
    private const uint AbmGetState = 0x00000004;
    private const uint AbmSetState = 0x0000000A;
    private const long AbsAutoHide = 0x00000001;

    private static readonly object s_stateLock = new();
    private static readonly string s_stateMarkerPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Windows11MD3",
        "native_taskbar_state.txt");

    private static bool s_modifiedAutoHide;
    private static long s_originalTaskbarState;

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

        // Release native taskbar's bottom work-area reservation on all monitors so Top/Left/Right
        // custom taskbar modes don't leave a dead 32-48px strip at the bottom of the screen.
        EnableTemporaryAutoHide();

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
        RestoreOriginalAutoHideState();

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

    private static void EnableTemporaryAutoHide()
    {
        nint primary = FindWindowW("Shell_TrayWnd", null);
        if (primary == nint.Zero) return;

        lock (s_stateLock)
        {
            // If a prior session was hard-killed before restoring, preserve the true original state from disk
            if (!s_modifiedAutoHide && TryReadPersistedOriginalState(out long persistedOrig))
            {
                s_originalTaskbarState = persistedOrig;
                s_modifiedAutoHide = true;
            }

            var getAbd = new APPBARDATA
            {
                cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
                hWnd = primary
            };
            long currentState = SHAppBarMessage(AbmGetState, ref getAbd).ToInt64();

            if ((currentState & AbsAutoHide) == 0)
            {
                if (!s_modifiedAutoHide)
                {
                    s_originalTaskbarState = currentState;
                    s_modifiedAutoHide = true;
                    PersistOriginalState(currentState);
                }

                var setAbd = new APPBARDATA
                {
                    cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
                    hWnd = primary,
                    lParam = (nint)(currentState | AbsAutoHide)
                };
                SHAppBarMessage(AbmSetState, ref setAbd);
            }
        }
    }

    private static void RestoreOriginalAutoHideState()
    {
        lock (s_stateLock)
        {
            long targetState = s_originalTaskbarState;
            bool shouldRestore = s_modifiedAutoHide;

            if (!shouldRestore && TryReadPersistedOriginalState(out long persistedOrig))
            {
                targetState = persistedOrig;
                shouldRestore = true;
            }

            if (!shouldRestore) return;

            nint primary = FindWindowW("Shell_TrayWnd", null);
            if (primary != nint.Zero)
            {
                var setAbd = new APPBARDATA
                {
                    cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
                    hWnd = primary,
                    lParam = (nint)targetState
                };
                SHAppBarMessage(AbmSetState, ref setAbd);
            }

            s_modifiedAutoHide = false;
            ClearPersistedOriginalState();
        }
    }

    private static void PersistOriginalState(long state)
    {
        try
        {
            string? dir = Path.GetDirectoryName(s_stateMarkerPath);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(s_stateMarkerPath, state.ToString());
        }
        catch
        {
            // Non-fatal.
        }
    }

    private static bool TryReadPersistedOriginalState(out long state)
    {
        state = 0;
        try
        {
            if (File.Exists(s_stateMarkerPath) &&
                long.TryParse(File.ReadAllText(s_stateMarkerPath).Trim(), out long parsed))
            {
                state = parsed;
                return true;
            }
        }
        catch
        {
            // Ignore IO errors.
        }
        return false;
    }

    private static void ClearPersistedOriginalState()
    {
        try
        {
            if (File.Exists(s_stateMarkerPath)) File.Delete(s_stateMarkerPath);
        }
        catch
        {
            // Ignore IO errors.
        }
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
