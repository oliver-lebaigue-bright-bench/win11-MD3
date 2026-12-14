using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Win11Md3.Services;
using Win11Md3.Theme;

namespace Win11Md3.Windows;

public partial class OnboardingWindow : Window
{
    private readonly SettingsService _settings;
    private readonly Action<Md3ThemeMode, Md3ColorSource, string?> _onApplyTheme;

    public OnboardingWindow(SettingsService settings, Action<Md3ThemeMode, Md3ColorSource, string?> onApplyTheme)
    {
        _settings = settings;
        _onApplyTheme = onApplyTheme;
        InitializeComponent();
        VersionBadgeText.Text = AppVersionInfo.FullVersionLine;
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
            WallpaperLabelText.Text = "Wallpaper unavailable — using Lavender Bloom fallback";
        }

        SeedInfoText.Text = Md3ThemeManager.CurrentSource == Md3ColorSource.ManualPreset
            ? $"Manual scheme: {Md3ThemeManager.CurrentPreset.Name} ({Md3ThemeManager.CurrentPreset.SeedHex})"
            : $"Extracted Seed: {HctColorEngine.ToHex(Md3ThemeManager.CurrentSeedColor)} • {wp?.StatusMessage}";

        bool isDark = Md3ThemeManager.CurrentMode == Md3ThemeMode.Dark;
        LightModeCard.SetResourceReference(BorderBrushProperty, isDark ? "Md3OutlineVariant" : "Md3Primary");
        DarkModeCard.SetResourceReference(BorderBrushProperty, isDark ? "Md3Primary" : "Md3OutlineVariant");

        bool isDynamic = Md3ThemeManager.CurrentSource == Md3ColorSource.DynamicWallpaper;
        DynamicSourceBtn.Style = (Style)FindResource(isDynamic ? "Md3TonalButton" : "Md3OutlinedButton");
        ManualSourceBtn.Style = (Style)FindResource(!isDynamic ? "Md3TonalButton" : "Md3OutlinedButton");

        RebuildQuickSchemeSwatches(!isDynamic);
    }

    private void RebuildQuickSchemeSwatches(bool manualActive)
    {
        OnboardingSchemesPanel.Children.Clear();
        foreach (var preset in Md3ColorTokens.ManualPresets.Take(7))
        {
            var p = preset;
            bool selected = manualActive && string.Equals(Md3ThemeManager.CurrentPresetId, p.Id, StringComparison.OrdinalIgnoreCase);
            var btn = new Button
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = $"{p.Name} ({p.SeedHex})",
                Cursor = Cursors.Hand
            };

            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
            border.SetValue(Border.BackgroundProperty, Md3ColorTokens.BrushFromHex(p.SeedHex));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(selected ? 2.5 : 1));
            border.SetValue(Border.BorderBrushProperty, selected ? Brushes.White : new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)));
            btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = border };

            Md3Animations.AttachPlayfulHover(btn, hoverScale: 1.18, pressScale: 0.9, hoverLiftY: -1.5);
            btn.Click += (_, _) =>
            {
                Md3Animations.AnimatePopBounce(btn, 1.22);
                _onApplyTheme(Md3ThemeManager.CurrentMode, Md3ColorSource.ManualPreset, p.Id);
                RefreshPreview();
            };
            OnboardingSchemesPanel.Children.Add(btn);
        }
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
        _onApplyTheme(Md3ThemeMode.Light, Md3ThemeManager.CurrentSource, Md3ThemeManager.CurrentPresetId);
        RefreshPreview();
    }

    private void ChooseDark_Click(object sender, RoutedEventArgs e)
    {
        Md3Animations.AnimatePopBounce(DarkModeCard, 1.07);
        _onApplyTheme(Md3ThemeMode.Dark, Md3ThemeManager.CurrentSource, Md3ThemeManager.CurrentPresetId);
        RefreshPreview();
    }

    private void ChooseDynamic_Click(object sender, RoutedEventArgs e)
    {
        Md3Animations.AnimatePopBounce(DynamicSourceBtn, 1.08);
        _onApplyTheme(Md3ThemeManager.CurrentMode, Md3ColorSource.DynamicWallpaper, null);
        RefreshPreview();
    }

    private void ChooseManual_Click(object sender, RoutedEventArgs e)
    {
        Md3Animations.AnimatePopBounce(ManualSourceBtn, 1.08);
        _onApplyTheme(Md3ThemeManager.CurrentMode, Md3ColorSource.ManualPreset, Md3ThemeManager.CurrentPresetId);
        RefreshPreview();
    }

    private void Done_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.OnboardingCompleted = true;
        _settings.Save();
        Close();
    }
}
