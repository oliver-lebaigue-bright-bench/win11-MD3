using System.Drawing;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Win11Md3.Models;
using Win11Md3.Theme;
using Win11Md3.Windows;

namespace Win11Md3.Services;

/// <summary>
/// Coordinates per-monitor sets of the three separate floating taskbar pills (Weather, Dock, System Tray),
/// all MD3 flyout panels anchored to whichever display was clicked, live wallpaper theming,
/// real app discovery/running-window tracking, per-monitor fullscreen auto-hide,
/// native taskbar hide/restore, tray recovery icon, and clean exit.
/// </summary>
public sealed class ShellCoordinator : IDisposable
{
    private sealed class MonitorBarSet
    {
        private const double ShadowPad = 14;
        private bool _isPositioning;

        public required MonitorInfo Monitor { get; set; }
        public required TaskbarWeatherWindow WeatherBar { get; init; }
        public required TaskbarDockWindow DockBar { get; init; }
        public required TaskbarTrayWindow TrayBar { get; init; }
        public bool HiddenForFullscreen { get; set; }

        public void ApplyLayout(TaskbarLayoutSettings layout)
        {
            ApplyVisibility(layout);
            WeatherBar.ApplyLayout(layout);
            DockBar.ApplyLayout(layout);
            TrayBar.ApplyLayout(layout);
            PositionAll(layout);
        }

        public void ApplyVisibility(TaskbarLayoutSettings layout)
        {
            WeatherBar.Visibility = (!HiddenForFullscreen && layout.ShowWeatherPill) ? Visibility.Visible : Visibility.Collapsed;
            DockBar.Visibility = (!HiddenForFullscreen && layout.ShowDockPill) ? Visibility.Visible : Visibility.Collapsed;
            TrayBar.Visibility = (!HiddenForFullscreen && layout.ShowTrayPill) ? Visibility.Visible : Visibility.Collapsed;
        }

        public void PositionAll(TaskbarLayoutSettings layout)
        {
            if (_isPositioning) return;
            _isPositioning = true;
            try
            {
                double s = Monitor.DpiScale;
                int shadowPx = (int)Math.Round(ShadowPad * s);
                int edgeMarginPx = (int)Math.Round(layout.EdgeMargin * s);
                int sideMarginPx = (int)Math.Round(layout.SideMargin * s);
                int gapPx = (int)Math.Round(10 * s);

                bool weatherVisible = !HiddenForFullscreen && layout.ShowWeatherPill;
                bool trayVisible = !HiddenForFullscreen && layout.ShowTrayPill;

                if (layout.IsVertical)
                {
                    bool isRight = layout.Position == "Right";
                    int ComputeX(double pxW) => isRight
                        ? Monitor.PhysicalBounds.Right - (int)Math.Round(pxW) - edgeMarginPx + shadowPx
                        : Monitor.PhysicalBounds.Left + edgeMarginPx - shadowPx;

                    int? topOccupiedBottomPx = null;
                    int? bottomOccupiedTopPx = null;

                    if (weatherVisible)
                    {
                        if (!layout.SwapSidePills)
                        {
                            WeatherBar.PlaceOnMonitor(Monitor, (pxW, _) => (ComputeX(pxW), Monitor.PhysicalBounds.Top + sideMarginPx - shadowPx));
                            double wVisualH = Math.Max(0, (WeatherBar.ActualHeight - 2 * ShadowPad) * s);
                            topOccupiedBottomPx = Monitor.PhysicalBounds.Top + sideMarginPx + (int)Math.Round(wVisualH);
                        }
                        else
                        {
                            WeatherBar.PlaceOnMonitor(Monitor, (pxW, pxH) => (ComputeX(pxW), Monitor.PhysicalBounds.Bottom - (int)Math.Round(pxH) - sideMarginPx + shadowPx));
                            double wVisualH = Math.Max(0, (WeatherBar.ActualHeight - 2 * ShadowPad) * s);
                            bottomOccupiedTopPx = Monitor.PhysicalBounds.Bottom - sideMarginPx - (int)Math.Round(wVisualH);
                        }
                    }

                    if (trayVisible)
                    {
                        if (!layout.SwapSidePills)
                        {
                            TrayBar.PlaceOnMonitor(Monitor, (pxW, pxH) => (ComputeX(pxW), Monitor.PhysicalBounds.Bottom - (int)Math.Round(pxH) - sideMarginPx + shadowPx));
                            double tVisualH = Math.Max(0, (TrayBar.ActualHeight - 2 * ShadowPad) * s);
                            bottomOccupiedTopPx = Monitor.PhysicalBounds.Bottom - sideMarginPx - (int)Math.Round(tVisualH);
                        }
                        else
                        {
                            TrayBar.PlaceOnMonitor(Monitor, (pxW, _) => (ComputeX(pxW), Monitor.PhysicalBounds.Top + sideMarginPx - shadowPx));
                            double tVisualH = Math.Max(0, (TrayBar.ActualHeight - 2 * ShadowPad) * s);
                            topOccupiedBottomPx = Monitor.PhysicalBounds.Top + sideMarginPx + (int)Math.Round(tVisualH);
                        }
                    }

                    int availMinY = topOccupiedBottomPx.HasValue
                        ? topOccupiedBottomPx.Value + gapPx
                        : Monitor.PhysicalBounds.Top + sideMarginPx;
                    int availMaxY = bottomOccupiedTopPx.HasValue
                        ? bottomOccupiedTopPx.Value - gapPx
                        : Monitor.PhysicalBounds.Bottom - sideMarginPx;
                    double maxDockDipH = Math.Max(140, (availMaxY - availMinY) / s);
                    DockBar.SetVerticalMaxHeight(maxDockDipH);

                    DockBar.PlaceOnMonitor(Monitor, (pxW, pxH) =>
                    {
                        int dockVisualH = Math.Max(0, (int)Math.Round(pxH) - 2 * shadowPx);
                        int minVisualY = availMinY;
                        int maxVisualY = availMaxY - dockVisualH;

                        int visualY = layout.DockAlignment switch
                        {
                            "Left" => minVisualY,
                            "Right" => maxVisualY,
                            _ => Monitor.PhysicalBounds.Top + (int)Math.Round((Monitor.PhysicalBounds.Height - dockVisualH) / 2.0)
                        };

                        if (minVisualY <= maxVisualY)
                        {
                            visualY = Math.Clamp(visualY, minVisualY, maxVisualY);
                        }

                        return (ComputeX(pxW), visualY - shadowPx);
                    });

                    return;
                }

                int y = layout.Position == "Top"
                    ? Monitor.PhysicalBounds.Top + (int)Math.Round((layout.EdgeMargin - ShadowPad) * s)
                    : Monitor.PhysicalBounds.Bottom - (int)Math.Round((layout.PillHeight + layout.EdgeMargin + ShadowPad) * s);

                int? leftOccupiedRightPx = null;
                int? rightOccupiedLeftPx = null;

                // Position Weather Pill (Left normally, Right when swapped)
                if (weatherVisible)
                {
                    if (!layout.SwapSidePills)
                    {
                        WeatherBar.PlaceOnMonitor(Monitor, (_, _) => (Monitor.PhysicalBounds.Left + sideMarginPx - shadowPx, y));
                        double wVisual = Math.Max(0, (WeatherBar.ActualWidth - 2 * ShadowPad) * s);
                        leftOccupiedRightPx = Monitor.PhysicalBounds.Left + sideMarginPx + (int)Math.Round(wVisual);
                    }
                    else
                    {
                        WeatherBar.PlaceOnMonitor(Monitor, (pxW, _) => (Monitor.PhysicalBounds.Right - (int)Math.Round(pxW) - sideMarginPx + shadowPx, y));
                        double wVisual = Math.Max(0, (WeatherBar.ActualWidth - 2 * ShadowPad) * s);
                        rightOccupiedLeftPx = Monitor.PhysicalBounds.Right - sideMarginPx - (int)Math.Round(wVisual);
                    }
                }

                // Position System Tray Pill (Right normally, Left when swapped)
                if (trayVisible)
                {
                    if (!layout.SwapSidePills)
                    {
                        TrayBar.PlaceOnMonitor(Monitor, (pxW, _) => (Monitor.PhysicalBounds.Right - (int)Math.Round(pxW) - sideMarginPx + shadowPx, y));
                        double tVisual = Math.Max(0, (TrayBar.ActualWidth - 2 * ShadowPad) * s);
                        rightOccupiedLeftPx = Monitor.PhysicalBounds.Right - sideMarginPx - (int)Math.Round(tVisual);
                    }
                    else
                    {
                        TrayBar.PlaceOnMonitor(Monitor, (_, _) => (Monitor.PhysicalBounds.Left + sideMarginPx - shadowPx, y));
                        double tVisual = Math.Max(0, (TrayBar.ActualWidth - 2 * ShadowPad) * s);
                        leftOccupiedRightPx = Monitor.PhysicalBounds.Left + sideMarginPx + (int)Math.Round(tVisual);
                    }
                }

                // Position Center/Left/Right Dock Pill without overlapping side pills
                DockBar.PlaceOnMonitor(Monitor, (pxW, _) =>
                {
                    int dockVisualW = Math.Max(0, (int)Math.Round(pxW) - 2 * shadowPx);
                    int minVisualX = leftOccupiedRightPx.HasValue
                        ? leftOccupiedRightPx.Value + gapPx
                        : Monitor.PhysicalBounds.Left + sideMarginPx;
                    int maxVisualX = rightOccupiedLeftPx.HasValue
                        ? rightOccupiedLeftPx.Value - gapPx - dockVisualW
                        : Monitor.PhysicalBounds.Right - sideMarginPx - dockVisualW;

                    int visualX = layout.DockAlignment switch
                    {
                        "Left" => minVisualX,
                        "Right" => maxVisualX,
                        _ => Monitor.PhysicalBounds.Left + (int)Math.Round((Monitor.PhysicalBounds.Width - dockVisualW) / 2.0)
                    };

                    if (minVisualX <= maxVisualX)
                    {
                        visualX = Math.Clamp(visualX, minVisualX, maxVisualX);
                    }

                    return (visualX - shadowPx, y);
                });
            }
            finally
            {
                _isPositioning = false;
            }
        }

