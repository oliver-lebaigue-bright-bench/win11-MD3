using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Win11Md3.Models;
using Win11Md3.Services;

namespace Win11Md3.Windows;

public partial class TaskbarTrayWindow : Window
{
    private const double ShadowPad = 14;
    private readonly Action _onToggleQuickSettings;
    private readonly Action _onToggleCalendar;
    private readonly Action _onOpenSettings;
    private readonly Action _onOpenTaskbarLayout;
    private readonly Action _onOpenOnboarding;
    private readonly Action _onOpenMd3Explorer;
    private readonly Action _onRestoreDefaults;
    private readonly Action _onExitApp;

    private MonitorInfo _currentMonitor = WindowHelper.GetPrimaryMonitor();
    private TaskbarLayoutSettings _layout = new();
    private string? _lastTimeText;
    private string? _lastVolumeGlyph;
    private string? _lastWifiGlyph;
    public event Action? RequestReposition;

    public TaskbarTrayWindow(
        Action onToggleQuickSettings,
        Action onToggleCalendar,
        Action onOpenSettings,
        Action onOpenTaskbarLayout,
        Action onOpenOnboarding,
        Action onOpenMd3Explorer,
        Action onRestoreDefaults,
        Action onExitApp)
    {
        _onToggleQuickSettings = onToggleQuickSettings;
        _onToggleCalendar = onToggleCalendar;
        _onOpenSettings = onOpenSettings;
        _onOpenTaskbarLayout = onOpenTaskbarLayout;
        _onOpenOnboarding = onOpenOnboarding;
        _onOpenMd3Explorer = onOpenMd3Explorer;
        _onRestoreDefaults = onRestoreDefaults;
        _onExitApp = onExitApp;

        InitializeComponent();
        SourceInitialized += (_, _) => WindowHelper.ConfigureAsFloatingShellBar(this, noActivate: true);
        SizeChanged += (_, _) =>
        {
            if (RequestReposition is not null) RequestReposition.Invoke();
            else PositionOnMonitor(_currentMonitor);
        };
        UpdateClock();
    }

    public void ApplyLayout(TaskbarLayoutSettings layout)
    {
        Dispatcher.Invoke(() =>
        {
            _layout = layout;
            bool vertical = layout.IsVertical;
            double h = layout.PillHeight;
            double thick = layout.GetEffectiveThickness();
            double radius = layout.GetCornerRadius();

            TrayPillBorder.Width = vertical ? thick : double.NaN;
            TrayPillBorder.Height = vertical ? double.NaN : h;
            TrayPillBorder.CornerRadius = new CornerRadius(radius);

            TrayMainStack.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;

            OverflowButton.Width = vertical ? thick : 34;
            OverflowButton.Height = vertical ? 32 : h;
            OverflowButton.Visibility = layout.ShowOverflowButton ? Visibility.Visible : Visibility.Collapsed;

            QuickSettingsButton.Width = vertical ? thick : double.NaN;
            QuickSettingsButton.Height = vertical ? double.NaN : h;
            QuickSettingsButton.Visibility = layout.ShowSystemIcons ? Visibility.Visible : Visibility.Collapsed;

            QuickIconsStack.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
            QuickIconsStack.Margin = vertical ? new Thickness(0, 6, 0, 6) : new Thickness(8, 0, 8, 0);
            WifiGlyph.Margin = vertical ? new Thickness(0, 2, 0, 6) : new Thickness(2, 0, 6, 0);
            VolumeGlyph.Margin = vertical ? new Thickness(0, 0, 0, 6) : new Thickness(0, 0, 6, 0);
            BatteryGlyph.Margin = vertical ? new Thickness(0, 0, 0, 2) : new Thickness(0, 0, 2, 0);

            ClockButton.MinWidth = vertical ? 0 : 82;
            ClockButton.Width = vertical ? thick : double.NaN;
            ClockButton.Height = vertical ? double.NaN : h;
            ClockButton.Visibility = layout.ShowClockButton ? Visibility.Visible : Visibility.Collapsed;

            ClockTextStack.HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Right;
            ClockTextStack.Margin = vertical ? new Thickness(2, 4, 2, 10) : new Thickness(8, 0, 14, 0);
            TimeText.TextAlignment = vertical ? TextAlignment.Center : TextAlignment.Right;
            TimeText.FontSize = vertical ? 10.5 : 11.5;
            DateText.TextAlignment = vertical ? TextAlignment.Center : TextAlignment.Right;
            DateText.FontSize = vertical ? 9.5 : 11;
            DateText.Visibility = layout.ShowDate ? Visibility.Visible : Visibility.Collapsed;

            AnimateChevron(GetRestingChevronAngle());

            UpdateClock();
            UpdateLayout();
            if (RequestReposition is not null) RequestReposition.Invoke();
            else PositionOnMonitor(_currentMonitor);
        });
    }

