using System.Windows.Media;

namespace Win11Md3.Theme;

public enum Md3ThemeMode
{
    Light,
    Dark
}

public enum Md3ColorSource
{
    DynamicWallpaper,
    ManualPreset
}

public sealed record Md3ColorPreset(
    string Id,
    string Name,
    string SeedHex,
    string PreviewContainerHex,
    string PreviewAccentHex
);

public sealed record Md3ColorScheme(
    string Primary,
    string OnPrimary,
    string PrimaryContainer,
    string OnPrimaryContainer,
    string Secondary,
    string OnSecondary,
    string SecondaryContainer,
    string OnSecondaryContainer,
    string Tertiary,
    string OnTertiary,
    string TertiaryContainer,
    string OnTertiaryContainer,
    string Error,
    string OnError,
    string ErrorContainer,
    string OnErrorContainer,
    string Surface,
    string SurfaceDim,
    string SurfaceBright,
    string SurfaceContainerLowest,
    string SurfaceContainerLow,
    string SurfaceContainer,
    string SurfaceContainerHigh,
    string SurfaceContainerHighest,
    string OnSurface,
    string OnSurfaceVariant,
    string Outline,
    string OutlineVariant,
    string InverseSurface,
    string InverseOnSurface,
    string InversePrimary,
    string Scrim,
    string StateHover,
    string StatePressed,
    // Floating shell & panel surface tokens
    string TaskbarSurface,
    string TaskbarDockSurface,
    string ShellSurface,
    string ShellBorder,
    string TileRestSurface,
    string TileRestBorder,
    string ShadowColor
);

public static class Md3ColorTokens
{
    public const string DefaultPresetId = "lavender-bloom";

    /// <summary>
    /// Curated Material Design 3 manual color schemes available as overrides to Dynamic Wallpaper theming.
    /// </summary>
    public static IReadOnlyList<Md3ColorPreset> ManualPresets { get; } =
    [
        new("lavender-bloom", "Lavender Bloom", "#6750A4", "#EADDFF", "#7D5260"),
        new("ocean-sapphire", "Ocean Sapphire", "#1B6EF3", "#D6E3FF", "#4E6892"),
        new("emerald-grove", "Emerald Grove", "#1D8348", "#C8F7D6", "#3E6B56"),
        new("sunset-coral", "Sunset Coral", "#D94E34", "#FFDBD2", "#8F5139"),
        new("rose-quartz", "Rose Quartz", "#C23B72", "#FFD8E6", "#7E5260"),
        new("amber-gold", "Amber Gold", "#B87503", "#FFDF9E", "#755C30"),
        new("teal-lagoon", "Teal Lagoon", "#00797F", "#B2F0F4", "#48656A"),
        new("crimson-velvet", "Crimson Velvet", "#B32638", "#FFDAD9", "#7C5257"),
        new("indigo-night", "Indigo Night", "#3F51B5", "#DDE1FF", "#5D5C79"),
        new("sage-moss", "Sage Moss", "#536E48", "#D6F0C8", "#5A6552"),
        new("magenta-pulse", "Magenta Pulse", "#9C27B0", "#FCD7FF", "#7B5270"),
        new("slate-graphite", "Slate Graphite", "#526071", "#D6E3F4", "#655E70")
    ];