        public void CloseAll()
        {
            WeatherBar.Close();
            DockBar.Close();
            TrayBar.Close();
        }
    }

    public SettingsService Settings { get; } = new();
    public WallpaperColorExtractor WallpaperExtractor { get; } = new();
    public AppDiscoveryService AppDiscovery { get; } = new();
    public RunningWindowsService RunningWindows { get; } = new();
    public SystemControlService SystemControl { get; } = new();
    public WeatherService Weather { get; } = new();
    public NativeTaskbarService NativeTaskbar { get; } = new();
    public DesktopWorkAreaService WorkArea { get; } = new();

    private readonly List<MonitorBarSet> _barSets = [];

    private StartMenuWindow? _startMenu;
    private QuickSettingsWindow? _quickSettings;
    private CalendarNotificationsWindow? _calendarPanel;
    private WidgetsFlyoutWindow? _widgetsPanel;
    private TaskSwitcherWindow? _taskSwitcher;

    private SettingsWindow? _settingsWindow;
    private OnboardingWindow? _onboardingWindow;
    private System.Windows.Forms.NotifyIcon? _notifyIcon;
    private System.Windows.Forms.ToolStripMenuItem? _trayWeatherItem;
    private System.Windows.Forms.ToolStripMenuItem? _trayDockItem;
    private System.Windows.Forms.ToolStripMenuItem? _traySystemItem;

    private readonly DispatcherTimer _tickTimer;
    private readonly DispatcherTimer _workAreaDebounceTimer;
    private int _tickCount;
    private bool _disposed;
    private bool _isCaptureRun;

    public ShellCoordinator()
    {
        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tickTimer.Tick += OnTick;

        _workAreaDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        _workAreaDebounceTimer.Tick += (_, _) =>
        {
            _workAreaDebounceTimer.Stop();
            ApplyDesktopWorkAreas(resizeExistingWindows: true);
        };
    }

