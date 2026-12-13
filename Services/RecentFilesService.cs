using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Win11Md3.Models;

namespace Win11Md3.Services;

/// <summary>
/// Reads real recently accessed files from Windows' %APPDATA%\Microsoft\Windows\Recent folder
/// and resolves shortcut targets safely in user mode. Never hardcodes mockup files.
/// </summary>
public static class RecentFilesService
{
    public static List<RecentFileItem> LoadRecentFiles(int maxCount = 12)
    {
        var items = new List<RecentFileItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string recentDir = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
        if (Directory.Exists(recentDir))
        {
            try
            {
                var shortcuts = new DirectoryInfo(recentDir)
                    .EnumerateFiles("*.lnk")
                    .OrderByDescending(f => f.LastWriteTime)
                    .Take(maxCount * 4);

                foreach (var lnk in shortcuts)
                {
                    string? target = ResolveShortcutTarget(lnk.FullName);
                    if (string.IsNullOrWhiteSpace(target) || !File.Exists(target)) continue;
                    if (!seen.Add(target)) continue;

                    var fi = new FileInfo(target);
                    string location = fi.Directory?.Name ?? Path.GetPathRoot(target) ?? "Local";
                    items.Add(new RecentFileItem
                    {
                        Name = Path.GetFileName(target),
                        TargetPath = target,
                        LastModified = fi.LastWriteTime,
                        Subtitle = FormatRelativeTime(fi.LastWriteTime),
                        LocationName = location,
                        Icon = AppDiscoveryService.ExtractIconForPath(target)
                    });

                    if (items.Count >= maxCount) break;
                }
            }
            catch
            {
                // Ignore inaccessible entries.
            }
        }

        // If Recent folder has fewer items, supplement with real recently modified files in Documents/Downloads
        if (items.Count < maxCount)
        {
            string[] fallbackDirs =
            [
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            ];

            foreach (var dir in fallbackDirs)
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    var files = new DirectoryInfo(dir)
                        .EnumerateFiles()
                        .Where(f => (f.Attributes & FileAttributes.Hidden) == 0 && !f.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(f => f.LastWriteTime)
                        .Take(6);

                    foreach (var fi in files)
                    {
                        if (!seen.Add(fi.FullName)) continue;
                        items.Add(new RecentFileItem
                        {
                            Name = fi.Name,
                            TargetPath = fi.FullName,
                            LastModified = fi.LastWriteTime,
                            Subtitle = FormatRelativeTime(fi.LastWriteTime),
                            LocationName = fi.Directory?.Name ?? "User",
                            Icon = AppDiscoveryService.ExtractIconForPath(fi.FullName)
                        });
                        if (items.Count >= maxCount) break;
                    }
                }
                catch { /* ignore */ }

                if (items.Count >= maxCount) break;
            }
        }

        return items.OrderByDescending(i => i.LastModified).Take(maxCount).ToList();
    }

    public static void OpenFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch { /* ignore */ }
    }

    public static string FormatRelativeTime(DateTime timestamp)
    {
        var delta = DateTime.Now - timestamp;
        if (delta.TotalMinutes < 1) return "Just now";
        if (delta.TotalMinutes < 60) return $"{(int)delta.TotalMinutes}m ago";
        if (delta.TotalHours < 24 && timestamp.Date == DateTime.Today) return $"{(int)delta.TotalHours}h ago";
        if (timestamp.Date == DateTime.Today.AddDays(-1)) return $"Yesterday at {timestamp:h:mm tt}";
        return timestamp.ToString("MMM d, yyyy");
    }

    private static string? ResolveShortcutTarget(string shortcutPath)
    {
        IShellLinkW? link = null;
        try
        {
            link = (IShellLinkW)new ShellLink();
            ((IPersistFile)link).Load(shortcutPath, 0);
            var sb = new StringBuilder(520);
            link.GetPath(sb, sb.Capacity, nint.Zero, 0);
            var resolved = sb.ToString().Trim();
            return string.IsNullOrWhiteSpace(resolved) ? null : resolved;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (link is not null) Marshal.ReleaseComObject(link);
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, nint pfd, uint fFlags);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010B-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        [PreserveSig] int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
    }
}
