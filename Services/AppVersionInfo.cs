using System.Reflection;
using System.Runtime.InteropServices;
using Win11Md3.Models;

namespace Win11Md3.Services;

/// <summary>
/// Single source of truth for application semantic version, build metadata, and config schema version,
/// read directly from assembly attributes populated by Win11Md3.csproj.
/// </summary>
public static class AppVersionInfo
{
    public static string SemanticVersion { get; } = ResolveSemanticVersion();
    public static string DisplayVersion => $"v{SemanticVersion}";
    public static int ConfigSchemaVersion => AppSettings.CurrentSchemaVersion;

    public static string BuildChannel =>
#if DEBUG
        "Debug";
#else
        "Release";
#endif

    public static string RuntimeSummary => $"{RuntimeInformation.FrameworkDescription} (WPF)";

    public static string FullVersionLine => $"{DisplayVersion} ({BuildChannel}) • Config schema v{ConfigSchemaVersion}";

    private static string ResolveSemanticVersion()
    {
        var asm = typeof(AppVersionInfo).Assembly;
        var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            int plusIdx = info.IndexOf('+');
            return plusIdx > 0 ? info[..plusIdx] : info;
        }

        var ver = asm.GetName().Version;
        return ver is not null ? $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}" : "1.0.0";
    }
}
