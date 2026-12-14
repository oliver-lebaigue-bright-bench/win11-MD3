using System.Text.Json.Serialization;

namespace Win11Md3.Models;

public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 2;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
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
    public TaskbarLayoutSettings TaskbarLayout { get; set; } = new();

    public void Normalize()
    {
        ThemeMode = ThemeMode is "Light" or "Dark" or "System" ? ThemeMode : "System";
        ColorSource = ColorSource is "DynamicWallpaper" or "FigmaPurplePreset" ? ColorSource : "DynamicWallpaper";
        WeatherCity = string.IsNullOrWhiteSpace(WeatherCity) ? "Auto" : WeatherCity;
        PinnedStartAppIds ??= [];
        PinnedTaskbarAppIds ??= [];
        TaskbarLayout ??= new TaskbarLayoutSettings();
        TaskbarLayout.Normalize();
        if (SchemaVersion < CurrentSchemaVersion)
        {
            SchemaVersion = CurrentSchemaVersion;
        }
    }
}

public sealed class TaskbarLayoutSettings
{
    public static readonly string[] ValidDockSections = ["Start", "Search", "TaskView", "Explorer", "Apps"];

    public string Position { get; set; } = "Bottom"; // "Bottom", "Top", "Left", "Right"
    public string DockAlignment { get; set; } = "Center"; // "Left" (or Top), "Center", "Right" (or Bottom)
    public string CornerStyle { get; set; } = "Pill"; // "Pill", "Rounded", "Sharp"
    public bool SwapSidePills { get; set; }
    public bool ReserveWorkArea { get; set; } = true;

    public double PillHeight { get; set; } = 40;
    public double EdgeMargin { get; set; } = 8;
    public double SideMargin { get; set; } = 12;
    public double IconSpacing { get; set; } = 4;

    public bool ShowWeatherPill { get; set; } = true;
    public bool ShowTrayPill { get; set; } = true;
    public bool ShowSearchButton { get; set; } = true;
    public bool ShowTaskViewButton { get; set; } = true;
    public bool ShowExplorerButton { get; set; } = true;
    public bool ShowRunningUnpinnedApps { get; set; } = true;
    public bool ShowSystemIcons { get; set; } = true;
    public bool ShowDate { get; set; } = true;
    public bool Use24HourClock { get; set; }
    public bool ShowClockSeconds { get; set; }

    public List<string> DockSectionOrder { get; set; } = [.. ValidDockSections];

    [JsonIgnore]
    public bool IsVertical => Position is "Left" or "Right";

    public double GetVerticalThickness() => Math.Max(48, PillHeight);

    public double GetEffectiveThickness() => IsVertical ? GetVerticalThickness() : PillHeight;

    public double GetCornerRadius() => CornerStyle switch
    {
        "Sharp" => 6,
        "Rounded" => 12,
        _ => Math.Round(GetEffectiveThickness() / 2.0, 1)
    };

    public void Normalize()
    {
        Position = Position is "Top" or "Bottom" or "Left" or "Right" ? Position : "Bottom";
        DockAlignment = DockAlignment is "Left" or "Center" or "Right" ? DockAlignment : "Center";
        CornerStyle = CornerStyle is "Pill" or "Rounded" or "Sharp" ? CornerStyle : "Pill";

        PillHeight = Math.Clamp(Math.Round(PillHeight), 36, 52);
        EdgeMargin = Math.Clamp(Math.Round(EdgeMargin), 0, 24);
        SideMargin = Math.Clamp(Math.Round(SideMargin), 4, 32);
        IconSpacing = Math.Clamp(Math.Round(IconSpacing), 0, 12);

        var cleaned = new List<string>(ValidDockSections.Length);
        if (DockSectionOrder is not null)
        {
            foreach (var item in DockSectionOrder)
            {
                var canonical = ValidDockSections.FirstOrDefault(v => string.Equals(v, item, StringComparison.OrdinalIgnoreCase));
                if (canonical is not null && !cleaned.Contains(canonical, StringComparer.Ordinal))
                {
                    cleaned.Add(canonical);
                }
            }
        }
        foreach (var required in ValidDockSections)
        {
            if (!cleaned.Contains(required, StringComparer.Ordinal))
            {
                cleaned.Add(required);
            }
        }
        DockSectionOrder = cleaned;
    }

    public void ResetToDefaults()
    {
        Position = "Bottom";
        DockAlignment = "Center";
        CornerStyle = "Pill";
        SwapSidePills = false;
        ReserveWorkArea = true;
        PillHeight = 40;
        EdgeMargin = 8;
        SideMargin = 12;
        IconSpacing = 4;
        ShowWeatherPill = true;
        ShowTrayPill = true;
        ShowSearchButton = true;
        ShowTaskViewButton = true;
        ShowExplorerButton = true;
        ShowRunningUnpinnedApps = true;
        ShowSystemIcons = true;
        ShowDate = true;
        Use24HourClock = false;
        ShowClockSeconds = false;
        DockSectionOrder = [.. ValidDockSections];
    }
}
