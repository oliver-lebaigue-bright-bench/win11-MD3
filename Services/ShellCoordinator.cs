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
        public required MonitorInfo Monitor { get; set; }
        public required TaskbarWeatherWindow WeatherBar { get; init; }
        public required TaskbarDockWindow DockBar { get; init; }
        public required TaskbarTrayWindow TrayBar { get; init; }
        public bool HiddenForFullscreen { get; set; }

        public void PositionAll()
        {
            WeatherBar.PositionOnMonitor(Monitor);
            DockBar.PositionOnMonitor(Monitor);
            TrayBar.PositionOnMonitor(Monitor);
        }

        public void SetVisibility(Visibility vis)
        {
            WeatherBar.Visibility = vis;
            DockBar.Visibility = vis;
            TrayBar.Visibility = vis;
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

    private readonly List<MonitorBarSet> _barSets = [];

    private StartMenuWindow? _startMenu;
    private QuickSettingsWindow? _quickSettings;
    private CalendarNotificationsWindow? _calendarPanel;
    private WidgetsFlyoutWindow? _widgetsPanel;
    private TaskSwitcherWindow? _taskSwitcher;

    private SettingsWindow? _settingsWindow;
    private OnboardingWindow? _onboardingWindow;
    private System.Windows.Forms.NotifyIcon? _notifyIcon;

    private readonly DispatcherTimer _tickTimer;
    private int _tickCount;
    private bool _disposed;
    private bool _isCaptureRun;

    public ShellCoordinator()
    {
        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tickTimer.Tick += OnTick;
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

        // 4. Hide native Windows taskbars (primary + secondary) while active
        if (Settings.Current.HideNativeTaskbar && !_isCaptureRun)
        {
            NativeTaskbar.HideTaskbar();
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
            Application.Current.Dispatcher.InvokeAsync(async () =>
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
                onOpenSettings: OpenSettingsWindow,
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

            weatherBar.Show();
            dockBar.Show();
            trayBar.Show();
            set.PositionAll();

            weatherBar.UpdateWeather(Weather.Current);
            trayBar.UpdateClock();

            if (playEntrance)
            {
                int baseDelay = monitorIndex * 60;
                weatherBar.PlayEntrance(baseDelay);
                dockBar.PlayEntrance(baseDelay + 70);
                trayBar.PlayEntrance(baseDelay + 140);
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
                    _barSets[i].PositionAll();
                }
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

        string sourceStr = cliPreset ?? Settings.Current.ColorSource;
        Md3ColorSource source = sourceStr.Equals("Figma", StringComparison.OrdinalIgnoreCase) ||
                                sourceStr.Equals("FigmaPurplePreset", StringComparison.OrdinalIgnoreCase)
            ? Md3ColorSource.FigmaPurplePreset
            : Md3ColorSource.DynamicWallpaper;

        System.Windows.Media.Color? customSeed = null;
        if (source == Md3ColorSource.DynamicWallpaper && !string.IsNullOrWhiteSpace(Settings.Current.CustomSeedHex))
        {
            try { customSeed = Md3ColorTokens.ColorFromHex(Settings.Current.CustomSeedHex); } catch { /* ignore */ }
        }

        Md3ThemeManager.ApplyWallpaperResult(WallpaperExtractor.CurrentResult);
        Md3ThemeManager.ApplyTheme(mode, source, customSeed);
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
                    set.SetVisibility(isFs ? Visibility.Collapsed : Visibility.Visible);
                }
            }
            else if (set.HiddenForFullscreen)
            {
                set.HiddenForFullscreen = false;
                set.SetVisibility(Visibility.Visible);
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

        var unpinnedGroups = running
            .Where(w => !claimedWindows.Contains(w.Hwnd))
            .GroupBy(w => w.ProcessName, StringComparer.OrdinalIgnoreCase)
            .Take(8);

        foreach (var group in unpinnedGroups)
        {
            var first = group.First();
            var matchedInstalled = AppDiscovery.FindByProcessName(first.ProcessName);
            var slot = new TaskbarAppSlot
            {
                Key = matchedInstalled?.Id ?? $"proc:{first.ProcessName}",
                DisplayName = matchedInstalled?.Name ?? first.ProcessName,
                PinnedApp = null,
                Icon = matchedInstalled?.Icon ?? first.Icon
            };
            slot.RunningWindows.AddRange(group);
            slots.Add(slot);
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
                ? AppDiscovery.FindByProcessName(w.ProcessName)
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
        if (_startMenu is null) return;
        if (_startMenu.IsVisible && !focusSearch)
        {
            _startMenu.HideAnimated();
            return;
        }
        HideAllFlyouts(_startMenu);
        _startMenu.ShowAtMonitor(monitor, focusSearch);
    }

    private void ToggleQuickSettings(MonitorInfo monitor)
    {
        if (_quickSettings is null) return;
        if (_quickSettings.IsVisible)
        {
            _quickSettings.HideAnimated();
            return;
        }
        HideAllFlyouts(_quickSettings);
        _quickSettings.ShowAtMonitor(monitor);
    }

    private void ToggleCalendar(MonitorInfo monitor)
    {
        if (_calendarPanel is null) return;
        if (_calendarPanel.IsVisible)
        {
            _calendarPanel.HideAnimated();
            return;
        }
        HideAllFlyouts(_calendarPanel);
        _calendarPanel.ShowAtMonitor(monitor);
    }

    private void ToggleWidgets(MonitorInfo monitor)
    {
        if (_widgetsPanel is null) return;
        if (_widgetsPanel.IsVisible)
        {
            _widgetsPanel.HideAnimated();
            return;
        }
        HideAllFlyouts(_widgetsPanel);
        _widgetsPanel.ShowAtMonitor(monitor);
    }

    private void ToggleTaskSwitcher(MonitorInfo monitor)
    {
        if (_taskSwitcher is null) return;
        if (_taskSwitcher.IsVisible)
        {
            _taskSwitcher.HideAnimated();
            return;
        }
        HideAllFlyouts(_taskSwitcher);
        _taskSwitcher.ShowAtMonitor(monitor);
    }

    // --- Theme Controls ---

    private void ToggleDarkMode()
    {
        var next = Md3ThemeManager.CurrentMode == Md3ThemeMode.Light ? Md3ThemeMode.Dark : Md3ThemeMode.Light;
        bool isDark = next == Md3ThemeMode.Dark;

        SystemControlService.SetWindowsDarkMode(isDark);

        Settings.Current.ThemeMode = isDark ? "Dark" : "Light";
        Settings.Save();
        Md3ThemeManager.ApplyTheme(next, Md3ThemeManager.CurrentSource);
    }

    private void ToggleColorSource()
    {
        var next = Md3ThemeManager.CurrentSource == Md3ColorSource.DynamicWallpaper
            ? Md3ColorSource.FigmaPurplePreset
            : Md3ColorSource.DynamicWallpaper;
        SetColorSource(next, null);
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
        Md3ThemeManager.ApplyTheme(mode, Md3ThemeManager.CurrentSource);
    }

    private void SetColorSource(Md3ColorSource source, System.Windows.Media.Color? seedOverride)
    {
        Settings.Current.ColorSource = source == Md3ColorSource.FigmaPurplePreset ? "FigmaPurplePreset" : "DynamicWallpaper";
        Settings.Current.CustomSeedHex = seedOverride.HasValue ? HctColorEngine.ToHex(seedOverride.Value) : null;
        Settings.Save();
        Md3ThemeManager.ApplyTheme(Md3ThemeManager.CurrentMode, source, seedOverride);
    }

    // --- Companion Windows ---

    public void OpenMd3Explorer(string? path = null)
    {
        HideAllFlyouts();
        var win = new Md3ExplorerWindow(path);
        win.Show();
        win.Activate();
    }

    public void OpenSettingsWindow()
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
                },
                onShowOnAllMonitorsChanged: _ => RebuildMonitorBars(playEntrance: true),
                onOpenOnboarding: OpenOnboardingWindow,
                onRestoreDefaults: RestoreWindowsDefaultsAndExit,
                onExitApp: ExitCleanly
            );
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        else
        {
            _settingsWindow.RefreshUi();
            _settingsWindow.Activate();
        }
    }

    public void OpenOnboardingWindow()
    {
        HideAllFlyouts();
        if (_onboardingWindow is null || !_onboardingWindow.IsLoaded)
        {
            _onboardingWindow = new OnboardingWindow(Settings, (mode, source) =>
            {
                Settings.Current.ThemeMode = mode == Md3ThemeMode.Dark ? "Dark" : "Light";
                Settings.Current.ColorSource = source == Md3ColorSource.FigmaPurplePreset ? "FigmaPurplePreset" : "DynamicWallpaper";
                Settings.Save();
                Md3ThemeManager.ApplyTheme(mode, source);
            });
            _onboardingWindow.Closed += (_, _) => _onboardingWindow = null;
            _onboardingWindow.Show();
        }
        else
        {
            _onboardingWindow.Activate();
        }
    }

    private void InitializeSystemTrayIcon()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Theme Studio & Settings", null, (_, _) => Application.Current.Dispatcher.Invoke(OpenSettingsWindow));
        menu.Items.Add("Open MD3 File Manager", null, (_, _) => Application.Current.Dispatcher.Invoke(() => OpenMd3Explorer()));
        menu.Items.Add("Toggle Light / Dark Mode", null, (_, _) => Application.Current.Dispatcher.Invoke(ToggleDarkMode));
        menu.Items.Add("Toggle Dynamic / Figma Purple", null, (_, _) => Application.Current.Dispatcher.Invoke(ToggleColorSource));
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Restore Windows Defaults", null, (_, _) => Application.Current.Dispatcher.Invoke(RestoreWindowsDefaultsAndExit));
        menu.Items.Add("Exit Windows 11 MD3", null, (_, _) => Application.Current.Dispatcher.Invoke(ExitCleanly));

        _notifyIcon = new System.Windows.Forms.NotifyIcon
        {
            Text = "Windows 11 MD3 Desktop Companion",
            Icon = CreateTrayIcon(),
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => Application.Current.Dispatcher.Invoke(OpenSettingsWindow);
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

            // Verify flyouts open cleanly on primary and secondary monitor if present
            var targetMonitor = monitors.Count > 1 ? monitors[1] : primary;
            ToggleQuickSettings(targetMonitor);
            await Task.Delay(400);
            SaveVisualPng(_quickSettings!, System.IO.Path.Combine(outDir, "app_quicksettings_secondary_monitor.png"));
            _quickSettings!.Hide();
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
        NativeTaskbar.RestoreTaskbar();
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
