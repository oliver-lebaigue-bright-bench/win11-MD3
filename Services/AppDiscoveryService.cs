using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Win11Md3.Models;

namespace Win11Md3.Services;

/// <summary>
/// Discovers real installed Windows applications (both Win32 desktop apps and UWP/MSIX apps)
/// using the documented Windows Shell AppsFolder COM API plus Start Menu shortcut fallback,
/// extracts real icons via IShellItemImageFactory, and launches apps cleanly in user-mode.
/// </summary>
public sealed class AppDiscoveryService
{
    private static readonly Guid FolderIdAppsFolder = new("1E87508D-89C2-42F0-8A7E-645A0F50CA58");
    private static readonly Guid BhidEnumItems = new("94F60519-2850-4924-AA5A-D15E84868039");

    private readonly List<InstalledApp> _apps = [];
    public IReadOnlyList<InstalledApp> Apps => _apps;

    public event EventHandler? AppsLoaded;
    public event EventHandler? IconsUpdated;

    public Task LoadAppsAsync()
    {
        var tcs = new TaskCompletionSource();
        var staThread = new Thread(() =>
        {
            try
            {
                var discovered = new Dictionary<string, InstalledApp>(StringComparer.OrdinalIgnoreCase);

                // Phase 1 (<150ms): enumerate all apps cleanly without blocking on 200+ icon extractions
                var shellItems = DiscoverViaAppsFolderMetadataOnly(discovered);

                if (discovered.Count < 10)
                {
                    DiscoverViaStartMenuShortcuts(discovered);
                }

                var sorted = discovered.Values
                    .Where(a => !string.IsNullOrWhiteSpace(a.Name))
                    .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                lock (_apps)
                {
                    _apps.Clear();
                    _apps.AddRange(sorted);
                }

                AppsLoaded?.Invoke(this, EventArgs.Empty);

                // Phase 2: Extract crisp full-color icons on STA thread, prioritizing likely/pinned apps first
                var priorityNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "Microsoft Edge", "File Explorer", "Settings", "Notepad", "Calculator",
                    "Paint", "Photos", "Microsoft Store", "Terminal", "Snipping Tool",
                    "Clock", "Calendar", "Mail", "Task Manager", "Control Panel",
                    "Visual Studio Code", "Google Chrome", "Chrome", "PowerShell"
                };

                var orderedItems = shellItems
                    .OrderByDescending(x => priorityNames.Any(p => x.App.Name.Contains(p, StringComparison.OrdinalIgnoreCase)))
                    .ToList();

                int batch = 0;
                foreach (var entry in orderedItems)
                {
                    try
                    {
                        entry.App.Icon = ExtractShellItemIcon(entry.Item, 48);
                        batch++;
                        if (batch == 20 || batch % 50 == 0)
                        {
                            IconsUpdated?.Invoke(this, EventArgs.Empty);
                        }
                    }
                    catch { /* skip */ }
                    finally
                    {
                        Marshal.ReleaseComObject(entry.Item);
                    }
                }

                IconsUpdated?.Invoke(this, EventArgs.Empty);
                tcs.TrySetResult();
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "Win11Md3-AppDiscovery-STA"
        };
        staThread.SetApartmentState(ApartmentState.STA);
        staThread.Start();
        return tcs.Task;
    }

    public IReadOnlyList<InstalledApp> Search(string query)
    {
        lock (_apps)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return _apps.ToList();
            }

            string q = query.Trim();
            return _apps
                .Where(a => a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                            (a.ExecutableName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false))
                .OrderByDescending(a => a.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public InstalledApp? FindById(string id)
    {
        lock (_apps)
        {
            return _apps.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
        }
    }

    public InstalledApp? FindByProcessName(string processName, string? executablePath = null)
    {
        if (string.IsNullOrWhiteSpace(processName)) return null;
        string? parentDir = null;
        if (!string.IsNullOrWhiteSpace(executablePath))
        {
            try
            {
                parentDir = Path.GetFileName(Path.GetDirectoryName(executablePath));
            }
            catch
            {
                parentDir = null;
            }
        }

        lock (_apps)
        {
            // Tier 1: Exact executable path match
            if (!string.IsNullOrWhiteSpace(executablePath))
            {
                var exactPath = _apps.FirstOrDefault(a =>
                    string.Equals(a.LaunchTarget, executablePath, StringComparison.OrdinalIgnoreCase));
                if (exactPath is not null) return exactPath;
            }

            // Tier 2: Exact ExecutableName match
            var exactExe = _apps.FirstOrDefault(a =>
                !string.IsNullOrWhiteSpace(a.ExecutableName) &&
                string.Equals(a.ExecutableName, processName, StringComparison.OrdinalIgnoreCase));
            if (exactExe is not null) return exactExe;

            // Tier 3: Exact file name (without extension) match on non-shell LaunchTarget paths
            var exactFile = _apps.FirstOrDefault(a =>
                !a.LaunchTarget.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetFileNameWithoutExtension(a.LaunchTarget), processName, StringComparison.OrdinalIgnoreCase));
            if (exactFile is not null) return exactFile;

            // Tier 4: Exact display name match (ignoring spaces)
            var exactName = _apps.FirstOrDefault(a =>
                string.Equals(a.Name.Replace(" ", ""), processName, StringComparison.OrdinalIgnoreCase));
            if (exactName is not null) return exactName;

            // Tier 5: Parent install folder name match (e.g. "Microsoft VS Code")
            if (!string.IsNullOrWhiteSpace(parentDir) && parentDir.Length >= 4)
            {
                var byFolder = _apps.FirstOrDefault(a =>
                    string.Equals(a.Name, parentDir, StringComparison.OrdinalIgnoreCase));
                if (byFolder is not null) return byFolder;
            }

            return null;
        }
    }

    /// <summary>
    /// Selects sensible default Start pins ONLY from apps actually installed on this machine.
    /// </summary>
    public List<string> PickDefaultStartPins()
    {
        string[] preferred =
        [
            "Microsoft Edge", "File Explorer", "Settings", "Notepad", "Calculator",
            "Paint", "Photos", "Microsoft Store", "Terminal", "Snipping Tool",
            "Clock", "Calendar", "Mail", "Task Manager", "Control Panel",
            "Visual Studio Code", "Chrome", "PowerShell"
        ];

        return PickMatchingIds(preferred, maxCount: 18);
    }

    /// <summary>
    /// Selects sensible default Taskbar pins ONLY from apps actually installed on this machine.
    /// </summary>
    public List<string> PickDefaultTaskbarPins()
    {
        string[] preferred =
        [
            "Microsoft Edge", "Microsoft Store", "Terminal", "Settings", "Notepad"
        ];

        return PickMatchingIds(preferred, maxCount: 4);
    }

    private List<string> PickMatchingIds(string[] preferredNames, int maxCount)
    {
        var result = new List<string>();
        lock (_apps)
        {
            foreach (var name in preferredNames)
            {
                var match = _apps.FirstOrDefault(a =>
                    string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase) ||
                    a.Name.Contains(name, StringComparison.OrdinalIgnoreCase));

                if (match is not null && !result.Contains(match.Id, StringComparer.OrdinalIgnoreCase))
                {
                    result.Add(match.Id);
                    if (result.Count >= maxCount) break;
                }
            }

            // Fill remaining slots with real installed apps if fewer matched
            if (result.Count < Math.Min(maxCount, 6))
            {
                foreach (var app in _apps)
                {
                    if (!result.Contains(app.Id, StringComparer.OrdinalIgnoreCase))
                    {
                        result.Add(app.Id);
                        if (result.Count >= Math.Min(maxCount, 12)) break;
                    }
                }
            }
        }

        return result;
    }

