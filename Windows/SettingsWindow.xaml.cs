using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Win11Md3.Services;
using Win11Md3.Theme;

namespace Win11Md3.Windows;

public partial class SettingsWindow : Window
{
    private readonly SettingsService _settings;
    private readonly Action<string> _onSetThemeModeSetting;
    private readonly Action<Md3ColorSource, Color?> _onSetColorSource;
    private readonly Action _onRescanWallpaper;
    private readonly Action<bool> _onHideNativeTaskbarChanged;
    private readonly Action<bool> _onShowOnAllMonitorsChanged;
    private readonly Action _onOpenOnboarding;
    private readonly Action _onRestoreDefaults;
    private readonly Action _onExitApp;

    public SettingsWindow(
        SettingsService settings,
        Action<string> onSetThemeModeSetting,
        Action<Md3ColorSource, Color?> onSetColorSource,
        Action onRescanWallpaper,
        Action<bool> onHideNativeTaskbarChanged,
        Action<bool> onShowOnAllMonitorsChanged,
        Action onOpenOnboarding,
        Action onRestoreDefaults,
        Action onExitApp)
    {
        _settings = settings;
        _onSetThemeModeSetting = onSetThemeModeSetting;
        _onSetColorSource = onSetColorSource;
        _onRescanWallpaper = onRescanWallpaper;
        _onHideNativeTaskbarChanged = onHideNativeTaskbarChanged;
        _onShowOnAllMonitorsChanged = onShowOnAllMonitorsChanged;
        _onOpenOnboarding = onOpenOnboarding;
        _onRestoreDefaults = onRestoreDefaults;
        _onExitApp = onExitApp;

        InitializeComponent();
        SourceInitialized += (_, _) => Md3ThemeManager.ApplyWindowAttributes(this);
        Md3ThemeManager.ThemeChanged += OnThemeChanged;
        Closed += (_, _) => Md3ThemeManager.ThemeChanged -= OnThemeChanged;

        RefreshUi();
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(RefreshUi);
    }

