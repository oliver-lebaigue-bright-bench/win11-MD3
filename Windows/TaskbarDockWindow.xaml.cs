using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Win11Md3.Models;
using Win11Md3.Services;

namespace Win11Md3.Windows;

public partial class TaskbarDockWindow : Window
{
    private const double ShadowPad = 14;
    private readonly Action _onToggleStart;
    private readonly Action _onOpenSearch;
    private readonly Action _onToggleTaskView;
    private readonly Action _onOpenMd3Explorer;
    private readonly Action _onOpenNativeExplorer;
    private readonly Action<TaskbarAppSlot> _onSlotClicked;
    private readonly Action<TaskbarAppSlot> _onTogglePinTaskbar;
    private readonly Action<TaskbarAppSlot> _onLaunchNewInstance;
    private readonly Action<TaskbarAppSlot> _onCloseSlotWindows;
    private readonly Action _onSystemSettingsChanged;
    private readonly Action _onDisplayChanged;

    private MonitorInfo _currentMonitor = WindowHelper.GetPrimaryMonitor();

    public TaskbarDockWindow(
        Action onToggleStart,
        Action onOpenSearch,
        Action onToggleTaskView,
        Action onOpenMd3Explorer,
        Action onOpenNativeExplorer,
        Action<TaskbarAppSlot> onSlotClicked,
        Action<TaskbarAppSlot> onTogglePinTaskbar,
        Action<TaskbarAppSlot> onLaunchNewInstance,
        Action<TaskbarAppSlot> onCloseSlotWindows,
        Action onSystemSettingsChanged,
        Action onDisplayChanged)
    {
        _onToggleStart = onToggleStart;
        _onOpenSearch = onOpenSearch;
        _onToggleTaskView = onToggleTaskView;
        _onOpenMd3Explorer = onOpenMd3Explorer;
        _onOpenNativeExplorer = onOpenNativeExplorer;
        _onSlotClicked = onSlotClicked;
        _onTogglePinTaskbar = onTogglePinTaskbar;
        _onLaunchNewInstance = onLaunchNewInstance;
        _onCloseSlotWindows = onCloseSlotWindows;
        _onSystemSettingsChanged = onSystemSettingsChanged;
        _onDisplayChanged = onDisplayChanged;

        InitializeComponent();

        BuildExplorerContextMenu();
        SourceInitialized += OnSourceInitialized;
        SizeChanged += (_, _) => RecenterOnScreen();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        WindowHelper.ConfigureAsFloatingShellBar(this, noActivate: true);
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        source?.AddHook(WndProc);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WindowHelper.WmSettingChange)
        {
            _onSystemSettingsChanged();
        }
        else if (msg == WindowHelper.WmDisplayChange)
        {
            _onDisplayChanged();
        }
        return nint.Zero;
    }

    private void BuildExplorerContextMenu()
    {
        var menu = new ContextMenu();
        var openMd3 = new MenuItem { Header = "Open MD3 File Manager" };
        openMd3.Click += (_, _) => _onOpenMd3Explorer();
        var openNative = new MenuItem { Header = "Open Native Windows Explorer" };
        openNative.Click += (_, _) => _onOpenNativeExplorer();
        menu.Items.Add(openMd3);
        menu.Items.Add(openNative);
        ExplorerButton.ContextMenu = menu;
    }

    public void UpdateSlots(IReadOnlyList<TaskbarAppSlot> slots)
    {
        Dispatcher.Invoke(() =>
        {
            AppSlotsPanel.Children.Clear();
            foreach (var slot in slots)
            {
                AppSlotsPanel.Children.Add(CreateSlotButton(slot));
            }
            UpdateLayout();
            RecenterOnScreen();
        });
    }

    public void PlayEntrance(int delayMs = 70)
    {
        Theme.Md3Animations.AnimateTaskbarPillEntrance(DockRoot, delayMs);
    }

    public void PositionOnMonitor(MonitorInfo monitor)
    {
        _currentMonitor = monitor;
        RecenterOnScreen();
    }

    private void RecenterOnScreen()
    {
        if (!IsLoaded) return;
        double s = _currentMonitor.DpiScale;
        WindowHelper.PlaceWindowPhysical(this, _currentMonitor, (pxW, _) =>
        {
            int x = _currentMonitor.PhysicalBounds.Left + (int)Math.Round((_currentMonitor.PhysicalBounds.Width - pxW) / 2.0);
            int y = _currentMonitor.PhysicalBounds.Bottom - (int)Math.Round((40 + 8 + ShadowPad) * s);
            return (x, y);
        });
    }

    private Button CreateSlotButton(TaskbarAppSlot slot)
    {
        var grid = new Grid { Width = 40, Height = 40 };

        // Active / foreground circular highlight matching Figma I239:6516;14:475
        if (slot.IsForeground)
        {
            var activeBg = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(19),
                BorderThickness = new Thickness(1)
            };
            activeBg.SetResourceReference(Border.BackgroundProperty, "Md3TileRestSurface");
            activeBg.SetResourceReference(Border.BorderBrushProperty, "Md3TileRestBorder");
            grid.Children.Add(activeBg);
        }

        // App icon (24x24 real icon or monogram fallback)
        if (slot.Icon is not null)
        {
            grid.Children.Add(new Image
            {
                Source = slot.Icon,
                Width = 24,
                Height = 24,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                Stretch = Stretch.Uniform
            });
        }
        else
        {
            var badge = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(7),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            };
            badge.SetResourceReference(Border.BackgroundProperty, "Md3PrimaryContainer");
            var letter = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(slot.DisplayName) ? "?" : slot.DisplayName[..1].ToUpperInvariant(),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            };
            letter.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnPrimaryContainer");
            badge.Child = letter;
            grid.Children.Add(badge);
        }

        // Running-app indicator bar (16x3 active / 6x3 open, matching Figma)
        if (slot.IsRunning)
        {
            var indicator = new Border
            {
                Width = slot.IsForeground ? 16 : 6,
                Height = 3,
                CornerRadius = new CornerRadius(1.5),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 2)
            };
            indicator.SetResourceReference(Border.BackgroundProperty, slot.IsForeground ? "Md3Primary" : "Md3OnSurfaceVariant");
            grid.Children.Add(indicator);
        }

        var btn = new Button
        {
            Style = (Style)FindResource("Md3IconButton"),
            Margin = new Thickness(4, 0, 0, 0),
            Content = grid,
            ToolTip = slot.IsRunning
                ? $"{slot.DisplayName} ({slot.RunningWindows.Count} window{(slot.RunningWindows.Count == 1 ? "" : "s")})"
                : slot.DisplayName
        };

        System.Windows.Automation.AutomationProperties.SetName(btn, slot.DisplayName);
        btn.Click += (_, _) =>
        {
            Theme.Md3Animations.AnimateDockLaunchHop(grid);
            _onSlotClicked(slot);
        };

        // Context menu for Pin/Unpin, New Window, Close
        var ctx = new ContextMenu();
        var titleItem = new MenuItem { Header = slot.DisplayName, IsEnabled = false };
        ctx.Items.Add(titleItem);

        var openItem = new MenuItem { Header = slot.IsRunning ? "Open new window" : "Open" };
        openItem.Click += (_, _) => _onLaunchNewInstance(slot);
        ctx.Items.Add(openItem);

        var pinItem = new MenuItem { Header = slot.IsPinned ? "Unpin from taskbar" : "Pin to taskbar" };
        pinItem.Click += (_, _) => _onTogglePinTaskbar(slot);
        ctx.Items.Add(pinItem);

        if (slot.IsRunning)
        {
            var closeItem = new MenuItem { Header = slot.RunningWindows.Count > 1 ? "Close all windows" : "Close window" };
            closeItem.Click += (_, _) => _onCloseSlotWindows(slot);
            ctx.Items.Add(closeItem);
        }

        btn.ContextMenu = ctx;
        return btn;
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        if (StartButton.Template.FindName("StartMark", StartButton) is FrameworkElement mark)
        {
            Theme.Md3Animations.AnimateStartMarkWiggle(mark);
        }
        _onToggleStart();
    }

    private void SearchButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe) Theme.Md3Animations.AnimatePopBounce(fe);
        _onOpenSearch();
    }

    private void TaskViewButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe) Theme.Md3Animations.AnimatePopBounce(fe);
        _onToggleTaskView();
    }

    private void ExplorerButton_Click(object sender, RoutedEventArgs e)
    {
        Theme.Md3Animations.AnimateDockLaunchHop(ExplorerButton);
        _onOpenMd3Explorer();
    }
}