    public static bool LaunchApp(InstalledApp app)
    {
        try
        {
            if (app.IsUwp || app.LaunchTarget.StartsWith("shell:AppsFolder\\", StringComparison.OrdinalIgnoreCase))
            {
                string arg = app.LaunchTarget.StartsWith("shell:AppsFolder\\", StringComparison.OrdinalIgnoreCase)
                    ? app.LaunchTarget
                    : $"shell:AppsFolder\\{app.LaunchTarget}";

                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = arg,
                    UseShellExecute = true
                });
                return true;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = app.LaunchTarget,
                Arguments = app.Arguments ?? string.Empty,
                WorkingDirectory = app.WorkingDirectory ?? string.Empty,
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static List<(InstalledApp App, IShellItem Item)> DiscoverViaAppsFolderMetadataOnly(Dictionary<string, InstalledApp> target)
    {
        var captured = new List<(InstalledApp, IShellItem)>();
        try
        {
            var folderGuid = FolderIdAppsFolder;
            var shellItemIid = typeof(IShellItem).GUID;
            int hr = SHGetKnownFolderItem(ref folderGuid, 0, nint.Zero, ref shellItemIid, out var appsFolder);
            if (hr != 0 || appsFolder is null) return captured;

            var bhid = BhidEnumItems;
            var enumIid = typeof(IEnumShellItems).GUID;
            hr = appsFolder.BindToHandler(nint.Zero, ref bhid, ref enumIid, out var enumObj);
            if (hr != 0 || enumObj is not IEnumShellItems enumerator) return captured;

            while (enumerator.Next(1, out var item, out uint fetched) == 0 && fetched == 1 && item is not null)
            {
                bool kept = false;
                try
                {
                    item.GetDisplayName(SigdnNormalDisplay, out string? name);
                    item.GetDisplayName(SigdnDesktopAbsoluteParsing, out string? parsingName);

                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(parsingName))
                    {
                        continue;
                    }

                    string aumid = parsingName;
                    int lastSlash = parsingName.LastIndexOf('\\');
                    if (lastSlash >= 0 && lastSlash < parsingName.Length - 1)
                    {
                        aumid = parsingName[(lastSlash + 1)..];
                    }

                    string id = $"appsfolder:{aumid}";
                    if (target.ContainsKey(id)) continue;

                    string? exeHint = ExtractExecutableHint(aumid, name);

                    var app = new InstalledApp
                    {
                        Id = id,
                        Name = name.Trim(),
                        LaunchTarget = $"shell:AppsFolder\\{aumid}",
                        IsUwp = true,
                        ExecutableName = exeHint
                    };
                    target[id] = app;
                    captured.Add((app, item));
                    kept = true;
                }
                catch
                {
                    // Skip unreadable shell item.
                }
                finally
                {
                    if (!kept) Marshal.ReleaseComObject(item);
                }
            }

            Marshal.ReleaseComObject(enumerator);
            Marshal.ReleaseComObject(appsFolder);
        }
        catch
        {
            // Fallback will handle Start Menu shortcuts.
        }
        return captured;
    }