    public void UpdateClock()
    {
        var now = DateTime.Now;
        string nextTime;
        string nextDate;
        if (_layout.IsVertical)
        {
            string timeFormat = (_layout.Use24HourClock, _layout.ShowClockSeconds) switch
            {
                (true, true) => "HH:mm\nss",
                (true, false) => "HH:mm",
                (false, true) => "h:mm\nss",
                (false, false) => "h:mm"
            };
            nextTime = now.ToString(timeFormat);
            nextDate = now.ToString("M/d");
        }
        else
        {
            string timeFormat = (_layout.Use24HourClock, _layout.ShowClockSeconds) switch
            {
                (true, true) => "HH:mm:ss",
                (true, false) => "HH:mm",
                (false, true) => "h:mm:ss tt",
                (false, false) => "h:mm tt"
            };
            nextTime = now.ToString(timeFormat);
            nextDate = now.ToString("MM/dd/yyyy");
        }

        bool timeChanged = _lastTimeText is not null && !string.Equals(_lastTimeText, nextTime, StringComparison.Ordinal);
        _lastTimeText = nextTime;
        TimeText.Text = nextTime;
        DateText.Text = nextDate;
        if (timeChanged && !_layout.ShowClockSeconds)
        {
            Theme.Md3Animations.AnimateSubtlePulse(TimeText, 1.08);
        }
    }

    public void UpdateSystemStatus(NetworkStatusSnapshot network, string volumeGlyph, int volumePercent, PowerStatusSnapshot power)
    {
        Dispatcher.Invoke(() =>
        {
            bool wifiChanged = _lastWifiGlyph is not null && _lastWifiGlyph != network.Glyph;
            bool volChanged = _lastVolumeGlyph is not null && _lastVolumeGlyph != volumeGlyph;
            _lastWifiGlyph = network.Glyph;
            _lastVolumeGlyph = volumeGlyph;

            WifiGlyph.Text = network.Glyph;
            VolumeGlyph.Text = volumeGlyph;
            BatteryGlyph.Text = power.Glyph;
            QuickSettingsButton.ToolTip = $"{network.Label} • Volume {volumePercent}% • {power.DisplayText}";

            if (wifiChanged) Theme.Md3Animations.AnimateSubtlePulse(WifiGlyph, 1.2);
            if (volChanged) Theme.Md3Animations.AnimateSubtlePulse(VolumeGlyph, 1.2);
        });
    }

    public void PlayEntrance(int delayMs = 140, string edge = "Bottom")
    {
        Theme.Md3Animations.AnimateTaskbarPillEntrance(TrayRoot, delayMs, edge);
    }

    public void PositionOnMonitor(MonitorInfo monitor)
    {
        _currentMonitor = monitor;
        if (!IsLoaded) return;
        double s = monitor.DpiScale;
        WindowHelper.PlaceWindowPhysical(this, monitor, (pxW, _) =>
        {
            int x = monitor.PhysicalBounds.Right - (int)Math.Round(pxW) - (int)Math.Round((_layout.SideMargin - ShadowPad) * s);
            int y = _layout.Position == "Top"
                ? monitor.PhysicalBounds.Top + (int)Math.Round((_layout.EdgeMargin - ShadowPad) * s)
                : monitor.PhysicalBounds.Bottom - (int)Math.Round((_layout.PillHeight + _layout.EdgeMargin + ShadowPad) * s);
            return (x, y);
        });
    }

