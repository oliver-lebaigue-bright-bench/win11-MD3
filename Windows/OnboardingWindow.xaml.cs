using System.IO;
using System.Windows;
using System.Windows.Input;
using Win11Md3.Services;
using Win11Md3.Theme;

namespace Win11Md3.Windows;

public partial class OnboardingWindow : Window
{
    private readonly SettingsService _settings;
    private readonly Action<Md3ThemeMode, Md3ColorSource> _onApplyTheme;

    public OnboardingWindow(SettingsService settings, Action<Md3ThemeMode, Md3ColorSource> onApplyTheme)
    {
        _settings = settings;
        _onApplyTheme = onApplyTheme;
        InitializeComponent();
        RefreshPreview();
        Loaded += (_, _) => Md3Animations.AnimateFlyoutOpen((FrameworkElement)Content, slideOffsetY: 22);
    }

    private void RefreshPreview()
    {
        var wp = Md3ThemeManager.LastWallpaperResult;
        if (wp is not null && !string.IsNullOrWhiteSpace(wp.WallpaperPath))
        {
            WallpaperPreviewImage.Source = WallpaperColorExtractor.LoadThumbnail(wp.WallpaperPath, 340);
            WallpaperLabelText.Text = Path.GetFileName(wp.WallpaperPath);
        }
        else
        {
            WallpaperLabelText.Text = "Wallpaper unavailable — using Figma Purple fallback";
        }

        SeedInfoText.Text = Md3ThemeManager.CurrentSource == Md3ColorSource.FigmaPurplePreset
            ? "Locked to Figma Purple Bloom (#6750A4)"
            : $"Extracted Seed: {HctColorEngine.ToHex(Md3ThemeManager.CurrentSeedColor)} • {wp?.StatusMessage}";

        bool isDark = Md3ThemeManager.CurrentMode == Md3ThemeMode.Dark;
        LightModeCard.SetResourceReference(BorderBrushProperty, isDark ? "Md3OutlineVariant" : "Md3Primary");
        DarkModeCard.SetResourceReference(BorderBrushProperty, isDark ? "Md3Primary" : "Md3OutlineVariant");

        bool isDynamic = Md3ThemeManager.CurrentSource == Md3ColorSource.DynamicWallpaper;
        DynamicSourceBtn.Style = (Style)FindResource(isDynamic ? "Md3TonalButton" : "Md3OutlinedButton");
        FigmaSourceBtn.Style = (Style)FindResource(!isDynamic ? "Md3TonalButton" : "Md3OutlinedButton");
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void NextStep_Click(object sender, RoutedEventArgs e)
    {
        WelcomeStep.Visibility = Visibility.Collapsed;
        ThemeStep.Visibility = Visibility.Visible;
        RefreshPreview();
        Md3Animations.AnimateViewSlideIn(ThemeStep, fromX: 36);
    }

    private void BackStep_Click(object sender, RoutedEventArgs e)
    {
        ThemeStep.Visibility = Visibility.Collapsed;
        WelcomeStep.Visibility = Visibility.Visible;
        Md3Animations.AnimateViewSlideIn(WelcomeStep, fromX: -36);
    }

    private void ChooseLight_Click(object sender, RoutedEventArgs e)
    {
        Md3Animations.AnimatePopBounce(LightModeCard, 1.07);
        _onApplyTheme(Md3ThemeMode.Light, Md3ThemeManager.CurrentSource);
        RefreshPreview();
    }

    private void ChooseDark_Click(object sender, RoutedEventArgs e)
    {
        Md3Animations.AnimatePopBounce(DarkModeCard, 1.07);
        _onApplyTheme(Md3ThemeMode.Dark, Md3ThemeManager.CurrentSource);
        RefreshPreview();
    }

    private void ChooseDynamic_Click(object sender, RoutedEventArgs e)
    {
        Md3Animations.AnimatePopBounce(DynamicSourceBtn, 1.08);
        _onApplyTheme(Md3ThemeManager.CurrentMode, Md3ColorSource.DynamicWallpaper);
        RefreshPreview();
    }

    private void ChooseFigma_Click(object sender, RoutedEventArgs e)
    {
        Md3Animations.AnimatePopBounce(FigmaSourceBtn, 1.08);
        _onApplyTheme(Md3ThemeManager.CurrentMode, Md3ColorSource.FigmaPurplePreset);
        RefreshPreview();
    }

    private void Done_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.OnboardingCompleted = true;
        _settings.Save();
        Close();
    }
}