    public static Md3ColorPreset FindPreset(string? presetId)
    {
        if (!string.IsNullOrWhiteSpace(presetId))
        {
            var match = ManualPresets.FirstOrDefault(p =>
                string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.Name, presetId, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
        }
        return ManualPresets[0];
    }

    /// <summary>
    /// Hand-tuned Lavender Bloom Light palette for Material Design 3 shell surfaces.
    /// </summary>
    public static readonly Md3ColorScheme LavenderBloomLight = new(
        Primary: "#6750A4",
        OnPrimary: "#FFFFFF",
        PrimaryContainer: "#EADDFF",
        OnPrimaryContainer: "#210F42",
        Secondary: "#625B71",
        OnSecondary: "#FFFFFF",
        SecondaryContainer: "#E8DEF8",
        OnSecondaryContainer: "#1D192B",
        Tertiary: "#7D5260",
        OnTertiary: "#FFFFFF",
        TertiaryContainer: "#FFD8E4",
        OnTertiaryContainer: "#31111D",
        Error: "#B3261E",
        OnError: "#FFFFFF",
        ErrorContainer: "#F9DEDC",
        OnErrorContainer: "#410E0B",
        Surface: "#FDF8FF",
        SurfaceDim: "#DED8E1",
        SurfaceBright: "#FDF8FF",
        SurfaceContainerLowest: "#FFFFFF",
        SurfaceContainerLow: "#F7F0FA",
        SurfaceContainer: "#F0E9F6",
        SurfaceContainerHigh: "#E9E0F0",
        SurfaceContainerHighest: "#E2D7EC",
        OnSurface: "#211A29",
        OnSurfaceVariant: "#584E64",
        Outline: "#79747E",
        OutlineVariant: "#CFC2D8",
        InverseSurface: "#302837",
        InverseOnSurface: "#F5ECFA",
        InversePrimary: "#D0BCFF",
        Scrim: "#52000000",
        StateHover: "#14211A29",
        StatePressed: "#1F211A29",
        TaskbarSurface: "#FAF7F0FA",
        TaskbarDockSurface: "#FAF0E9F6",
        ShellSurface: "#F7F0E9F6",
        ShellBorder: "#A6CFC2D8",
        TileRestSurface: "#B3FFFFFF",
        TileRestBorder: "#0F000000",
        ShadowColor: "#26322347"
    );

    /// <summary>
    /// Hand-tuned Lavender Bloom Dark palette for Material Design 3 shell surfaces.
    /// </summary>
    public static readonly Md3ColorScheme LavenderBloomDark = new(
        Primary: "#D0BCFF",
        OnPrimary: "#211A29",
        PrimaryContainer: "#4F378B",
        OnPrimaryContainer: "#EADDFF",
        Secondary: "#CCC2DC",
        OnSecondary: "#332D41",
        SecondaryContainer: "#4A4458",
        OnSecondaryContainer: "#E8DEF8",
        Tertiary: "#EFB8C8",
        OnTertiary: "#492532",
        TertiaryContainer: "#633B48",
        OnTertiaryContainer: "#FFD8E4",
        Error: "#F2B8B5",
        OnError: "#601410",
        ErrorContainer: "#8C1D18",
        OnErrorContainer: "#F9DEDC",
        Surface: "#18141C",
        SurfaceDim: "#141018",
        SurfaceBright: "#383040",
        SurfaceContainerLowest: "#120E16",
        SurfaceContainerLow: "#1E1923",
        SurfaceContainer: "#26202C",
        SurfaceContainerHigh: "#302837",
        SurfaceContainerHighest: "#3B3244",
        OnSurface: "#F5ECFA",
        OnSurfaceVariant: "#CFC2D8",
        Outline: "#938F99",
        OutlineVariant: "#53485D",
        InverseSurface: "#F5ECFA",
        InverseOnSurface: "#26202C",
        InversePrimary: "#6750A4",
        Scrim: "#80000000",
        StateHover: "#14F5ECFA",
        StatePressed: "#1FF5ECFA",
        TaskbarSurface: "#FA1E1923",
        TaskbarDockSurface: "#FA26202C",
        ShellSurface: "#F826202C",
        ShellBorder: "#A653485D",
        TileRestSurface: "#0FFFFFFF",
        TileRestBorder: "#17FFFFFF",
        ShadowColor: "#520B0613"
    );

    public static Md3ColorScheme GetDefaultPreset(Md3ThemeMode mode) =>
        mode == Md3ThemeMode.Dark ? LavenderBloomDark : LavenderBloomLight;

    public static Md3ColorScheme GetPresetScheme(string? presetId, Md3ThemeMode mode)
    {
        var preset = FindPreset(presetId);
        if (string.Equals(preset.Id, DefaultPresetId, StringComparison.OrdinalIgnoreCase))
        {
            return GetDefaultPreset(mode);
        }
        return HctColorEngine.GenerateScheme(ColorFromHex(preset.SeedHex), mode);
    }

    public static SolidColorBrush BrushFromHex(string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public static Color ColorFromHex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
