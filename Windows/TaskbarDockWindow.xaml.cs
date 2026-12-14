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
    private readonly Action _onOpenSettings;
    private readonly Action _onOpenTaskbarLayout;
    private readonly Action<TaskbarAppSlot> _onSlotClicked;
    private readonly Action<TaskbarAppSlot> _onTogglePinTaskbar;
    private readonly Action<TaskbarAppSlot> _onLaunchNewInstance;
    private readonly Action<TaskbarAppSlot> _onCloseSlotWindows;
    private readonly Action _onSystemSettingsChanged;
    private readonly Action _onDisplayChanged;

    private MonitorInfo _currentMonitor = WindowHelper.GetPrimaryMonitor();
    private TaskbarLayoutSettings _layout = new();
    private IReadOnlyList<TaskbarAppSlot> _lastSlots = [];
    private HashSet<string> _knownSlotKeys = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _lastForegroundKeys = new(StringComparer.OrdinalIgnoreCase);
    private bool _hasInitializedSlots;
    public event Action? RequestReposition;

    public TaskbarDockWindow(
        Action onToggleStart,
        Action onOpenSearch,
        Action onToggleTaskView,
        Action onOpenMd3Explorer,
        Action onOpenNativeExplorer,
        Action onOpenSettings,
        Action onOpenTaskbarLayout,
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
        _onOpenSettings = onOpenSettings;
        _onOpenTaskbarLayout = onOpenTaskbarLayout;
        _onSlotClicked = onSlotClicked;
        _onTogglePinTaskbar = onTogglePinTaskbar;
        _onLaunchNewInstance = onLaunchNewInstance;
        _onCloseSlotWindows = onCloseSlotWindows;
        _onSystemSettingsChanged = onSystemSettingsChanged;
        _onDisplayChanged = onDisplayChanged;

        InitializeComponent();

        BuildExplorerContextMenu();
        BuildDockContextMenu();
        SourceInitialized += OnSourceInitialized;
        SizeChanged += (_, _) =>
        {
            if (RequestReposition is not null) RequestReposition.Invoke();
            else RecenterOnScreen();
        };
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

    private void BuildDockContextMenu()
    {
        var menu = new ContextMenu();
        var layoutItem = new MenuItem { Header = "Taskbar Layout..." };
        layoutItem.Click += (_, _) => _onOpenTaskbarLayout();
        var settingsItem = new MenuItem { Header = "Theme Studio & Settings" };
        settingsItem.Click += (_, _) => _onOpenSettings();
        menu.Items.Add(layoutItem);
        menu.Items.Add(settingsItem);
        DockPill.ContextMenu = menu;
    }

    public void SetVerticalMaxHeight(double maxPillDipHeight)
    {
        Dispatcher.Invoke(() =>
        {
            if (!_layout.IsVertical || double.IsNaN(maxPillDipHeight) || maxPillDipHeight <= 0)
            {
                DockPill.MaxHeight = double.PositiveInfinity;
                AppSlotsScroll.MaxHeight = double.PositiveInfinity;
                AppSlotsScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
                return;
            }

            DockPill.MaxHeight = maxPillDipHeight;
            double fixedButtonsHeight = StartButton.Height
                + (SearchButton.Visibility == Visibility.Visible ? SearchButton.Height + _layout.IconSpacing : 0)
                + (TaskViewButton.Visibility == Visibility.Visible ? TaskViewButton.Height + _layout.IconSpacing : 0)
                + (ExplorerButton.Visibility == Visibility.Visible ? ExplorerButton.Height + _layout.IconSpacing : 0)
                + _layout.IconSpacing;
            double availableForApps = Math.Max(_layout.PillHeight, maxPillDipHeight - fixedButtonsHeight);
            AppSlotsScroll.MaxHeight = availableForApps;
            AppSlotsScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        });
    }

    private void AppSlotsScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (!_layout.IsVertical) return;
        AppSlotsScroll.ScrollToVerticalOffset(AppSlotsScroll.VerticalOffset - e.Delta * 0.35);
        e.Handled = true;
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
            double spacing = layout.IconSpacing;

            DockPill.Width = vertical ? thick : double.NaN;
            DockPill.Height = vertical ? double.NaN : thick;
            DockPill.CornerRadius = new CornerRadius(radius);

            DockItemsPanel.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
            DockItemsPanel.HorizontalAlignment = vertical ? System.Windows.HorizontalAlignment.Center : System.Windows.HorizontalAlignment.Left;
            DockItemsPanel.VerticalAlignment = vertical ? System.Windows.VerticalAlignment.Top : System.Windows.VerticalAlignment.Center;
            AppSlotsPanel.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;

            StartButton.Width = thick;
            StartButton.Height = thick;
            StartButton.Visibility = layout.ShowStartButton ? Visibility.Visible : Visibility.Collapsed;
            StartButton.ApplyTemplate();
            if (StartButton.Template.FindName("StartCircle", StartButton) is Border startCircle)
                startCircle.CornerRadius = new CornerRadius(radius);
            if (StartButton.Template.FindName("Hover", StartButton) is Border hoverCircle)
                hoverCircle.CornerRadius = new CornerRadius(radius);

            double itemW = vertical ? thick : h;
            double itemH = h;

            SearchButton.Width = itemW;
            SearchButton.Height = itemH;
            SearchButton.Visibility = layout.ShowSearchButton ? Visibility.Visible : Visibility.Collapsed;

            TaskViewButton.Width = itemW;
            TaskViewButton.Height = itemH;
            TaskViewButton.Visibility = layout.ShowTaskViewButton ? Visibility.Visible : Visibility.Collapsed;

            ExplorerButton.Width = itemW;
            ExplorerButton.Height = itemH;
            ExplorerButton.Visibility = layout.ShowExplorerButton ? Visibility.Visible : Visibility.Collapsed;

            RebuildSlotButtons();

            // Reorder sections according to saved DockSectionOrder
            var sectionMap = new Dictionary<string, FrameworkElement>(StringComparer.OrdinalIgnoreCase)
            {
                ["Start"] = StartButton,
                ["Search"] = SearchButton,
                ["TaskView"] = TaskViewButton,
                ["Explorer"] = ExplorerButton,
                ["Apps"] = AppSlotsScroll
            };

            if (!vertical)
            {
                DockPill.MaxHeight = double.PositiveInfinity;
                AppSlotsScroll.MaxHeight = double.PositiveInfinity;
                AppSlotsScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            }

            DockItemsPanel.Children.Clear();
            bool anyVisibleBefore = false;
            foreach (var key in layout.DockSectionOrder)
            {
                if (!sectionMap.TryGetValue(key, out var element)) continue;
                bool isVisible = element.Visibility == Visibility.Visible;
                element.Margin = isVisible && anyVisibleBefore
                    ? (vertical ? new Thickness(0, spacing, 0, 0) : new Thickness(spacing, 0, 0, 0))
                    : new Thickness(0);
                if (isVisible) anyVisibleBefore = true;
                DockItemsPanel.Children.Add(element);
            }

            UpdateLayout();
            if (IsLoaded && _hasInitializedSlots)
            {
                Theme.Md3Animations.AnimateLayoutPulse(DockPill);
            }
            if (RequestReposition is not null) RequestReposition.Invoke();
            else RecenterOnScreen();
        });
    }

    public void UpdateSlots(IReadOnlyList<TaskbarAppSlot> slots)
    {
        Dispatcher.Invoke(() =>
        {
            var prevKeys = _knownSlotKeys;
            var prevFg = _lastForegroundKeys;
            bool animateDeltas = _hasInitializedSlots;

            _lastSlots = slots;
            _knownSlotKeys = new HashSet<string>(slots.Select(s => s.Key), StringComparer.OrdinalIgnoreCase);
            _lastForegroundKeys = new HashSet<string>(slots.Where(s => s.IsForeground).Select(s => s.Key), StringComparer.OrdinalIgnoreCase);
            _hasInitializedSlots = true;

            RebuildSlotButtons(animateDeltas ? prevKeys : null, animateDeltas ? prevFg : null);
            ApplySectionMargins();
            UpdateLayout();
            if (RequestReposition is not null) RequestReposition.Invoke();
            else RecenterOnScreen();
        });
    }

    private void RebuildSlotButtons(HashSet<string>? prevKeys = null, HashSet<string>? prevFg = null)
    {
        AppSlotsPanel.Children.Clear();
        for (int i = 0; i < _lastSlots.Count; i++)
        {
            var slot = _lastSlots[i];
            bool isNewlyAdded = prevKeys is not null && !prevKeys.Contains(slot.Key);
            bool fgChanged = prevFg is not null && slot.IsRunning && (prevFg.Contains(slot.Key) != slot.IsForeground);
            var btn = CreateSlotButton(slot, isFirst: i == 0, animateIndicatorMorph: fgChanged);
            AppSlotsPanel.Children.Add(btn);
            if (isNewlyAdded)
            {
                Theme.Md3Animations.AnimateNewSlotAppear(btn);
            }
        }
        AppSlotsScroll.Visibility = _lastSlots.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplySectionMargins()
    {
        bool vertical = _layout.IsVertical;
        double spacing = _layout.IconSpacing;
        bool anyVisibleBefore = false;
        foreach (UIElement child in DockItemsPanel.Children)
        {
            if (child is not FrameworkElement fe) continue;
            bool isVisible = fe.Visibility == Visibility.Visible;
            fe.Margin = isVisible && anyVisibleBefore
                ? (vertical ? new Thickness(0, spacing, 0, 0) : new Thickness(spacing, 0, 0, 0))
                : new Thickness(0);
            if (isVisible) anyVisibleBefore = true;
        }
    }

    public void PlayEntrance(int delayMs = 70, string edge = "Bottom")
    {
        Theme.Md3Animations.AnimateTaskbarPillEntrance(DockRoot, delayMs, edge);
    }

    public void PositionOnMonitor(MonitorInfo monitor)
    {
        _currentMonitor = monitor;
        RecenterOnScreen();
    }

    public void PlaceOnMonitor(MonitorInfo monitor, Func<double, double, (int PxX, int PxY)> computeOrigin)
    {
        _currentMonitor = monitor;
        if (!IsLoaded) return;
        WindowHelper.PlaceWindowPhysical(this, monitor, computeOrigin);
    }

    private void RecenterOnScreen()
    {
        if (!IsLoaded) return;
        double s = _currentMonitor.DpiScale;
        WindowHelper.PlaceWindowPhysical(this, _currentMonitor, (pxW, _) =>
        {
            int x = _currentMonitor.PhysicalBounds.Left + (int)Math.Round((_currentMonitor.PhysicalBounds.Width - pxW) / 2.0);
            int y = _layout.Position == "Top"
                ? _currentMonitor.PhysicalBounds.Top + (int)Math.Round((_layout.EdgeMargin - ShadowPad) * s)
                : _currentMonitor.PhysicalBounds.Bottom - (int)Math.Round((_layout.PillHeight + _layout.EdgeMargin + ShadowPad) * s);
            return (x, y);
        });
    }

    private Button CreateSlotButton(TaskbarAppSlot slot, bool isFirst, bool animateIndicatorMorph = false)
    {
        bool vertical = _layout.IsVertical;
        double h = _layout.PillHeight;
        double slotW = vertical ? _layout.GetEffectiveThickness() : h;
        double slotH = h;
        double activeSize = Math.Max(32, Math.Min(slotW, slotH) - 2);
        double activeRadius = Math.Min(_layout.GetCornerRadius(), activeSize / 2.0);
        var grid = new Grid { Width = slotW, Height = slotH };

        // Active / foreground circular highlight
        if (slot.IsForeground)
        {
            var activeBg = new Border
            {
                Width = activeSize,
                Height = activeSize,
                CornerRadius = new CornerRadius(activeRadius),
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

        // Running-app indicator bar (anchored to the screen edge)
        if (slot.IsRunning)
        {
            Border indicator;
            if (vertical)
            {
                bool isLeft = _layout.Position == "Left";
                indicator = new Border
                {
                    Width = 3,
                    Height = slot.IsForeground ? 16 : 6,
                    CornerRadius = new CornerRadius(1.5),
                    HorizontalAlignment = isLeft ? System.Windows.HorizontalAlignment.Left : System.Windows.HorizontalAlignment.Right,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center,
                    Margin = isLeft ? new Thickness(2, 0, 0, 0) : new Thickness(0, 0, 2, 0)
                };
            }
            else
            {
                bool isTop = _layout.Position == "Top";
                indicator = new Border
                {
                    Width = slot.IsForeground ? 16 : 6,
                    Height = 3,
                    CornerRadius = new CornerRadius(1.5),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = isTop ? System.Windows.VerticalAlignment.Top : System.Windows.VerticalAlignment.Bottom,
                    Margin = isTop ? new Thickness(0, 2, 0, 0) : new Thickness(0, 0, 0, 2)
                };
            }
            indicator.SetResourceReference(Border.BackgroundProperty, slot.IsForeground ? "Md3Primary" : "Md3OnSurfaceVariant");
            grid.Children.Add(indicator);
            if (animateIndicatorMorph)
            {
                Theme.Md3Animations.AnimateIndicatorMorph(indicator, vertical, slot.IsForeground);
            }
        }

        var btn = new Button
        {
            Style = (Style)FindResource("Md3IconButton"),
            Width = slotW,
            Height = slotH,
            Margin = isFirst
                ? new Thickness(0)
                : (vertical ? new Thickness(0, _layout.IconSpacing, 0, 0) : new Thickness(_layout.IconSpacing, 0, 0, 0)),
            Content = grid,
            ToolTip = slot.IsRunning
                ? $"{slot.DisplayName} ({slot.RunningWindows.Count} window{(slot.RunningWindows.Count == 1 ? "" : "s")})"
                : slot.DisplayName
        };

        btn.MouseEnter += (_, _) => Theme.Md3Animations.AnimateNeighborWave(AppSlotsPanel, btn, entering: true);
        btn.MouseLeave += (_, _) => Theme.Md3Animations.AnimateNeighborWave(AppSlotsPanel, btn, entering: false);

        System.Windows.Automation.AutomationProperties.SetName(btn, slot.DisplayName);
        btn.Click += (_, _) =>
        {
            Theme.Md3Animations.AnimateDockLaunchHop(grid, _layout.Position);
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
        Theme.Md3Animations.AnimateDockLaunchHop(ExplorerButton, _layout.Position);
        _onOpenMd3Explorer();
    }
}
