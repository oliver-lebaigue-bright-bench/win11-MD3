namespace Win11Md3.Models;

public sealed class AppSettings
{
    public bool OnboardingCompleted { get; set; }
    public string ThemeMode { get; set; } = "System"; // "Light", "Dark", "System"
    public string ColorSource { get; set; } = "DynamicWallpaper"; // "DynamicWallpaper", "FigmaPurplePreset"
    public string? CustomSeedHex { get; set; }
    public bool LaunchAtSignIn { get; set; }
    public bool ShowOnAllMonitors { get; set; } = true;
    public bool HideNativeTaskbar { get; set; } = true;
    public bool AutoHideOnFullscreen { get; set; } = true;
    public bool ReducedMotion { get; set; }
    public string WeatherCity { get; set; } = "Auto";
    public List<string> PinnedStartAppIds { get; set; } = [];
    public List<string> PinnedTaskbarAppIds { get; set; } = [];
}
