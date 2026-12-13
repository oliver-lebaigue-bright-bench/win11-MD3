using System.Windows;
using System.Windows.Input;
using Win11Md3.Services;
using Win11Md3.Theme;

namespace Win11Md3.Windows;

public partial class WidgetsFlyoutWindow : Window
{
    private readonly WeatherService _weather;
    private readonly SystemControlService _systemControl;
    private readonly Action _onOpenThemeStudio;

    public WidgetsFlyoutWindow(WeatherService weather, SystemControlService systemControl, Action onOpenThemeStudio)
    {
        _weather = weather;
        _systemControl = systemControl;
        _onOpenThemeStudio = onOpenThemeStudio;

        InitializeComponent();
        SourceInitialized += (_, _) => WindowHelper.ConfigureAsFloatingShellBar(this, noActivate: false);
    }

    public void ShowAtMonitor(MonitorInfo monitor)
    {
        RefreshCards();
        UpdateLayout();

        Show();
        double s = monitor.DpiScale;
        WindowHelper.PlaceWindowPhysical(this, monitor, (_, pxH) =>
        {
            int x = monitor.PhysicalBounds.Left;
            int y = monitor.PhysicalBounds.Bottom - (int)Math.Round(pxH) - (int)Math.Round(44 * s);
            return (x, y);
        });
        Activate();
        Md3Animations.AnimateFlyoutOpen(PanelRoot, slideOffsetY: 26);
        Md3Animations.AnimateStaggeredChildren(CardsStack, staggerMs: 36, offsetY: 12);
    }

    public void HideAnimated()
    {
        Md3Animations.AnimateFlyoutClose(this, PanelRoot);
    }

    private void RefreshCards()
    {
        var w = _weather.Current;
        LocationText.Text = w.LocationText;
        BigTempText.Text = w.TemperatureText;
        ConditionDetailText.Text = w.IsLive
            ? $"{w.ConditionText} • Updated {w.UpdatedAt:h:mm tt}"
            : "Weather feed offline — showing live system telemetry";

        var wp = Md3ThemeManager.LastWallpaperResult;
        PaletteStatusText.Text = Md3ThemeManager.CurrentSource == Md3ColorSource.FigmaPurplePreset
            ? "Locked to Figma Purple Bloom preset (#6750A4)"
            : (wp?.StatusMessage ?? "Dynamic wallpaper palette active");

        MachineNameText.Text = Environment.MachineName;
        PowerSummaryText.Text = _systemControl.GetPowerStatus().DisplayText;
        NetworkSummaryText.Text = _systemControl.GetNetworkStatus().Label;
        DisplaySummaryText.Text = $"{System.Windows.Forms.Screen.AllScreens.Length} monitor(s)";
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        await _weather.RefreshAsync();
        RefreshCards();
    }

    private void OpenThemeStudio_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _onOpenThemeStudio();
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) HideAnimated();
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (IsVisible) HideAnimated();
    }
}
