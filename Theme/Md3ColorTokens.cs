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
    FigmaPurplePreset
}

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
    // Floating shell & panel tokens extracted directly from Figma (FQDhlEGNYBELiz9MI1per3)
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
    /// <summary>
    /// Exact Purple Windows Bloom Light palette extracted from Figma frames:
    /// Taskbar 239:6516, Start Menu 239:6691, Quick Settings 239:6708, Explorer 239:7352, Onboarding 239:6558.
    /// </summary>
    public static readonly Md3ColorScheme FigmaPurpleLight = new(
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
    /// Exact Purple Windows Bloom Dark palette extracted from Figma frames:
    /// Taskbar 239:6517, Start Menu 239:6687, Quick Settings 239:6710, Theme Dark 239:6638.
    /// </summary>
    public static readonly Md3ColorScheme FigmaPurpleDark = new(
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

    public static Md3ColorScheme GetFigmaPreset(Md3ThemeMode mode) =>
        mode == Md3ThemeMode.Dark ? FigmaPurpleDark : FigmaPurpleLight;

    public static SolidColorBrush BrushFromHex(string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public static Color ColorFromHex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
