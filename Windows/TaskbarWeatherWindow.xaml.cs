using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Win11Md3.Models;
using Win11Md3.Services;

namespace Win11Md3.Windows;

public partial class TaskbarWeatherWindow : Window
{
    private const double ShadowPad = 14;
    private readonly Action _onToggleWidgets;
    private TaskbarLayoutSettings _layout = new();
    private string? _lastTempText;
    public event Action? RequestReposition;

    public TaskbarWeatherWindow(Action onToggleWidgets)
    {
        _onToggleWidgets = onToggleWidgets;
        InitializeComponent();
        SourceInitialized += (_, _) => WindowHelper.ConfigureAsFloatingShellBar(this, noActivate: true);
        SizeChanged += (_, _) => RequestReposition?.Invoke();
    }

    public void ApplyLayout(TaskbarLayoutSettings layout)
    {
        Dispatcher.Invoke(() =>
        {
            _layout = layout;
            WeatherPillButton.ApplyTemplate();
            bool vertical = layout.IsVertical;
            double thick = layout.GetEffectiveThickness();
            double radius = layout.GetCornerRadius();

            if (WeatherPillButton.Template.FindName("PillBorder", WeatherPillButton) is Border pillBorder)
            {
                pillBorder.MinWidth = vertical ? 0 : 144;
                pillBorder.Width = vertical ? thick : double.NaN;
                pillBorder.Height = vertical ? double.NaN : thick;
                pillBorder.CornerRadius = new CornerRadius(radius);
            }
            if (WeatherPillButton.Template.FindName("HoverOverlay", WeatherPillButton) is Border hover)
            {
                hover.CornerRadius = new CornerRadius(radius);
            }
            if (WeatherPillButton.Template.FindName("WeatherContentStack", WeatherPillButton) is StackPanel contentStack)
            {
                contentStack.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
                contentStack.Margin = vertical ? new Thickness(4, 10, 4, 10) : new Thickness(10, 0, 14, 0);
            }
            if (WeatherPillButton.Template.FindName("WeatherIconHost", WeatherPillButton) is FrameworkElement iconHost)
            {
                iconHost.Margin = vertical ? new Thickness(0, 0, 0, 4) : new Thickness(0, 0, 10, 0);
            }
            if (WeatherPillButton.Template.FindName("TempText", WeatherPillButton) is TextBlock temp)
            {
                temp.HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            }
            if (WeatherPillButton.Template.FindName("ConditionText", WeatherPillButton) is TextBlock cond)
            {
                cond.Visibility = vertical ? Visibility.Collapsed : Visibility.Visible;
            }

            UpdateLayout();
            RequestReposition?.Invoke();
        });
    }

    public void UpdateWeather(WeatherSnapshot snapshot)
    {
        Dispatcher.Invoke(() =>
        {
            WeatherPillButton.ApplyTemplate();
            if (WeatherPillButton.Template.FindName("TempText", WeatherPillButton) is TextBlock temp)
            {
                bool changed = _lastTempText is not null && !string.Equals(_lastTempText, snapshot.TemperatureText, StringComparison.Ordinal);
                _lastTempText = snapshot.TemperatureText;
                temp.Text = snapshot.TemperatureText;
                if (changed) Theme.Md3Animations.AnimateSubtlePulse(temp, 1.14);
            }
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

    public void PlayEntrance(int delayMs = 0, string edge = "Bottom")
    {
        Theme.Md3Animations.AnimateTaskbarPillEntrance(PillRoot, delayMs, edge);
    }

    public void PositionOnMonitor(MonitorInfo monitor)
    {
        double s = monitor.DpiScale;
        WindowHelper.PlaceWindowPhysical(this, monitor, (_, pxH) =>
        {
            int x = monitor.PhysicalBounds.Left + (int)Math.Round((_layout.SideMargin - ShadowPad) * s);
            int y = _layout.Position == "Top"
                ? monitor.PhysicalBounds.Top + (int)Math.Round((_layout.EdgeMargin - ShadowPad) * s)
                : monitor.PhysicalBounds.Bottom - (int)Math.Round((_layout.PillHeight + _layout.EdgeMargin + ShadowPad) * s);
            return (x, y);
        });
    }

    public void PlaceOnMonitor(MonitorInfo monitor, Func<double, double, (int PxX, int PxY)> computeOrigin)
    {
        if (!IsLoaded) return;
        WindowHelper.PlaceWindowPhysical(this, monitor, computeOrigin);
    }

    private void WeatherPillButton_Click(object sender, RoutedEventArgs e)
    {
        if (WeatherPillButton.Template.FindName("WeatherIconHost", WeatherPillButton) is FrameworkElement iconHost)
        {
            Theme.Md3Animations.AnimatePopBounce(iconHost, 1.24);
        }
        _onToggleWidgets();
    }
}