    private static void DiscoverViaStartMenuShortcuts(Dictionary<string, InstalledApp> target)
    {
        string[] dirs =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs")
        ];

        foreach (var root in dirs)
        {
            if (!Directory.Exists(root)) continue;
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories);
            }
            catch
            {
                continue;
            }

            foreach (var lnk in files)
            {
                string name = Path.GetFileNameWithoutExtension(lnk);
                if (name.Contains("Uninstall", StringComparison.OrdinalIgnoreCase)) continue;
                if (target.Values.Any(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))) continue;

                string id = $"lnk:{lnk.ToLowerInvariant()}";
                target[id] = new InstalledApp
                {
                    Id = id,
                    Name = name,
                    LaunchTarget = lnk,
                    IsUwp = false,
                    ExecutableName = name,
                    Icon = ExtractIconForPath(lnk)
                };
            }
        }
    }

    private static string? ExtractExecutableHint(string aumid, string displayName)
    {
        if (aumid.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetFileNameWithoutExtension(aumid);
        }

        if (aumid.Contains("MicrosoftEdge", StringComparison.OrdinalIgnoreCase) ||
            displayName.Equals("Microsoft Edge", StringComparison.OrdinalIgnoreCase))
        {
            return "msedge";
        }
        if (aumid.Equals("Chrome", StringComparison.OrdinalIgnoreCase) ||
            displayName.Equals("Google Chrome", StringComparison.OrdinalIgnoreCase) ||
            displayName.Equals("Chrome", StringComparison.OrdinalIgnoreCase))
        {
            return "chrome";
        }
        if (aumid.Equals("Microsoft.Windows.Explorer", StringComparison.OrdinalIgnoreCase) ||
            displayName.Equals("File Explorer", StringComparison.OrdinalIgnoreCase))
        {
            return "explorer";
        }
        if (aumid.Contains("WindowsTerminal", StringComparison.OrdinalIgnoreCase) ||
            displayName.Equals("Terminal", StringComparison.OrdinalIgnoreCase) ||
            displayName.Equals("Windows Terminal", StringComparison.OrdinalIgnoreCase))
        {
            return "WindowsTerminal";
        }
        if (aumid.Contains("WindowsNotepad", StringComparison.OrdinalIgnoreCase) ||
            displayName.Equals("Notepad", StringComparison.OrdinalIgnoreCase))
        {
            return "Notepad";
        }
        if (aumid.Contains("VisualStudioCode", StringComparison.OrdinalIgnoreCase) ||
            displayName.Equals("Visual Studio Code", StringComparison.OrdinalIgnoreCase) ||
            displayName.Equals("VS Code", StringComparison.OrdinalIgnoreCase))
        {
            return "Code";
        }
        if (aumid.Contains("opencode", StringComparison.OrdinalIgnoreCase) ||
            displayName.Equals("OpenCode", StringComparison.OrdinalIgnoreCase))
        {
            return "OpenCode";
        }
        return null;
    }

    public static ImageSource? ExtractIconForPath(string filePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(filePath)) return null;

            var shfi = new SHFILEINFO();
            nint res = SHGetFileInfo(filePath, 0, ref shfi, (uint)Marshal.SizeOf(shfi), ShgfiIcon | ShgfiLargeIcon);
            if (res == nint.Zero || shfi.hIcon == nint.Zero) return null;

            try
            {
                var bmp = Imaging.CreateBitmapSourceFromHIcon(
                    shfi.hIcon,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromWidthAndHeight(32, 32));
                bmp.Freeze();
                return bmp;
            }
            finally
            {
                DestroyIcon(shfi.hIcon);
            }
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? ExtractShellItemIcon(IShellItem item, int size)
    {
        if (item is not IShellItemImageFactory factory) return null;
        try
        {
            // SIIGBF_RESIZETOFIT (0x00) returns full-color Windows 11 UWP/MSIX app icons and Win32 icons
            int hr = factory.GetImage(new SIZE { cx = size, cy = size }, SiigbfResizeToFit, out nint hBitmap);
            if (hr != 0 || hBitmap == nint.Zero)
            {
                hr = factory.GetImage(new SIZE { cx = size, cy = size }, SiigbfBiggerSizeOk, out hBitmap);
                if (hr != 0 || hBitmap == nint.Zero) return null;
            }

            try
            {
                var bmp = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    nint.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromWidthAndHeight(size, size));
                bmp.Freeze();
                return bmp;
            }
            finally
            {
                DeleteObject(hBitmap);
            }
        }
        catch
        {
            return null;
        }
    }

    private const uint SigdnNormalDisplay = 0x00000000;
    private const uint SigdnDesktopAbsoluteParsing = 0x80028000;
    private const uint SiigbfResizeToFit = 0x00000000;
    private const uint SiigbfBiggerSizeOk = 0x00000001;
    private const uint ShgfiIcon = 0x000000100;
    private const uint ShgfiLargeIcon = 0x000000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int cx; public int cy; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public nint hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(nint pbc, ref Guid bhid, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        [PreserveSig] int GetParent(out IShellItem ppsi);
        [PreserveSig] int GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
        [PreserveSig] int GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
        [PreserveSig] int Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("70629033-E363-4A28-A567-0DB78006E6D7")]
    private interface IEnumShellItems
    {
        [PreserveSig] int Next(uint celt, out IShellItem rgelt, out uint pceltFetched);
        [PreserveSig] int Skip(uint celt);
        [PreserveSig] int Reset();
        [PreserveSig] int Clone(out IEnumShellItems ppenum);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B")]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, uint flags, out nint phbm);
    }

    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern int SHGetKnownFolderItem(ref Guid rfid, uint flags, nint hToken, ref Guid riid, out IShellItem ppv);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint hObject);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint hIcon);
}
