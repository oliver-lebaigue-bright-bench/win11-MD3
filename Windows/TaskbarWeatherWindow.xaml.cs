using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Win11Md3.Services;

namespace Win11Md3.Windows;

public partial class TaskbarWeatherWindow : Window
{
    private const double ShadowPad = 14;
    private readonly Action _onToggleWidgets;

    public TaskbarWeatherWindow(Action onToggleWidgets)
    {
        _onToggleWidgets = onToggleWidgets;
        InitializeComponent();
        SourceInitialized += (_, _) => WindowHelper.ConfigureAsFloatingShellBar(this, noActivate: true);
    }

    public void UpdateWeather(WeatherSnapshot snapshot)
    {
        Dispatcher.Invoke(() =>
        {
            WeatherPillButton.ApplyTemplate();
            if (WeatherPillButton.Template.FindName("TempText", WeatherPillButton) is TextBlock temp)
                temp.Text = snapshot.TemperatureText;
            if (WeatherPillButton.Template.FindName("ConditionText", WeatherPillButton) is TextBlock cond)
                cond.Text = snapshot.ConditionText;

            bool isSun = snapshot.IconKind is "Sun" or "Cloud";
            if (WeatherPillButton.Template.FindName("SunDisc", WeatherPillButton) is UIElement sun)
                sun.Visibility = snapshot.IsLive && isSun ? Visibility.Visible : Visibility.Collapsed;
            if (WeatherPillButton.Template.FindName("OfflineGlyph", WeatherPillButton) is TextBlock glyph)
            {
                glyph.Visibility = snapshot.IsLive && isSun ? Visibility.Collapsed : Visibility.Visible;
                glyph.Text = snapshot.IconKind switch
                {
                    "Rain" => "\uE9C0",
                    "Snow" => "\uE9C8",
                    _ => "\uE753"
                };
            }

            WeatherPillButton.ToolTip = snapshot.IsLive
                ? $"{snapshot.LocationText}: {snapshot.TemperatureText} {snapshot.ConditionText} (click for Widgets)"
                : "Widgets & live system stats (weather feed offline)";
        });
    }

    public void PlayEntrance(int delayMs = 0)
    {
        Theme.Md3Animations.AnimateTaskbarPillEntrance(PillRoot, delayMs);
    }

    public void PositionOnMonitor(MonitorInfo monitor)
    {
        double s = monitor.DpiScale;
        WindowHelper.PlaceWindowPhysical(this, monitor, (_, pxH) =>
        {
            int x = monitor.PhysicalBounds.Left + (int)Math.Round((12 - ShadowPad) * s);
            int y = monitor.PhysicalBounds.Bottom - (int)Math.Round((40 + 8 + ShadowPad) * s);
            return (x, y);
        });
    }

    private void WeatherPillButton_Click(object sender, RoutedEventArgs e)
    {
        _onToggleWidgets();
    }
}
