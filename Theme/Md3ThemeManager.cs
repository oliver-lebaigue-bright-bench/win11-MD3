using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Win11Md3.Theme;

public static class Md3ThemeManager
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpRound = 2;

    public static Md3ThemeMode CurrentMode { get; private set; } = Md3ThemeMode.Light;
    public static Md3ColorSource CurrentSource { get; private set; } = Md3ColorSource.DynamicWallpaper;
    public static string CurrentPresetId { get; private set; } = Md3ColorTokens.DefaultPresetId;
    public static Md3ColorPreset CurrentPreset => Md3ColorTokens.FindPreset(CurrentPresetId);
    public static Color CurrentSeedColor { get; private set; } = (Color)ColorConverter.ConvertFromString("#6750A4");
    public static Md3ColorScheme CurrentScheme { get; private set; } = Md3ColorTokens.LavenderBloomLight;
    public static WallpaperExtractionResult? LastWallpaperResult { get; private set; }

    public static event EventHandler? ThemeChanged;

    public static Md3ThemeMode DetectWindowsThemeMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int light && light == 0)
            {
                return Md3ThemeMode.Dark;
            }
        }
        catch
        {
            // Default to Light if unavailable.
        }

        return Md3ThemeMode.Light;
    }

    public static void ApplyWallpaperResult(WallpaperExtractionResult result)
    {
        LastWallpaperResult = result;
        if (CurrentSource == Md3ColorSource.DynamicWallpaper)
        {
            CurrentSeedColor = result.SeedColor;
            ApplyTheme(CurrentMode, CurrentSource, result.Succeeded ? result.SeedColor : null);
        }
        else
        {
            ThemeChanged?.Invoke(null, EventArgs.Empty);
        }
    }

    public static void ApplyTheme(Md3ThemeMode mode, Md3ColorSource source, Color? seedOverride = null, string? presetId = null)
    {
        CurrentMode = mode;
        CurrentSource = source;
        if (!string.IsNullOrWhiteSpace(presetId))
        {
            CurrentPresetId = Md3ColorTokens.FindPreset(presetId).Id;
        }

        Md3ColorScheme scheme;
        if (source == Md3ColorSource.ManualPreset)
        {
            var preset = Md3ColorTokens.FindPreset(CurrentPresetId);
            CurrentPresetId = preset.Id;
            CurrentSeedColor = Md3ColorTokens.ColorFromHex(preset.SeedHex);
            scheme = Md3ColorTokens.GetPresetScheme(preset.Id, mode);
        }
        else
        {
            var effectiveSeed = seedOverride
                ?? (LastWallpaperResult is { Succeeded: true } r ? r.SeedColor : (Color?)null);

            if (effectiveSeed.HasValue)
            {
                CurrentSeedColor = effectiveSeed.Value;
                scheme = HctColorEngine.GenerateScheme(effectiveSeed.Value, mode);
            }
            else
            {
                // Fallback to default Lavender Bloom palette if wallpaper could not be read
                CurrentSeedColor = (Color)ColorConverter.ConvertFromString("#6750A4");
                scheme = Md3ColorTokens.GetDefaultPreset(mode);
            }
        }

        CurrentScheme = scheme;

        if (Application.Current is null)
        {
            return;
        }

        void UpdateResources()
        {
            var res = Application.Current.Resources;

            SetColorAndBrush(res, "Md3Primary", scheme.Primary);
            SetColorAndBrush(res, "Md3OnPrimary", scheme.OnPrimary);
            SetColorAndBrush(res, "Md3PrimaryContainer", scheme.PrimaryContainer);
            SetColorAndBrush(res, "Md3OnPrimaryContainer", scheme.OnPrimaryContainer);

            SetColorAndBrush(res, "Md3Secondary", scheme.Secondary);
            SetColorAndBrush(res, "Md3OnSecondary", scheme.OnSecondary);
            SetColorAndBrush(res, "Md3SecondaryContainer", scheme.SecondaryContainer);
            SetColorAndBrush(res, "Md3OnSecondaryContainer", scheme.OnSecondaryContainer);

            SetColorAndBrush(res, "Md3Tertiary", scheme.Tertiary);
            SetColorAndBrush(res, "Md3OnTertiary", scheme.OnTertiary);
            SetColorAndBrush(res, "Md3TertiaryContainer", scheme.TertiaryContainer);
            SetColorAndBrush(res, "Md3OnTertiaryContainer", scheme.OnTertiaryContainer);

            SetColorAndBrush(res, "Md3Error", scheme.Error);
            SetColorAndBrush(res, "Md3OnError", scheme.OnError);
            SetColorAndBrush(res, "Md3ErrorContainer", scheme.ErrorContainer);
            SetColorAndBrush(res, "Md3OnErrorContainer", scheme.OnErrorContainer);

            SetColorAndBrush(res, "Md3Surface", scheme.Surface);
            SetColorAndBrush(res, "Md3SurfaceDim", scheme.SurfaceDim);
            SetColorAndBrush(res, "Md3SurfaceBright", scheme.SurfaceBright);
            SetColorAndBrush(res, "Md3SurfaceContainerLowest", scheme.SurfaceContainerLowest);
            SetColorAndBrush(res, "Md3SurfaceContainerLow", scheme.SurfaceContainerLow);
            SetColorAndBrush(res, "Md3SurfaceContainer", scheme.SurfaceContainer);
            SetColorAndBrush(res, "Md3SurfaceContainerHigh", scheme.SurfaceContainerHigh);
            SetColorAndBrush(res, "Md3SurfaceContainerHighest", scheme.SurfaceContainerHighest);

            SetColorAndBrush(res, "Md3OnSurface", scheme.OnSurface);
            SetColorAndBrush(res, "Md3OnSurfaceVariant", scheme.OnSurfaceVariant);
            SetColorAndBrush(res, "Md3Outline", scheme.Outline);
            SetColorAndBrush(res, "Md3OutlineVariant", scheme.OutlineVariant);

            SetColorAndBrush(res, "Md3InverseSurface", scheme.InverseSurface);
            SetColorAndBrush(res, "Md3InverseOnSurface", scheme.InverseOnSurface);
            SetColorAndBrush(res, "Md3InversePrimary", scheme.InversePrimary);
            SetColorAndBrush(res, "Md3Scrim", scheme.Scrim);

            SetColorAndBrush(res, "Md3StateHover", scheme.StateHover);
            SetColorAndBrush(res, "Md3StatePressed", scheme.StatePressed);

            // Shell-specific MD3 floating surface tokens
            SetColorAndBrush(res, "Md3TaskbarSurface", scheme.TaskbarSurface);
            SetColorAndBrush(res, "Md3TaskbarDockSurface", scheme.TaskbarDockSurface);
            SetColorAndBrush(res, "Md3ShellSurface", scheme.ShellSurface);
            SetColorAndBrush(res, "Md3ShellBorder", scheme.ShellBorder);
            SetColorAndBrush(res, "Md3TileRestSurface", scheme.TileRestSurface);
            SetColorAndBrush(res, "Md3TileRestBorder", scheme.TileRestBorder);
            res["Md3ShadowColor"] = Md3ColorTokens.ColorFromHex(scheme.ShadowColor);

            foreach (Window window in Application.Current.Windows)
            {
                ApplyWindowAttributes(window);
            }

            ThemeChanged?.Invoke(null, EventArgs.Empty);
        }

        if (Application.Current.Dispatcher.CheckAccess())
        {
            UpdateResources();
        }
        else
        {
            Application.Current.Dispatcher.Invoke(UpdateResources);
        }
    }

    public static void ToggleMode()
    {
        var next = CurrentMode == Md3ThemeMode.Light ? Md3ThemeMode.Dark : Md3ThemeMode.Light;
        ApplyTheme(next, CurrentSource, CurrentSource == Md3ColorSource.DynamicWallpaper ? CurrentSeedColor : null, CurrentPresetId);
    }

    public static void SetColorSource(Md3ColorSource source, Color? seedOverride = null, string? presetId = null)
    {
        ApplyTheme(CurrentMode, source, seedOverride, presetId);
    }

    public static void ApplyWindowAttributes(Window window)
    {
        if (window.AllowsTransparency)
        {
            return;
        }

        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        int darkMode = CurrentMode == Md3ThemeMode.Dark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int));

        int cornerPreference = DwmwcpRound;
        _ = DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref cornerPreference, sizeof(int));
    }

    private static void SetColorAndBrush(ResourceDictionary res, string key, string hex)
    {
        var color = Md3ColorTokens.ColorFromHex(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        res[key] = brush;
        res[key + "Color"] = color;
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