    public void PlaceOnMonitor(MonitorInfo monitor, Func<double, double, (int PxX, int PxY)> computeOrigin)
    {
        _currentMonitor = monitor;
        if (!IsLoaded) return;
        WindowHelper.PlaceWindowPhysical(this, monitor, computeOrigin);
    }

    private void OverflowButton_Click(object sender, RoutedEventArgs e)
    {
        var placement = _layout.Position switch
        {
            "Left" => PlacementMode.Right,
            "Right" => PlacementMode.Left,
            "Top" => PlacementMode.Bottom,
            _ => PlacementMode.Top
        };

        var menu = new ContextMenu
        {
            PlacementTarget = OverflowButton,
            Placement = placement,
            StaysOpen = false
        };

        var settingsItem = new MenuItem { Header = "Theme Studio & Settings" };
        settingsItem.Click += (_, _) => _onOpenSettings();
        menu.Items.Add(settingsItem);

        var layoutItem = new MenuItem { Header = "Taskbar Layout..." };
        layoutItem.Click += (_, _) => _onOpenTaskbarLayout();
        menu.Items.Add(layoutItem);

        var onboardingItem = new MenuItem { Header = "Welcome & Live Wallpaper Preview" };
        onboardingItem.Click += (_, _) => _onOpenOnboarding();
        menu.Items.Add(onboardingItem);

        var explorerItem = new MenuItem { Header = "Open MD3 File Manager" };
        explorerItem.Click += (_, _) => _onOpenMd3Explorer();
        menu.Items.Add(explorerItem);

        var nativeTaskbarItem = new MenuItem { Header = "Windows Taskbar Settings (Auto-hide)..." };
        nativeTaskbarItem.Click += (_, _) => SystemControlService.OpenWindowsSettings("ms-settings:taskbar");
        menu.Items.Add(nativeTaskbarItem);

        menu.Items.Add(new Separator());

        var restoreItem = new MenuItem { Header = "Restore Windows Defaults" };
        restoreItem.Click += (_, _) => _onRestoreDefaults();
        menu.Items.Add(restoreItem);

        var exitItem = new MenuItem { Header = "Exit Windows 11 MD3" };
        exitItem.Click += (_, _) => _onExitApp();
        menu.Items.Add(exitItem);

        double restAngle = GetRestingChevronAngle();
        double openAngle = restAngle >= 180 ? restAngle - 180 : restAngle + 180;
        menu.Opened += (_, _) => AnimateChevron(openAngle);
        menu.Closed += (_, _) => AnimateChevron(restAngle);
        menu.IsOpen = true;
    }

    private double GetRestingChevronAngle() => _layout.Position switch
    {
        "Top" => 180,
        "Left" => 90,
        "Right" => 270,
        _ => 0
    };

    private void AnimateChevron(double toAngle)
    {
        if (!Theme.Md3Animations.IsMotionEnabled)
        {
            OverflowRotate.Angle = toAngle;
            return;
        }
        OverflowRotate.BeginAnimation(
            System.Windows.Media.RotateTransform.AngleProperty,
            new System.Windows.Media.Animation.DoubleAnimation(toAngle, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = Theme.Md3Animations.ExpressiveSpringOut(0.45)
            });
    }

    private void QuickSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        Theme.Md3Animations.AnimatePopBounce(QuickSettingsButton, 1.07);
        _onToggleQuickSettings();
    }

    private void ClockButton_Click(object sender, RoutedEventArgs e)
    {
        Theme.Md3Animations.AnimatePopBounce(ClockButton, 1.07);
        _onToggleCalendar();
    }
}
