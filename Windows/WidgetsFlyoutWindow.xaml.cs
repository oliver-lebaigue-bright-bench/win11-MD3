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
    private string _lastEdge = "Bottom";

    public WidgetsFlyoutWindow(WeatherService weather, SystemControlService systemControl, Action onOpenThemeStudio)
    {
        _weather = weather;
        _systemControl = systemControl;
        _onOpenThemeStudio = onOpenThemeStudio;

        InitializeComponent();
        SourceInitialized += (_, _) => WindowHelper.ConfigureAsFloatingShellBar(this, noActivate: false);
    }

    public void ShowAtMonitor(MonitorInfo monitor, Models.TaskbarLayoutSettings? layout = null)
    {
        RefreshCards();
        UpdateLayout();

        bool isTop = layout?.Position == "Top";
        _lastEdge = layout?.Position ?? "Bottom";
        bool isVertical = layout?.IsVertical == true;
        bool weatherSwapped = layout?.SwapSidePills == true;
        double clearanceDip = layout is null ? 44 : Math.Max(36, layout.GetEffectiveThickness() + layout.EdgeMargin - 4);

        Show();
        double s = monitor.DpiScale;
        WindowHelper.PlaceWindowPhysical(this, monitor, (pxW, pxH) =>
        {
            if (isVertical)
            {
                int vx = layout!.Position == "Right"
                    ? monitor.PhysicalBounds.Right - (int)Math.Round(pxW) - (int)Math.Round(clearanceDip * s)
                    : monitor.PhysicalBounds.Left + (int)Math.Round(clearanceDip * s);
                int vy = weatherSwapped
                    ? monitor.PhysicalBounds.Bottom - (int)Math.Round(pxH)
                    : monitor.PhysicalBounds.Top;
                return (vx, vy);
            }

            int x = weatherSwapped
                ? monitor.PhysicalBounds.Right - (int)Math.Round(pxW)
                : monitor.PhysicalBounds.Left;
            int y = isTop
                ? monitor.PhysicalBounds.Top + (int)Math.Round(clearanceDip * s)
                : monitor.PhysicalBounds.Bottom - (int)Math.Round(pxH) - (int)Math.Round(clearanceDip * s);
            return (x, y);
        });
        Activate();
        Md3Animations.AnimateFlyoutOpenDirectional(PanelRoot, _lastEdge);
        Md3Animations.AnimateStaggeredChildren(CardsStack, staggerMs: 36, offsetY: isTop ? -12 : 12);
    }

    public void HideAnimated()
    {
        Md3Animations.AnimateFlyoutCloseDirectional(this, PanelRoot, _lastEdge);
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
        PaletteStatusText.Text = Md3ThemeManager.CurrentSource == Md3ColorSource.ManualPreset
            ? $"Manual scheme: {Md3ThemeManager.CurrentPreset.Name} ({Md3ThemeManager.CurrentPreset.SeedHex})"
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