    public void Start(string[] args)
    {
        _isCaptureRun = args.Any(a => a.StartsWith("--capture=", StringComparison.OrdinalIgnoreCase));

        // 1. Initialize live wallpaper extraction, motion preference & initial MD3 theme
        Md3Animations.ReducedMotionOverride = Settings.Current.ReducedMotion;
        WallpaperExtractor.WallpaperChanged += OnWallpaperChanged;
        WallpaperExtractor.StartMonitoring();
        ApplyThemeFromSettings(args);

        // 2. Create reusable flyout panels
        _startMenu = new StartMenuWindow(
            AppDiscovery,
            Settings,
            onOpenSettings: OpenSettingsWindow,
            onOpenOnboarding: OpenOnboardingWindow,
            onOpenMd3Explorer: () => OpenMd3Explorer(),
            onPinsChanged: RefreshTaskbarApps,
            onRestoreDefaults: RestoreWindowsDefaultsAndExit,
            onExitApp: ExitCleanly
        );

        _quickSettings = new QuickSettingsWindow(
            SystemControl,
            onToggleDarkMode: ToggleDarkMode,
            onToggleColorSource: ToggleColorSource,
            onOpenThemeStudio: OpenSettingsWindow
        );

        _calendarPanel = new CalendarNotificationsWindow();
        _widgetsPanel = new WidgetsFlyoutWindow(Weather, SystemControl, OpenSettingsWindow);
        _taskSwitcher = new TaskSwitcherWindow(RunningWindows);

        // 3. Spawn floating taskbar sets across all connected monitors (or primary only if disabled)
        RebuildMonitorBars(playEntrance: !_isCaptureRun);
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        // 4. Hide native Windows taskbars (primary + secondary) & reserve desktop work area for real Windows apps
        if (Settings.Current.HideNativeTaskbar && !_isCaptureRun)
        {
            NativeTaskbar.HideTaskbar();
        }
        if (!_isCaptureRun)
        {
            ApplyDesktopWorkAreas(resizeExistingWindows: true);
            // Follow-up pass after Explorer finishes applying ABM_SETSTATE work-area release
            Application.Current?.Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(300);
                if (!_disposed && !_isCaptureRun)
                {
                    ApplyDesktopWorkAreas(resizeExistingWindows: true);
                }
            });
        }

        // 5. Guaranteed Windows Notification Area fallback icon
        InitializeSystemTrayIcon();

        // 6. Load real installed Windows apps & weather asynchronously
        AppDiscovery.AppsLoaded += OnAppsLoaded;
        AppDiscovery.IconsUpdated += (_, _) => Application.Current?.Dispatcher.Invoke(() =>
        {
            RefreshTaskbarApps();
            if (_startMenu is { IsVisible: true }) _startMenu.RefreshContent();
        });
        _ = AppDiscovery.LoadAppsAsync();

        Weather.WeatherUpdated += (_, snap) =>
        {
            foreach (var set in _barSets)
            {
                set.WeatherBar.UpdateWeather(snap);
            }
        };
        _ = Weather.RefreshAsync();

        // 7. Start periodic clock / running-app / per-monitor fullscreen watcher
        _tickTimer.Start();
        RefreshTraySystemStatus();

        // 8. CLI verification hooks or first-run onboarding
        var taskbarTestArg = args.FirstOrDefault(a => a.StartsWith("--verify-taskbar=", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(taskbarTestArg))
        {
            string logPath = taskbarTestArg["--verify-taskbar=".Length..].Trim().Trim('"');
            _ = Task.Run(async () =>
            {
                await Task.Delay(1200);
                bool visibleWhileActive = NativeTaskbarService.IsPrimaryTaskbarVisible();
                System.IO.File.WriteAllText(logPath, $"HiddenByUs={NativeTaskbar.IsHiddenByUs}\r\nVisibleWhileActive={visibleWhileActive}\r\nMonitorBarsCount={_barSets.Count}\r\n");
                Application.Current?.Dispatcher.Invoke(ExitCleanly);
            });
            return;
        }

        var captureArg = args.FirstOrDefault(a => a.StartsWith("--capture=", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(captureArg))
        {
            string outDir = captureArg["--capture=".Length..].Trim().Trim('"');
            _ = CaptureVerificationScreenshotsAsync(outDir);
            return;
        }

        bool skipOnboarding = args.Any(a => a.Equals("--skip-onboarding", StringComparison.OrdinalIgnoreCase));
        var demoArg = args.FirstOrDefault(a => a.StartsWith("--open=", StringComparison.OrdinalIgnoreCase));
        var primary = WindowHelper.GetPrimaryMonitor();

        if (!string.IsNullOrWhiteSpace(demoArg))
        {
            string panel = demoArg["--open=".Length..].Trim().ToLowerInvariant();
            Application.Current?.Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(700);
                switch (panel)
                {
                    case "start": ToggleStart(primary, false); break;
                    case "quicksettings": ToggleQuickSettings(primary); break;
                    case "calendar": ToggleCalendar(primary); break;
                    case "explorer": OpenMd3Explorer(); break;
                    case "onboarding": OpenOnboardingWindow(); break;
                    case "settings": OpenSettingsWindow(); break;
                    case "taskbar": OpenSettingsWindow("TaskbarLayout"); break;
                    case "widgets": ToggleWidgets(primary); break;
                }
            });
        }
        else if (!Settings.Current.OnboardingCompleted && !skipOnboarding)
        {
            OpenOnboardingWindow();
        }
    }

    private void RebuildMonitorBars(bool playEntrance)
    {
        foreach (var existing in _barSets)
        {
            existing.CloseAll();
        }
        _barSets.Clear();

        var allMonitors = WindowHelper.GetAllMonitors();
        var targets = Settings.Current.ShowOnAllMonitors
            ? allMonitors
            : [allMonitors.First()];

        int monitorIndex = 0;
        foreach (var mon in targets)
        {
            var capturedMonitor = mon;
            bool listenSystemMsgs = monitorIndex == 0;

            var weatherBar = new TaskbarWeatherWindow(() => ToggleWidgets(capturedMonitor));
            var dockBar = new TaskbarDockWindow(
                onToggleStart: () => ToggleStart(capturedMonitor, focusSearch: false),
                onOpenSearch: () => ToggleStart(capturedMonitor, focusSearch: true),
                onToggleTaskView: () => ToggleTaskSwitcher(capturedMonitor),
                onOpenMd3Explorer: () => OpenMd3Explorer(),
                onOpenNativeExplorer: () => SystemControlService.OpenNativeExplorer(),
                onOpenSettings: () => OpenSettingsWindow(),
                onOpenTaskbarLayout: () => OpenSettingsWindow("TaskbarLayout"),
                onSlotClicked: OnTaskbarSlotClicked,
                onTogglePinTaskbar: OnTogglePinTaskbarSlot,
                onLaunchNewInstance: OnLaunchSlotNewInstance,
                onCloseSlotWindows: OnCloseSlotWindows,
                onSystemSettingsChanged: listenSystemMsgs ? OnWindowsSettingsChanged : () => { },
                onDisplayChanged: listenSystemMsgs ? OnDisplayChangedFromWndProc : () => { }
            );
            var trayBar = new TaskbarTrayWindow(
                onToggleQuickSettings: () => ToggleQuickSettings(capturedMonitor),
                onToggleCalendar: () => ToggleCalendar(capturedMonitor),
                onOpenSettings: () => OpenSettingsWindow(),
                onOpenTaskbarLayout: () => OpenSettingsWindow("TaskbarLayout"),
                onOpenOnboarding: OpenOnboardingWindow,
                onOpenMd3Explorer: () => OpenMd3Explorer(),
                onRestoreDefaults: RestoreWindowsDefaultsAndExit,
                onExitApp: ExitCleanly
            );

            var set = new MonitorBarSet
            {
                Monitor = capturedMonitor,
                WeatherBar = weatherBar,
                DockBar = dockBar,
                TrayBar = trayBar
            };

            weatherBar.RequestReposition += () => set.PositionAll(Settings.Current.TaskbarLayout);
            dockBar.RequestReposition += () => set.PositionAll(Settings.Current.TaskbarLayout);
            trayBar.RequestReposition += () => set.PositionAll(Settings.Current.TaskbarLayout);

            weatherBar.Show();
            dockBar.Show();
            trayBar.Show();
            set.ApplyLayout(Settings.Current.TaskbarLayout);

            weatherBar.UpdateWeather(Weather.Current);
            trayBar.UpdateClock();

                if (playEntrance)
                {
                    string edge = Settings.Current.TaskbarLayout.Position;
                    int baseDelay = monitorIndex * 60;
                    if (weatherBar.Visibility == Visibility.Visible) weatherBar.PlayEntrance(baseDelay, edge);
                    if (dockBar.Visibility == Visibility.Visible) dockBar.PlayEntrance(baseDelay + 70, edge);
                    if (trayBar.Visibility == Visibility.Visible) trayBar.PlayEntrance(baseDelay + 140, edge);
                }

            _barSets.Add(set);
            monitorIndex++;
        }

        RefreshTaskbarApps();
        RefreshTraySystemStatus();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Application.Current?.Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(300);
            if (_disposed) return;
            RebuildMonitorBars(playEntrance: false);
            if (Settings.Current.HideNativeTaskbar && !_isCaptureRun)
            {
                NativeTaskbar.HideTaskbar();
            }
            if (!_isCaptureRun)
            {
                ApplyDesktopWorkAreas(resizeExistingWindows: true);
            }
            _settingsWindow?.RefreshUi();
        });
    }

    private void OnDisplayChangedFromWndProc()
    {
        Application.Current?.Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(250);
            if (_disposed) return;
            var latest = WindowHelper.GetAllMonitors();
            int expected = Settings.Current.ShowOnAllMonitors ? latest.Count : 1;
            if (expected != _barSets.Count)
            {
                RebuildMonitorBars(playEntrance: false);
            }
            else
            {
                for (int i = 0; i < _barSets.Count && i < latest.Count; i++)
                {
                    _barSets[i].Monitor = latest[i];
                    _barSets[i].PositionAll(Settings.Current.TaskbarLayout);
                }
            }
            if (!_isCaptureRun)
            {
                ApplyDesktopWorkAreas(resizeExistingWindows: true);
            }
        });
    }

    private void ApplyThemeFromSettings(string[] args)
    {
        string? cliTheme = args.FirstOrDefault(a => a.StartsWith("--theme=", StringComparison.OrdinalIgnoreCase))?["--theme=".Length..];
        string? cliPreset = args.FirstOrDefault(a => a.StartsWith("--preset=", StringComparison.OrdinalIgnoreCase))?["--preset=".Length..];

        string modeStr = cliTheme ?? Settings.Current.ThemeMode;
        Md3ThemeMode mode = modeStr.Equals("Dark", StringComparison.OrdinalIgnoreCase)
            ? Md3ThemeMode.Dark
            : modeStr.Equals("Light", StringComparison.OrdinalIgnoreCase)
                ? Md3ThemeMode.Light
                : Md3ThemeManager.DetectWindowsThemeMode();

        Md3ColorSource source;
        string presetId = Settings.Current.ManualPresetId;
        if (!string.IsNullOrWhiteSpace(cliPreset))
        {
            if (cliPreset.Equals("Dynamic", StringComparison.OrdinalIgnoreCase) ||
                cliPreset.Equals("DynamicWallpaper", StringComparison.OrdinalIgnoreCase))
            {
                source = Md3ColorSource.DynamicWallpaper;
            }
            else
            {
                source = Md3ColorSource.ManualPreset;
                presetId = Md3ColorTokens.FindPreset(cliPreset).Id;
            }
        }
        else
        {
            source = Settings.Current.ColorSource.Equals("DynamicWallpaper", StringComparison.OrdinalIgnoreCase)
                ? Md3ColorSource.DynamicWallpaper
                : Md3ColorSource.ManualPreset;
        }

        System.Windows.Media.Color? customSeed = null;
        if (source == Md3ColorSource.DynamicWallpaper && !string.IsNullOrWhiteSpace(Settings.Current.CustomSeedHex))
        {
            try { customSeed = Md3ColorTokens.ColorFromHex(Settings.Current.CustomSeedHex); } catch { /* ignore */ }
        }

        Md3ThemeManager.ApplyWallpaperResult(WallpaperExtractor.CurrentResult);
        Md3ThemeManager.ApplyTheme(mode, source, customSeed, presetId);
    }

    private void OnAppsLoaded(object? sender, EventArgs e)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            bool changed = false;
            if (Settings.Current.PinnedStartAppIds.Count == 0)
            {
                Settings.Current.PinnedStartAppIds = AppDiscovery.PickDefaultStartPins();
                changed = true;
            }
            if (Settings.Current.PinnedTaskbarAppIds.Count == 0)
            {
                Settings.Current.PinnedTaskbarAppIds = AppDiscovery.PickDefaultTaskbarPins();
                changed = true;
            }
            if (changed) Settings.Save();

            RefreshTaskbarApps();
            if (_startMenu is { IsVisible: true })
            {
                _startMenu.RefreshContent();
            }
        });
    }

    private void OnWallpaperChanged(object? sender, WallpaperExtractionResult result)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            Md3ThemeManager.ApplyWallpaperResult(result);
            if (Md3ThemeManager.CurrentSource == Md3ColorSource.DynamicWallpaper)
            {
                _calendarPanel?.PushNotice(
                    "Wallpaper palette updated",
                    $"Synced Material You theme ({HctColorEngine.ToHex(result.SeedColor)}) from active wallpaper.");
            }
        });
    }

    private void OnWindowsSettingsChanged()
    {
        WallpaperExtractor.NotifySystemSettingChanged();
        if (Settings.Current.ThemeMode.Equals("System", StringComparison.OrdinalIgnoreCase))
        {
            var detected = Md3ThemeManager.DetectWindowsThemeMode();
            if (detected != Md3ThemeManager.CurrentMode)
            {
                Md3ThemeManager.ApplyTheme(detected, Md3ThemeManager.CurrentSource);
            }
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _tickCount++;

        foreach (var set in _barSets)
        {
            set.TrayBar.UpdateClock();
        }

        if (Settings.Current.HideNativeTaskbar && NativeTaskbar.IsHiddenByUs)
        {
            NativeTaskbar.EnsureHidden();
        }

        // Per-monitor fullscreen auto-hide: hiding on Display 2 leaves Display 1 visible!
        foreach (var set in _barSets)
        {
            if (Settings.Current.AutoHideOnFullscreen)
            {
                bool isFs = RunningWindows.IsForegroundWindowFullscreenOnScreen(set.Monitor.PhysicalBounds);
                if (isFs != set.HiddenForFullscreen)
                {
                    set.HiddenForFullscreen = isFs;
                    set.ApplyVisibility(Settings.Current.TaskbarLayout);
                }
            }
            else if (set.HiddenForFullscreen)
            {
                set.HiddenForFullscreen = false;
                set.ApplyVisibility(Settings.Current.TaskbarLayout);
            }
        }

        if (_tickCount % 2 == 0)
        {
            RefreshTaskbarApps();
        }

        if (_tickCount % 3 == 0)
        {
            RefreshTraySystemStatus();
        }

        if (_tickCount % 900 == 0)
        {
            _ = Weather.RefreshAsync();
        }
    }

    private void RefreshTraySystemStatus()
    {
        var net = SystemControl.GetNetworkStatus();
        var audio = SystemControl.GetMasterAudio();
        var power = SystemControl.GetPowerStatus();
        string volGlyph = SystemControl.GetVolumeGlyph(audio.VolumePercent, audio.IsMuted);

        foreach (var set in _barSets)
        {
            set.TrayBar.UpdateSystemStatus(net, volGlyph, audio.VolumePercent, power);
        }
    }

    private void RefreshTaskbarApps()
    {
        var running = RunningWindows.GetRunningWindows();
        var slots = new List<TaskbarAppSlot>();
        var claimedWindows = new HashSet<nint>();

        if (Settings.Current.TaskbarLayout.ShowPinnedApps)
        {
            foreach (var appId in Settings.Current.PinnedTaskbarAppIds)
            {
                var app = AppDiscovery.FindById(appId);
                if (app is null) continue;

                var slot = new TaskbarAppSlot
                {
                    Key = app.Id,
                    DisplayName = app.Name,
                    PinnedApp = app,
                    Icon = app.Icon
                };

                foreach (var win in running)
                {
                    if (MatchesApp(app, win))
                    {
                        slot.RunningWindows.Add(win);
                        claimedWindows.Add(win.Hwnd);
                        slot.Icon ??= win.Icon;
                    }
                }

                slots.Add(slot);
            }
        }

        if (Settings.Current.TaskbarLayout.ShowRunningUnpinnedApps)
        {
            var unpinnedGroups = running
                .Where(w => !claimedWindows.Contains(w.Hwnd))
                .GroupBy(w => w.ProcessName, StringComparer.OrdinalIgnoreCase)
                .Take(8);

            foreach (var group in unpinnedGroups)
            {
                var first = group.First();
                var matchedInstalled = AppDiscovery.FindByProcessName(first.ProcessName, first.ExecutablePath);
                bool isUwpHost = first.ProcessName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase);
                var slot = new TaskbarAppSlot
                {
                    Key = matchedInstalled?.Id ?? $"proc:{first.ProcessName}",
                    DisplayName = matchedInstalled?.Name ?? first.ProcessName,
                    PinnedApp = null,
                    Icon = isUwpHost
                        ? (matchedInstalled?.Icon ?? first.Icon)
                        : (first.Icon ?? matchedInstalled?.Icon)
                };
                slot.RunningWindows.AddRange(group);
                slots.Add(slot);
            }
        }

        foreach (var set in _barSets)
        {
            set.DockBar.UpdateSlots(slots);
        }
    }

    private static bool MatchesApp(InstalledApp app, RunningWindowInfo win)
    {
        if (!string.IsNullOrWhiteSpace(app.ExecutableName) &&
            string.Equals(app.ExecutableName, win.ProcessName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string cleanApp = app.Name.Replace(" ", "");
        if (string.Equals(cleanApp, win.ProcessName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (win.Title.Contains(app.Name, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private void OnTaskbarSlotClicked(TaskbarAppSlot slot)
    {
        HideAllFlyouts();
        if (slot.IsRunning)
        {
            RunningWindowsService.ActivateOrToggleWindow(slot.RunningWindows[0]);
            RefreshTaskbarApps();
        }
        else if (slot.PinnedApp is not null)
        {
            AppDiscoveryService.LaunchApp(slot.PinnedApp);
        }
    }

    private void OnLaunchSlotNewInstance(TaskbarAppSlot slot)
    {
        if (slot.PinnedApp is not null)
        {
            AppDiscoveryService.LaunchApp(slot.PinnedApp);
        }
        else if (slot.RunningWindows.FirstOrDefault()?.ExecutablePath is { Length: > 0 } exe)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true }); } catch { /* ignore */ }
        }
    }

    private void OnTogglePinTaskbarSlot(TaskbarAppSlot slot)
    {
        string? appId = slot.PinnedApp?.Id;
        if (string.IsNullOrWhiteSpace(appId))
        {
            var match = slot.RunningWindows.FirstOrDefault() is { } w
                ? AppDiscovery.FindByProcessName(w.ProcessName, w.ExecutablePath)
                : null;
            appId = match?.Id;
        }

        if (string.IsNullOrWhiteSpace(appId)) return;

        var list = Settings.Current.PinnedTaskbarAppIds;
        int idx = list.FindIndex(id => string.Equals(id, appId, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) list.RemoveAt(idx);
        else list.Add(appId);

        Settings.Save();
        RefreshTaskbarApps();
    }

    private void OnCloseSlotWindows(TaskbarAppSlot slot)
    {
        foreach (var win in slot.RunningWindows)
        {
            RunningWindowsService.CloseWindow(win.Hwnd);
        }
        Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(250);
            RefreshTaskbarApps();
        });
    }

    // --- Per-Monitor Flyout Coordination ---

    private void HideAllFlyouts(Window? except = null)
    {
        if (_startMenu is not null && _startMenu != except && _startMenu.IsVisible) _startMenu.Hide();
        if (_quickSettings is not null && _quickSettings != except && _quickSettings.IsVisible) _quickSettings.Hide();
        if (_calendarPanel is not null && _calendarPanel != except && _calendarPanel.IsVisible) _calendarPanel.Hide();
        if (_widgetsPanel is not null && _widgetsPanel != except && _widgetsPanel.IsVisible) _widgetsPanel.Hide();
        if (_taskSwitcher is not null && _taskSwitcher != except && _taskSwitcher.IsVisible) _taskSwitcher.Hide();
    }

    private void ToggleStart(MonitorInfo monitor, bool focusSearch)
    {
        if (_startMenu is null || !Settings.Current.TaskbarLayout.EnableStartMenuPanel) return;
        if (_startMenu.IsVisible && !focusSearch)
        {
            _startMenu.HideAnimated();
            return;
        }
        HideAllFlyouts(_startMenu);
        _startMenu.ShowAtMonitor(monitor, focusSearch, Settings.Current.TaskbarLayout);
    }

    private void ToggleQuickSettings(MonitorInfo monitor)
    {
        if (_quickSettings is null || !Settings.Current.TaskbarLayout.EnableQuickSettingsPanel) return;
        if (_quickSettings.IsVisible)
        {
            _quickSettings.HideAnimated();
            return;
        }
        HideAllFlyouts(_quickSettings);
        _quickSettings.ShowAtMonitor(monitor, Settings.Current.TaskbarLayout);
    }

    private void ToggleCalendar(MonitorInfo monitor)
    {
        if (_calendarPanel is null || !Settings.Current.TaskbarLayout.EnableCalendarPanel) return;
        if (_calendarPanel.IsVisible)
        {
            _calendarPanel.HideAnimated();
            return;
        }
        HideAllFlyouts(_calendarPanel);
        _calendarPanel.ShowAtMonitor(monitor, Settings.Current.TaskbarLayout);
    }

    private void ToggleWidgets(MonitorInfo monitor)
    {
        if (_widgetsPanel is null || !Settings.Current.TaskbarLayout.EnableWidgetsPanel) return;
        if (_widgetsPanel.IsVisible)
        {
            _widgetsPanel.HideAnimated();
            return;
        }
        HideAllFlyouts(_widgetsPanel);
        _widgetsPanel.ShowAtMonitor(monitor, Settings.Current.TaskbarLayout);
    }

    private void ToggleTaskSwitcher(MonitorInfo monitor)
    {
        if (_taskSwitcher is null || !Settings.Current.TaskbarLayout.EnableTaskSwitcherPanel) return;
        if (_taskSwitcher.IsVisible)
        {
            _taskSwitcher.HideAnimated();
            return;
        }
        HideAllFlyouts(_taskSwitcher);
        _taskSwitcher.ShowAtMonitor(monitor, Settings.Current.TaskbarLayout);
    }

    // --- Theme Controls ---

    private void ToggleDarkMode()
    {
        var next = Md3ThemeManager.CurrentMode == Md3ThemeMode.Light ? Md3ThemeMode.Dark : Md3ThemeMode.Light;
        bool isDark = next == Md3ThemeMode.Dark;

        SystemControlService.SetWindowsDarkMode(isDark);

        Settings.Current.ThemeMode = isDark ? "Dark" : "Light";
        Settings.Save();
        Md3ThemeManager.ApplyTheme(next, Md3ThemeManager.CurrentSource, null, Settings.Current.ManualPresetId);
    }

    private void ToggleColorSource()
    {
        var next = Md3ThemeManager.CurrentSource == Md3ColorSource.DynamicWallpaper
            ? Md3ColorSource.ManualPreset
            : Md3ColorSource.DynamicWallpaper;
        SetColorSource(next, null, Settings.Current.ManualPresetId);
    }

    private void SetThemeModeSetting(string modeSetting)
    {
        Settings.Current.ThemeMode = modeSetting;
        Settings.Save();
        var mode = modeSetting switch
        {
            "Dark" => Md3ThemeMode.Dark,
            "Light" => Md3ThemeMode.Light,
            _ => Md3ThemeManager.DetectWindowsThemeMode()
        };
        Md3ThemeManager.ApplyTheme(mode, Md3ThemeManager.CurrentSource, null, Settings.Current.ManualPresetId);
    }

    private void SetColorSource(Md3ColorSource source, System.Windows.Media.Color? seedOverride, string? presetId = null)
    {
        Settings.Current.ColorSource = source == Md3ColorSource.ManualPreset ? "ManualPreset" : "DynamicWallpaper";
        if (!string.IsNullOrWhiteSpace(presetId))
        {
            Settings.Current.ManualPresetId = Md3ColorTokens.FindPreset(presetId).Id;
        }
        Settings.Current.CustomSeedHex = seedOverride.HasValue ? HctColorEngine.ToHex(seedOverride.Value) : null;
        Settings.Save();
        Md3ThemeManager.ApplyTheme(Md3ThemeManager.CurrentMode, source, seedOverride, Settings.Current.ManualPresetId);
    }

    // --- Companion Windows ---

    public void OpenMd3Explorer(string? path = null)
    {
        HideAllFlyouts();
        var win = new Md3ExplorerWindow(path);
        win.Show();
        win.Activate();
    }

    private void ApplyDesktopWorkAreas(bool resizeExistingWindows)
    {
        if (_disposed || _isCaptureRun) return;
        var allMonitors = WindowHelper.GetAllMonitors();
        var activeMonitors = _barSets.Count > 0
            ? _barSets.Select(s => s.Monitor).ToList()
            : (Settings.Current.ShowOnAllMonitors ? allMonitors : [allMonitors.First()]);

        WorkArea.ApplyWorkAreas(
            allMonitors,
            activeMonitors,
            Settings.Current.TaskbarLayout,
            Settings.Current.HideNativeTaskbar,
            resizeExistingWindows);
    }

    private void ScheduleDesktopWorkAreaUpdate()
    {
        if (_disposed || _isCaptureRun) return;
        _workAreaDebounceTimer.Stop();
        _workAreaDebounceTimer.Start();
    }

    private void ApplyTaskbarLayoutToAllBars()
    {
        var layout = Settings.Current.TaskbarLayout;
        if (!layout.EnableStartMenuPanel && _startMenu is { IsVisible: true }) _startMenu.Hide();
        if (!layout.EnableQuickSettingsPanel && _quickSettings is { IsVisible: true }) _quickSettings.Hide();
        if (!layout.EnableCalendarPanel && _calendarPanel is { IsVisible: true }) _calendarPanel.Hide();
        if (!layout.EnableWidgetsPanel && _widgetsPanel is { IsVisible: true }) _widgetsPanel.Hide();
        if (!layout.EnableTaskSwitcherPanel && _taskSwitcher is { IsVisible: true }) _taskSwitcher.Hide();

        foreach (var set in _barSets)
        {
            set.ApplyLayout(layout);
        }
        RefreshTaskbarApps();
        ScheduleDesktopWorkAreaUpdate();
        SyncTrayPanelsMenuChecks();
    }

    public void OpenSettingsWindow() => OpenSettingsWindow("Appearance");

    public void OpenSettingsWindow(string initialPage)
    {
        HideAllFlyouts();
        if (_settingsWindow is null || !_settingsWindow.IsLoaded)
        {
            _settingsWindow = new SettingsWindow(
                Settings,
                SetThemeModeSetting,
                SetColorSource,
                onRescanWallpaper: () =>
                {
                    var res = WallpaperExtractor.RefreshNow(raiseEvent: false);
                    Md3ThemeManager.ApplyWallpaperResult(res);
                },
                onHideNativeTaskbarChanged: hide =>
                {
                    if (hide) NativeTaskbar.HideTaskbar();
                    else NativeTaskbar.RestoreTaskbar();
                    ApplyDesktopWorkAreas(resizeExistingWindows: true);
                    Application.Current?.Dispatcher.InvokeAsync(async () =>
                    {
                        await Task.Delay(300);
                        if (!_disposed && !_isCaptureRun)
                        {
                            ApplyDesktopWorkAreas(resizeExistingWindows: true);
                        }
                    });
                },
                onShowOnAllMonitorsChanged: _ =>
                {
                    RebuildMonitorBars(playEntrance: true);
                    ApplyDesktopWorkAreas(resizeExistingWindows: true);
                },
                onTaskbarLayoutChanged: ApplyTaskbarLayoutToAllBars,
                onOpenOnboarding: OpenOnboardingWindow,
                onRestoreDefaults: RestoreWindowsDefaultsAndExit,
                onExitApp: ExitCleanly,
                initialPage: initialPage
            );
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
            WindowHelper.BringToFront(_settingsWindow);
        }
        else
        {
            _settingsWindow.SelectPage(initialPage);
            _settingsWindow.RefreshUi();
            WindowHelper.BringToFront(_settingsWindow);
        }
    }

    public void OpenOnboardingWindow()
    {
        HideAllFlyouts();
        if (_onboardingWindow is null || !_onboardingWindow.IsLoaded)
        {
            _onboardingWindow = new OnboardingWindow(Settings, (mode, source, presetId) =>
            {
                Settings.Current.ThemeMode = mode == Md3ThemeMode.Dark ? "Dark" : "Light";
                Settings.Current.ColorSource = source == Md3ColorSource.ManualPreset ? "ManualPreset" : "DynamicWallpaper";
                if (!string.IsNullOrWhiteSpace(presetId))
                {
                    Settings.Current.ManualPresetId = Md3ColorTokens.FindPreset(presetId).Id;
                }
                Settings.Save();
                Md3ThemeManager.ApplyTheme(mode, source, null, Settings.Current.ManualPresetId);
            });
            _onboardingWindow.Closed += (_, _) => _onboardingWindow = null;
            _onboardingWindow.Show();
        }
        else
        {
            _onboardingWindow.Activate();
        }
    }

    private void SyncTrayPanelsMenuChecks()
    {
        var layout = Settings.Current.TaskbarLayout;
        if (_trayWeatherItem is not null) _trayWeatherItem.Checked = layout.ShowWeatherPill;
        if (_trayDockItem is not null) _trayDockItem.Checked = layout.ShowDockPill;
        if (_traySystemItem is not null) _traySystemItem.Checked = layout.ShowTrayPill;
    }

    private void TogglePanelFromTray(Action<TaskbarLayoutSettings> mutate)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            mutate(Settings.Current.TaskbarLayout);
            Settings.Save();
            ApplyTaskbarLayoutToAllBars();
            _settingsWindow?.RefreshUi();
        });
    }

    private void InitializeSystemTrayIcon()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Theme Studio & Settings", null, (_, _) => Application.Current.Dispatcher.Invoke(() => OpenSettingsWindow()));
        menu.Items.Add("Taskbar Layout...", null, (_, _) => Application.Current.Dispatcher.Invoke(() => OpenSettingsWindow("TaskbarLayout")));
        menu.Items.Add("Open MD3 File Manager", null, (_, _) => Application.Current.Dispatcher.Invoke(() => OpenMd3Explorer()));

        var panelsSubmenu = new System.Windows.Forms.ToolStripMenuItem("Toggle Panels");
        _trayWeatherItem = new System.Windows.Forms.ToolStripMenuItem("Weather & Widgets Pill") { CheckOnClick = true };
        _trayWeatherItem.Click += (_, _) => TogglePanelFromTray(l => l.ShowWeatherPill = _trayWeatherItem!.Checked);
        _trayDockItem = new System.Windows.Forms.ToolStripMenuItem("App Dock Pill") { CheckOnClick = true };
        _trayDockItem.Click += (_, _) => TogglePanelFromTray(l => l.ShowDockPill = _trayDockItem!.Checked);
        _traySystemItem = new System.Windows.Forms.ToolStripMenuItem("System Tray & Clock Pill") { CheckOnClick = true };
        _traySystemItem.Click += (_, _) => TogglePanelFromTray(l => l.ShowTrayPill = _traySystemItem!.Checked);
        panelsSubmenu.DropDownItems.Add(_trayWeatherItem);
        panelsSubmenu.DropDownItems.Add(_trayDockItem);
        panelsSubmenu.DropDownItems.Add(_traySystemItem);
        menu.Items.Add(panelsSubmenu);
        SyncTrayPanelsMenuChecks();
        menu.Items.Add("Toggle Light / Dark Mode", null, (_, _) => Application.Current.Dispatcher.Invoke(ToggleDarkMode));
        menu.Items.Add("Toggle Dynamic / Manual Color Scheme", null, (_, _) => Application.Current.Dispatcher.Invoke(ToggleColorSource));
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Restore Windows Defaults", null, (_, _) => Application.Current.Dispatcher.Invoke(RestoreWindowsDefaultsAndExit));
        menu.Items.Add("Exit Windows 11 MD3", null, (_, _) => Application.Current.Dispatcher.Invoke(ExitCleanly));

        _notifyIcon = new System.Windows.Forms.NotifyIcon
        {
            Text = $"Windows 11 MD3 {AppVersionInfo.DisplayVersion}",
            Icon = CreateTrayIcon(),
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => Application.Current.Dispatcher.Invoke(() => OpenSettingsWindow());
    }

    private static Icon CreateTrayIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var bg = new SolidBrush(System.Drawing.Color.FromArgb(103, 80, 164));
        g.FillEllipse(bg, 1, 1, 30, 30);
        using var fg = new SolidBrush(System.Drawing.Color.White);
        g.FillRectangle(fg, 9, 9, 6, 6);
        g.FillRectangle(fg, 17, 9, 6, 6);
        g.FillRectangle(fg, 9, 17, 6, 6);
        g.FillRectangle(fg, 17, 17, 6, 6);
        return Icon.FromHandle(bmp.GetHicon());
    }

    private async Task CaptureVerificationScreenshotsAsync(string outDir)
    {
        try
        {
            System.IO.Directory.CreateDirectory(outDir);

            for (int i = 0; i < 60 && (AppDiscovery.Apps.Count == 0 || AppDiscovery.Apps.Count(a => a.Icon is not null) < 12); i++)
            {
                await Task.Delay(150);
            }
            await Task.Delay(300);
            RefreshTaskbarApps();
            RefreshTraySystemStatus();

            var monitors = WindowHelper.GetAllMonitors();
            var primary = monitors.First();
            var wp = WallpaperExtractor.CurrentResult;
            var net = SystemControl.GetNetworkStatus();
            var wifiRadio = SystemControl.GetWifiRadio();
            var btRadio = SystemControl.GetBluetoothRadio();
            var bright = SystemControl.GetDisplayBrightness(nint.Zero);
            var audio = SystemControl.GetMasterAudio();
            var power = SystemControl.GetPowerStatus();

            var summary = new System.Text.StringBuilder();
            summary.AppendLine($"MonitorsDetected={monitors.Count}");
            summary.AppendLine($"ActiveTaskbarMonitorSets={_barSets.Count}");
            foreach (var m in monitors)
            {
                summary.AppendLine($"Monitor={m.DeviceName} Primary={m.IsPrimary} Bounds={m.PhysicalBounds} DpiScale={m.DpiScale:0.##}");
            }
            summary.AppendLine($"WallpaperSucceeded={wp.Succeeded}");
            summary.AppendLine($"InstalledAppsCount={AppDiscovery.Apps.Count}");
            summary.AppendLine($"Network={net.Label} (Connected={net.IsConnected})");
            summary.AppendLine($"WifiRadio=Available:{wifiRadio.Available} State:{wifiRadio.State}");
            summary.AppendLine($"BluetoothRadio=Available:{btRadio.Available} State:{btRadio.State}");
            summary.AppendLine($"Brightness=Supported:{bright.IsSupported} Percent:{bright.Percent}%");
            summary.AppendLine($"AudioSupported={audio.Supported} Volume={audio.VolumePercent}% Muted={audio.IsMuted}");
            summary.AppendLine($"Power={power.DisplayText}");
            System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "diagnostics.txt"), summary.ToString());

            // Verify flyouts & windows render cleanly
            var targetMonitor = monitors.Count > 1 ? monitors[1] : primary;

            ToggleQuickSettings(targetMonitor);
            await Task.Delay(380);
            SaveVisualPng(_quickSettings!, System.IO.Path.Combine(outDir, "app_quicksettings.png"));
            _quickSettings!.Hide();

            ToggleWidgets(primary);
            await Task.Delay(380);
            SaveVisualPng(_widgetsPanel!, System.IO.Path.Combine(outDir, "app_widgets.png"));
            _widgetsPanel!.Hide();

            ToggleCalendar(primary);
            await Task.Delay(380);
            SaveVisualPng(_calendarPanel!, System.IO.Path.Combine(outDir, "app_calendar.png"));
            _calendarPanel!.Hide();

            ToggleStart(primary, focusSearch: false);
            await Task.Delay(380);
            SaveVisualPng(_startMenu!, System.IO.Path.Combine(outDir, "app_start.png"));
            _startMenu!.Hide();

            OpenSettingsWindow("Appearance");
            await Task.Delay(380);
            SaveVisualPng(_settingsWindow!, System.IO.Path.Combine(outDir, "app_settings.png"));
            _settingsWindow!.Close();

            OpenOnboardingWindow();
            await Task.Delay(380);
            SaveVisualPng(_onboardingWindow!, System.IO.Path.Combine(outDir, "app_onboarding.png"));
            _onboardingWindow!.Close();

            var exp = new Md3ExplorerWindow();
            exp.Show();
            await Task.Delay(420);
            SaveVisualPng(exp, System.IO.Path.Combine(outDir, "app_explorer.png"));
            exp.Close();

            if (_barSets.Count > 0)
            {
                SaveVisualPng(_barSets[0].WeatherBar, System.IO.Path.Combine(outDir, "app_weather_pill.png"));
            }
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "capture_error.txt"), ex.ToString());
        }
        finally
        {
            ExitCleanly();
        }
    }

    private static System.Windows.Media.Imaging.RenderTargetBitmap? RenderVisualToBitmap(Window win)
    {
        win.UpdateLayout();
        int width = Math.Max(1, (int)Math.Ceiling(win.ActualWidth));
        int height = Math.Max(1, (int)Math.Ceiling(win.ActualHeight));
        if (width <= 1 || height <= 1) return null;

        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(win);
        return rtb;
    }

    private static void SaveVisualPng(Window win, string filePath)
    {
        var rtb = RenderVisualToBitmap(win);
        if (rtb is null) return;
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using var fs = new System.IO.FileStream(filePath, System.IO.FileMode.Create, System.IO.FileAccess.Write);
        encoder.Save(fs);
    }

    private void RestoreWindowsDefaultsAndExit()
    {
        var res = System.Windows.MessageBox.Show(
            "Restore Windows defaults? This removes Windows 11 MD3 from startup, resets saved pins & theme settings, and exits cleanly back to the normal Windows desktop.",
            "Restore Windows Defaults",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (res != MessageBoxResult.Yes) return;

        Settings.RestoreWindowsDefaults();
        ExitCleanly();
    }

    public void ExitCleanly()
    {
        Dispose();
        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _tickTimer.Stop();
        _workAreaDebounceTimer.Stop();
        NativeTaskbar.RestoreTaskbar();
        WorkArea.RestoreWorkAreas(resizeExistingWindows: true);
        WallpaperExtractor.Dispose();

        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }

        _startMenu?.Close();
        _quickSettings?.Close();
        _calendarPanel?.Close();
        _widgetsPanel?.Close();
        _taskSwitcher?.Close();
        _settingsWindow?.Close();
        _onboardingWindow?.Close();

        foreach (var set in _barSets)
        {
            set.CloseAll();
        }
        _barSets.Clear();
    }
}