    public void RefreshUi()
    {
        string modeSetting = _settings.Current.ThemeMode;
        LightBtn.Style = (Style)FindResource(modeSetting == "Light" ? "Md3TonalButton" : "Md3OutlinedButton");
        DarkBtn.Style = (Style)FindResource(modeSetting == "Dark" ? "Md3TonalButton" : "Md3OutlinedButton");
        SystemBtn.Style = (Style)FindResource(modeSetting == "System" ? "Md3TonalButton" : "Md3OutlinedButton");

        bool isDynamic = Md3ThemeManager.CurrentSource == Md3ColorSource.DynamicWallpaper;
        DynamicBtn.Style = (Style)FindResource(isDynamic ? "Md3TonalButton" : "Md3OutlinedButton");
        FigmaBtn.Style = (Style)FindResource(!isDynamic ? "Md3TonalButton" : "Md3OutlinedButton");

        var wp = Md3ThemeManager.LastWallpaperResult;
        WallpaperThumb.Source = WallpaperColorExtractor.LoadThumbnail(wp?.WallpaperPath, 260);
        WallpaperPathText.Text = wp?.WallpaperPath ?? "No active wallpaper path reported";
        PaletteSummaryText.Text = isDynamic
            ? $"Active Dynamic Seed: {HctColorEngine.ToHex(Md3ThemeManager.CurrentSeedColor)} ({Md3ThemeManager.CurrentMode} mode)"
            : $"Locked to Figma Purple Bloom preset (#6750A4, {Md3ThemeManager.CurrentMode} mode)";

        CandidateSeedsPanel.Children.Clear();
        if (wp is not null && wp.CandidateSeeds.Count > 0)
        {
            CandidateSeedsPanel.Children.Add(new TextBlock
            {
                Text = "Wallpaper seeds:",
                Style = (Style)FindResource("Md3Caption"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            });

            foreach (var seed in wp.CandidateSeeds)
            {
                var c = seed;
                var swatch = new Button
                {
                    Width = 24,
                    Height = 24,
                    Margin = new Thickness(0, 0, 6, 0),
                    ToolTip = $"Use extracted seed {HctColorEngine.ToHex(c)}",
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                swatch.Template = CreateSwatchTemplate(c, c == Md3ThemeManager.CurrentSeedColor && isDynamic);
                swatch.Click += (_, _) => _onSetColorSource(Md3ColorSource.DynamicWallpaper, c);
                CandidateSeedsPanel.Children.Add(swatch);
            }
        }

        int displayCount = WindowHelper.GetAllMonitors().Count;
        ShowOnAllMonitorsCheck.Content = $"Show floating taskbar on all connected displays ({displayCount} detected)";
        ShowOnAllMonitorsCheck.IsChecked = _settings.Current.ShowOnAllMonitors;
        HideNativeTaskbarCheck.IsChecked = _settings.Current.HideNativeTaskbar;
        AutoHideFullscreenCheck.IsChecked = _settings.Current.AutoHideOnFullscreen;
        ReducedMotionCheck.IsChecked = _settings.Current.ReducedMotion;
        LaunchAtSignInCheck.IsChecked = _settings.Current.LaunchAtSignIn;
    }

    private static ControlTemplate CreateSwatchTemplate(Color color, bool selected)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        border.SetValue(Border.BackgroundProperty, new SolidColorBrush(color));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(selected ? 2.5 : 1));
        border.SetValue(Border.BorderBrushProperty, selected ? Brushes.White : new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)));
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }

    private void LightBtn_Click(object sender, RoutedEventArgs e) => _onSetThemeModeSetting("Light");
    private void DarkBtn_Click(object sender, RoutedEventArgs e) => _onSetThemeModeSetting("Dark");
    private void SystemBtn_Click(object sender, RoutedEventArgs e) => _onSetThemeModeSetting("System");
    private void DynamicBtn_Click(object sender, RoutedEventArgs e) => _onSetColorSource(Md3ColorSource.DynamicWallpaper, null);
    private void FigmaBtn_Click(object sender, RoutedEventArgs e) => _onSetColorSource(Md3ColorSource.FigmaPurplePreset, null);
    private void RescanWallpaper_Click(object sender, RoutedEventArgs e) => _onRescanWallpaper();

    private void ShowOnAllMonitors_Click(object sender, RoutedEventArgs e)
    {
        bool all = ShowOnAllMonitorsCheck.IsChecked == true;
        _settings.Current.ShowOnAllMonitors = all;
        _settings.Save();
        _onShowOnAllMonitorsChanged(all);
    }

    private void HideNativeTaskbar_Click(object sender, RoutedEventArgs e)
    {
        bool hide = HideNativeTaskbarCheck.IsChecked == true;
        _settings.Current.HideNativeTaskbar = hide;
        _settings.Save();
        _onHideNativeTaskbarChanged(hide);
    }

    private void BehaviorCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.AutoHideOnFullscreen = AutoHideFullscreenCheck.IsChecked == true;
        _settings.Current.ReducedMotion = ReducedMotionCheck.IsChecked == true;
        Md3Animations.ReducedMotionOverride = _settings.Current.ReducedMotion;
        _settings.Save();
    }

    private void LaunchAtSignIn_Click(object sender, RoutedEventArgs e)
    {
        _settings.SetLaunchAtSignIn(LaunchAtSignInCheck.IsChecked == true);
        RefreshUi();
    }

    private void OpenTaskbarSettings_Click(object sender, RoutedEventArgs e) => SystemControlService.OpenWindowsSettings("ms-settings:taskbar");
    private void OpenOnboarding_Click(object sender, RoutedEventArgs e) => _onOpenOnboarding();
    private void RestoreDefaults_Click(object sender, RoutedEventArgs e) => _onRestoreDefaults();
    private void ExitApp_Click(object sender, RoutedEventArgs e) => _onExitApp();
}
