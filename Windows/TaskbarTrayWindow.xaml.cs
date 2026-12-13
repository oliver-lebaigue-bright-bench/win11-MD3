using System.Windows;
using System.Windows.Controls;
using Win11Md3.Services;

namespace Win11Md3.Windows;

public partial class TaskbarTrayWindow : Window
{
    private const double ShadowPad = 14;
    private readonly Action _onToggleQuickSettings;
    private readonly Action _onToggleCalendar;
    private readonly Action _onOpenSettings;
    private readonly Action _onOpenOnboarding;
    private readonly Action _onOpenMd3Explorer;
    private readonly Action _onRestoreDefaults;
    private readonly Action _onExitApp;

    private MonitorInfo _currentMonitor = WindowHelper.GetPrimaryMonitor();

    public TaskbarTrayWindow(
        Action onToggleQuickSettings,
        Action onToggleCalendar,
        Action onOpenSettings,
        Action onOpenOnboarding,
        Action onOpenMd3Explorer,
        Action onRestoreDefaults,
        Action onExitApp)
    {
        _onToggleQuickSettings = onToggleQuickSettings;
        _onToggleCalendar = onToggleCalendar;
        _onOpenSettings = onOpenSettings;
        _onOpenOnboarding = onOpenOnboarding;
        _onOpenMd3Explorer = onOpenMd3Explorer;
        _onRestoreDefaults = onRestoreDefaults;
        _onExitApp = onExitApp;

        InitializeComponent();
        SourceInitialized += (_, _) => WindowHelper.ConfigureAsFloatingShellBar(this, noActivate: true);
        SizeChanged += (_, _) => PositionOnMonitor(_currentMonitor);
        UpdateClock();
    }

    public void UpdateClock()
    {
        var now = DateTime.Now;
        TimeText.Text = now.ToString("h:mm tt");
        DateText.Text = now.ToString("MM/dd/yyyy");
    }

    public void UpdateSystemStatus(NetworkStatusSnapshot network, string volumeGlyph, int volumePercent, PowerStatusSnapshot power)
    {
        Dispatcher.Invoke(() =>
        {
            WifiGlyph.Text = network.Glyph;
            VolumeGlyph.Text = volumeGlyph;
            BatteryGlyph.Text = power.Glyph;
            QuickSettingsButton.ToolTip = $"{network.Label} • Volume {volumePercent}% • {power.DisplayText}";
        });
    }

    public void PlayEntrance(int delayMs = 140)
    {
        Theme.Md3Animations.AnimateTaskbarPillEntrance(TrayRoot, delayMs);
    }

    public void PositionOnMonitor(MonitorInfo monitor)
    {
        _currentMonitor = monitor;
        if (!IsLoaded) return;
        double s = monitor.DpiScale;
        WindowHelper.PlaceWindowPhysical(this, monitor, (pxW, _) =>
        {
            int x = monitor.PhysicalBounds.Right - (int)Math.Round(pxW) - (int)Math.Round((16 - ShadowPad) * s);
            int y = monitor.PhysicalBounds.Bottom - (int)Math.Round((40 + 8 + ShadowPad) * s);
            return (x, y);
        });
    }

    private void OverflowButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = OverflowButton };

        var settingsItem = new MenuItem { Header = "Theme Studio & Settings" };
        settingsItem.Click += (_, _) => _onOpenSettings();
        menu.Items.Add(settingsItem);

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

        menu.Opened += (_, _) => AnimateChevron(180);
        menu.Closed += (_, _) => AnimateChevron(0);
        menu.IsOpen = true;
    }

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
