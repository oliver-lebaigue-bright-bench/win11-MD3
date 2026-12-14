using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Win11Md3.Services;
using Win11Md3.Theme;

namespace Win11Md3.Windows;

public partial class QuickSettingsWindow : Window
{
    private enum SubPageKind
    {
        None,
        WiFi,
        Bluetooth,
        Accessibility,
        AudioOutput
    }

    private readonly SystemControlService _systemControl;
    private readonly QuickSettingsSubmenuService _submenuService = new();
    private readonly Action _onToggleDarkMode;
    private readonly Action _onToggleColorSource;
    private readonly Action _onOpenThemeStudio;
    private bool _isSyncing;
    private string _lastEdge = "Bottom";
    private bool _wifiOn;
    private bool _bluetoothOn;
    private SubPageKind _activeSubPage = SubPageKind.None;

    public QuickSettingsWindow(
        SystemControlService systemControl,
        Action onToggleDarkMode,
        Action onToggleColorSource,
        Action onOpenThemeStudio)
    {
        _systemControl = systemControl;
        _onToggleDarkMode = onToggleDarkMode;
        _onToggleColorSource = onToggleColorSource;
        _onOpenThemeStudio = onOpenThemeStudio;

        InitializeComponent();
        SourceInitialized += (_, _) => WindowHelper.ConfigureAsFloatingShellBar(this, noActivate: false);
        Md3ThemeManager.ThemeChanged += (_, _) => Dispatcher.Invoke(RefreshThemeTiles);

        Md3Animations.AttachPlayfulHover(WifiTileContainer);
        Md3Animations.AttachPlayfulHover(BluetoothTileContainer);
        Md3Animations.AttachPlayfulHover(AirplaneTileButton);
        Md3Animations.AttachPlayfulHover(BatterySaverTileButton);
        Md3Animations.AttachPlayfulHover(DarkModeTileButton);
        Md3Animations.AttachPlayfulHover(AccessibilityTileContainer);
    }

    public void ShowAtMonitor(MonitorInfo monitor, Models.TaskbarLayoutSettings? layout = null)
    {
        ResetToMainViewImmediate();
        RefreshLiveState();
        UpdateLayout();

        bool isTop = layout?.Position == "Top";
        _lastEdge = layout?.Position ?? "Bottom";
        bool isVertical = layout?.IsVertical == true;
        bool traySwapped = layout?.SwapSidePills == true;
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
                int vy = traySwapped
                    ? monitor.PhysicalBounds.Top
                    : monitor.PhysicalBounds.Bottom - (int)Math.Round(pxH);
                return (vx, vy);
            }

            int x = traySwapped
                ? monitor.PhysicalBounds.Left
                : monitor.PhysicalBounds.Right - (int)Math.Round(pxW);
            int y = isTop
                ? monitor.PhysicalBounds.Top + (int)Math.Round(clearanceDip * s)
                : monitor.PhysicalBounds.Bottom - (int)Math.Round(pxH) - (int)Math.Round(clearanceDip * s);
            return (x, y);
        });
        Activate();
        RefreshBrightness();
        Md3Animations.AnimateFlyoutOpenDirectional(PanelRoot, _lastEdge);
        Md3Animations.AnimateStaggeredChildren(QuickTilesGrid, staggerMs: 22, offsetY: isTop ? -10 : 10);
    }

    public void HideAnimated()
    {
        Md3Animations.AnimateFlyoutCloseDirectional(this, PanelRoot, _lastEdge, ResetToMainViewImmediate);
    }

    public void OpenSubPageDirectForVerification(string kind)
    {
        switch (kind.ToLowerInvariant())
        {
            case "wifi": _ = OpenSubPageAsync(SubPageKind.WiFi); break;
            case "bluetooth": _ = OpenSubPageAsync(SubPageKind.Bluetooth); break;
            case "accessibility": _ = OpenSubPageAsync(SubPageKind.Accessibility); break;
            case "audio": _ = OpenSubPageAsync(SubPageKind.AudioOutput); break;
        }
    }

    private void ResetToMainViewImmediate()
    {
        _activeSubPage = SubPageKind.None;
        MainView.Visibility = Visibility.Visible;
        SubPageView.Visibility = Visibility.Collapsed;
    }

    public void RefreshLiveState()
    {
        _isSyncing = true;
        try
        {
            var wifiRadio = _systemControl.GetWifiRadio();
            var net = _systemControl.GetNetworkStatus();
            _wifiOn = wifiRadio.Available ? wifiRadio.State == WindowsRadioState.On : net.IsWifi;
            WifiTileLabel.Text = !_wifiOn
                ? "Wi-Fi Off"
                : (net.IsWifi && net.IsConnected ? net.Label : (net.IsConnected ? net.Label : "Wi-Fi"));
            WifiTileGlyph.Text = _wifiOn ? "\uE701" : "\uF384";
            ApplySplitTileActiveState(WifiTileContainer, WifiTileGlyph, WifiDivider, WifiChevron, _wifiOn);

            var btRadio = _systemControl.GetBluetoothRadio();
            _bluetoothOn = btRadio.Available && btRadio.State == WindowsRadioState.On;
            BluetoothTileLabel.Text = !btRadio.Available
                ? "Bluetooth"
                : (_bluetoothOn ? "Bluetooth" : "Off");
            ApplySplitTileActiveState(BluetoothTileContainer, BluetoothTileGlyph, BluetoothDivider, BluetoothChevron, _bluetoothOn);

            bool airplaneOn = _systemControl.IsAirplaneModeOn();
            ApplyTileActiveState(AirplaneTileButton, airplaneOn, usePrimaryFill: false);

            var power = _systemControl.GetPowerStatus();
            FooterBatteryIcon.Text = power.Glyph;
            FooterBatteryText.Text = power.DisplayText;
            ApplyTileActiveState(BatterySaverTileButton, power.IsBatterySaverOn, usePrimaryFill: false);

            var audio = _systemControl.GetMasterAudio();
            VolumeSlider.IsEnabled = audio.Supported;
            VolumeSlider.Value = audio.VolumePercent;
            VolumeIcon.Text = _systemControl.GetVolumeGlyph(audio.VolumePercent, audio.IsMuted);

            RefreshThemeTiles();
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void RefreshBrightness()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var bright = _systemControl.GetDisplayBrightness(hwnd);
        _isSyncing = true;
        try
        {
            if (bright.IsSupported)
            {
                BrightnessSlider.Visibility = Visibility.Visible;
                BrightnessFallbackButton.Visibility = Visibility.Collapsed;
                BrightnessSlider.Value = bright.Percent;
                BrightnessSlider.ToolTip = $"Screen Brightness: {bright.Percent}%";
            }
            else
            {
                BrightnessSlider.Visibility = Visibility.Collapsed;
                BrightnessFallbackButton.Visibility = Visibility.Visible;
                BrightnessFallbackButton.ToolTip = _systemControl.LastBrightnessError ?? "Display brightness unavailable";
            }
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void RefreshThemeTiles()
    {
        bool isDark = Md3ThemeManager.CurrentMode == Md3ThemeMode.Dark;
        ApplyTileActiveState(DarkModeTileButton, isDark, usePrimaryFill: isDark);

        bool isDynamic = Md3ThemeManager.CurrentSource == Md3ColorSource.DynamicWallpaper;
        string shortPreset = Md3ThemeManager.CurrentPreset.Name.Split(' ')[0];
        PaletteQuickLabel.Text = isDynamic ? "Dynamic" : shortPreset;
    }

    private static void ApplySplitTileActiveState(Border container, TextBlock icon, Border divider, TextBlock chevron, bool isActive)
    {
        string bgKey = isActive ? "Md3PrimaryContainer" : "Md3TileRestSurface";
        string borderKey = isActive ? "Md3PrimaryContainer" : "Md3TileRestBorder";
        string fgKey = isActive ? "Md3OnPrimaryContainer" : "Md3OnSurface";

        // M3 Expressive quick-tile shape morph: full Pill (23) when active, softer rounded-rect (14) when resting
        container.CornerRadius = new CornerRadius(isActive ? 23 : 14);
        container.SetResourceReference(Border.BackgroundProperty, bgKey);
        container.SetResourceReference(Border.BorderBrushProperty, borderKey);
        icon.SetResourceReference(TextBlock.ForegroundProperty, fgKey);
        divider.SetResourceReference(Border.BackgroundProperty, fgKey);
        chevron.SetResourceReference(TextBlock.ForegroundProperty, fgKey);
    }

    private static void ApplyTileActiveState(Button tile, bool isActive, bool usePrimaryFill)
    {
        if (isActive)
        {
            tile.SetResourceReference(BackgroundProperty, usePrimaryFill ? "Md3Primary" : "Md3PrimaryContainer");
            tile.SetResourceReference(ForegroundProperty, usePrimaryFill ? "Md3OnPrimary" : "Md3OnPrimaryContainer");
            tile.SetResourceReference(BorderBrushProperty, usePrimaryFill ? "Md3Primary" : "Md3PrimaryContainer");
        }
        else
        {
            tile.SetResourceReference(BackgroundProperty, "Md3TileRestSurface");
            tile.SetResourceReference(ForegroundProperty, "Md3OnSurface");
            tile.SetResourceReference(BorderBrushProperty, "Md3TileRestBorder");
        }

        // M3 Expressive quick-tile shape morph: full Pill (23) when active, rounded-rect (14) when resting
        tile.ApplyTemplate();
        if (tile.Template?.FindName("TileBorder", tile) is Border tileBorder)
        {
            tileBorder.CornerRadius = new CornerRadius(isActive ? 23 : 14);
        }
    }

    // --- Inline Sub-Page Navigation & Builders ---

    private async Task OpenSubPageAsync(SubPageKind kind)
    {
        _activeSubPage = kind;
        MainView.Visibility = Visibility.Collapsed;
        SubPageView.Visibility = Visibility.Visible;

        SubPageItemsPanel.Children.Clear();
        SubPageItemsPanel.Children.Add(new TextBlock
        {
            Text = "Loading...",
            Style = (Style)FindResource("Md3BodyMedium"),
            Margin = new Thickness(8, 12, 8, 12)
        });

        switch (kind)
        {
            case SubPageKind.WiFi:
                SubPageTitle.Text = "Wi-Fi";
                SubPageMoreSettingsText.Text = "More Wi-Fi settings";
                SubPageRadioSwitch.Visibility = Visibility.Visible;
                SubPageRadioSwitch.IsChecked = _wifiOn;
                SubPageRefreshButton.Visibility = Visibility.Visible;
                break;

            case SubPageKind.Bluetooth:
                SubPageTitle.Text = "Bluetooth";
                SubPageMoreSettingsText.Text = "More Bluetooth settings";
                SubPageRadioSwitch.Visibility = Visibility.Visible;
                SubPageRadioSwitch.IsChecked = _bluetoothOn;
                SubPageRefreshButton.Visibility = Visibility.Visible;
                break;

            case SubPageKind.Accessibility:
                SubPageTitle.Text = "Accessibility";
                SubPageMoreSettingsText.Text = "More accessibility settings";
                SubPageRadioSwitch.Visibility = Visibility.Collapsed;
                SubPageRefreshButton.Visibility = Visibility.Collapsed;
                break;

            case SubPageKind.AudioOutput:
                SubPageTitle.Text = "Select sound output";
                SubPageMoreSettingsText.Text = "More volume settings";
                SubPageRadioSwitch.Visibility = Visibility.Collapsed;
                SubPageRefreshButton.Visibility = Visibility.Visible;
                break;
        }

        Md3Animations.AnimateViewSlideIn(SubPageView, fromX: 34);
        await PopulateActiveSubPageAsync();
    }

    private async Task PopulateActiveSubPageAsync()
    {
        var kind = _activeSubPage;
        if (kind == SubPageKind.None) return;

        switch (kind)
        {
            case SubPageKind.WiFi:
            {
                if (!_wifiOn)
                {
                    RenderSubPageEmpty("Wi-Fi is turned off", "Flip the switch above to scan nearby networks.");
                    return;
                }

                // Step 1: Immediately show currently available networks from wlanapi.dll
                var initialNets = await Task.Run(() => _submenuService.GetWifiNetworks());
                if (_activeSubPage != SubPageKind.WiFi) return;
                RenderWifiList(initialNets, scanning: true);

                // Step 2: Trigger a real hardware WlanScan and refresh with all newly discovered nearby APs
                bool scanned = await Task.Run(() => _submenuService.TriggerWifiScan());
                if (scanned)
                {
                    await Task.Delay(2100);
                    if (_activeSubPage != SubPageKind.WiFi) return;
                    var freshNets = await Task.Run(() => _submenuService.GetWifiNetworks());
                    if (_activeSubPage != SubPageKind.WiFi) return;
                    RenderWifiList(freshNets, scanning: false);
                }
                else
                {
                    RenderWifiList(initialNets, scanning: false);
                }
                break;
            }

            case SubPageKind.Bluetooth:
            {
                if (!_bluetoothOn)
                {
                    RenderSubPageEmpty("Bluetooth is turned off", "Flip the switch above to see your paired devices.");
                    return;
                }
                var devices = await Task.Run(() => _submenuService.GetBluetoothDevices());
                if (_activeSubPage != SubPageKind.Bluetooth) return;
                SubPageItemsPanel.Children.Clear();
                if (devices.Count == 0)
                {
                    RenderSubPageEmpty("No paired Bluetooth devices", "Pair a new device in More Bluetooth settings.");
                    return;
                }
                foreach (var d in devices)
                {
                    SubPageItemsPanel.Children.Add(BuildBluetoothRow(d));
                }
                Md3Animations.AnimateStaggeredChildren(SubPageItemsPanel, staggerMs: 20, offsetY: 8, maxAnimated: 12);
                break;
            }

            case SubPageKind.Accessibility:
            {
                var tools = _submenuService.GetAccessibilityTools();
                SubPageItemsPanel.Children.Clear();
                foreach (var t in tools)
                {
                    SubPageItemsPanel.Children.Add(BuildAccessibilityRow(t));
                }
                Md3Animations.AnimateStaggeredChildren(SubPageItemsPanel, staggerMs: 18, offsetY: 8, maxAnimated: 12);
                break;
            }

            case SubPageKind.AudioOutput:
            {
                var outputs = await Task.Run(() => _submenuService.GetAudioOutputDevices());
                if (_activeSubPage != SubPageKind.AudioOutput) return;
                SubPageItemsPanel.Children.Clear();
                if (outputs.Count == 0)
                {
                    RenderSubPageEmpty("No active audio outputs", "Check your speaker or headset connection.");
                    return;
                }
                foreach (var dev in outputs)
                {
                    SubPageItemsPanel.Children.Add(BuildAudioOutputRow(dev));
                }
                Md3Animations.AnimateStaggeredChildren(SubPageItemsPanel, staggerMs: 20, offsetY: 8, maxAnimated: 12);
                break;
            }
        }
    }

    private void RenderWifiList(List<WifiNetworkItem> nets, bool scanning)
    {
        SubPageItemsPanel.Children.Clear();
        if (scanning)
        {
            SubPageItemsPanel.Children.Add(new TextBlock
            {
                Text = "Scanning for nearby networks...",
                Style = (Style)FindResource("Md3Caption"),
                Margin = new Thickness(6, 0, 6, 8)
            });
        }

        if (nets.Count == 0)
        {
            if (!scanning)
            {
                RenderSubPageEmpty("No Wi-Fi networks found", "Try refreshing or open More Wi-Fi settings.");
            }
            return;
        }

        foreach (var n in nets)
        {
            SubPageItemsPanel.Children.Add(BuildWifiRow(n));
        }

        if (!scanning)
        {
            Md3Animations.AnimateStaggeredChildren(SubPageItemsPanel, staggerMs: 18, offsetY: 8, maxAnimated: 14);
        }
    }

    private void RenderSubPageEmpty(string title, string subtitle)
    {
        SubPageItemsPanel.Children.Clear();
        var sp = new StackPanel { Margin = new Thickness(10, 22, 10, 22), HorizontalAlignment = HorizontalAlignment.Center };
        sp.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("Md3TitleSmall"), HorizontalAlignment = HorizontalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = subtitle, Style = (Style)FindResource("Md3Caption"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 0) });
        SubPageItemsPanel.Children.Add(sp);
    }

    private UIElement BuildWifiRow(WifiNetworkItem net)
    {
        string sub = net.IsConnected
            ? $"Connected, {(net.IsSecured ? "secured" : "open")} • {net.SignalPercent}%"
            : (net.HasSavedProfile ? $"Saved • {net.SignalPercent}%" : $"{(net.IsSecured ? "Secured" : "Open")} • {net.SignalPercent}%");

        string actionLabel = net.IsConnected ? "Disconnect" : (net.HasSavedProfile ? "Connect" : "Settings");

        return BuildSubPageCard(
            glyph: net.SignalGlyph,
            title: net.Ssid,
            subtitle: sub,
            isActive: net.IsConnected,
            actionButtonText: actionLabel,
            onClick: async () =>
            {
                if (net.IsConnected)
                {
                    await Task.Run(() => _submenuService.DisconnectWifi());
                    await Task.Delay(350);
                    RefreshLiveState();
                    await PopulateActiveSubPageAsync();
                }
                else if (net.HasSavedProfile)
                {
                    await Task.Run(() => _submenuService.ConnectWifiProfile(net.Ssid));
                    await Task.Delay(600);
                    RefreshLiveState();
                    await PopulateActiveSubPageAsync();
                }
                else
                {
                    HideAnimated();
                    SystemControlService.OpenWindowsSettings("ms-settings:network-wifi");
                }
            });
    }

    private UIElement BuildBluetoothRow(BluetoothDeviceItem dev)
    {
        return BuildSubPageCard(
            glyph: dev.Glyph,
            title: dev.Name,
            subtitle: dev.StatusText,
            isActive: dev.IsConnected,
            actionButtonText: dev.IsConnected ? "Connected" : "Manage",
            onClick: () =>
            {
                HideAnimated();
                SystemControlService.OpenWindowsSettings("ms-settings:bluetooth");
            });
    }

    private UIElement BuildAccessibilityRow(AccessibilityToolItem tool)
    {
        return BuildSubPageCard(
            glyph: tool.Glyph,
            title: tool.Title,
            subtitle: tool.Subtitle,
            isActive: tool.IsActive,
            actionButtonText: tool.IsActive ? "On" : null,
            onClick: async () =>
            {
                _submenuService.InvokeAccessibilityTool(tool.Key);
                await Task.Delay(350);
                await PopulateActiveSubPageAsync();
            });
    }

    private UIElement BuildAudioOutputRow(AudioOutputDeviceItem dev)
    {
        return BuildSubPageCard(
            glyph: dev.IsDefault ? "\uE995" : "\uE7F6",
            title: dev.Name,
            subtitle: dev.IsDefault ? "Default output device" : "Click to switch output",
            isActive: dev.IsDefault,
            actionButtonText: dev.IsDefault ? "Active" : null,
            onClick: async () =>
            {
                if (!dev.IsDefault)
                {
                    bool switched = await Task.Run(() => _submenuService.SetDefaultAudioOutputDevice(dev.Id));
                    if (!switched)
                    {
                        HideAnimated();
                        SystemControlService.OpenWindowsSettings("ms-settings:sound");
                        return;
                    }
                    await Task.Delay(200);
                    RefreshLiveState();
                    await PopulateActiveSubPageAsync();
                }
            });
    }

    private UIElement BuildSubPageCard(string glyph, string title, string subtitle, bool isActive, string? actionButtonText, Action onClick)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 0, 0, 6),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand
        };
        card.SetResourceReference(Border.BackgroundProperty, isActive ? "Md3PrimaryContainer" : "Md3TileRestSurface");
        card.SetResourceReference(Border.BorderBrushProperty, isActive ? "Md3PrimaryContainer" : "Md3TileRestBorder");

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new TextBlock
        {
            Text = glyph,
            FontFamily = (FontFamily)FindResource("Md3IconFontFamily"),
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Center
        };
        icon.SetResourceReference(TextBlock.ForegroundProperty, isActive ? "Md3OnPrimaryContainer" : "Md3OnSurface");
        Grid.SetColumn(icon, 0);
        grid.Children.Add(icon);

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0) };
        var titleTxt = new TextBlock
        {
            Text = title,
            FontFamily = (FontFamily)FindResource("Md3FontFamily"),
            FontSize = 12.5,
            FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        titleTxt.SetResourceReference(TextBlock.ForegroundProperty, isActive ? "Md3OnPrimaryContainer" : "Md3OnSurface");

        var subTxt = new TextBlock
        {
            Text = subtitle,
            FontFamily = (FontFamily)FindResource("Md3FontFamily"),
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Opacity = 0.82
        };
        subTxt.SetResourceReference(TextBlock.ForegroundProperty, isActive ? "Md3OnPrimaryContainer" : "Md3OnSurfaceVariant");

        textStack.Children.Add(titleTxt);
        textStack.Children.Add(subTxt);
        Grid.SetColumn(textStack, 1);
        grid.Children.Add(textStack);

        if (!string.IsNullOrWhiteSpace(actionButtonText))
        {
            var pill = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 4, 9, 4),
                VerticalAlignment = VerticalAlignment.Center
            };
            pill.SetResourceReference(Border.BackgroundProperty, isActive ? "Md3Primary" : "Md3SurfaceContainerHigh");
            var pillTxt = new TextBlock
            {
                Text = actionButtonText,
                FontSize = 11,
                FontWeight = FontWeights.Medium
            };
            pillTxt.SetResourceReference(TextBlock.ForegroundProperty, isActive ? "Md3OnPrimary" : "Md3OnSurface");
            pill.Child = pillTxt;
            Grid.SetColumn(pill, 2);
            grid.Children.Add(pill);
        }

        card.Child = grid;
        Md3Animations.AttachPlayfulHover(card, hoverScale: 1.02, pressScale: 0.97, hoverLiftY: -1);
        card.MouseLeftButtonUp += (_, _) => onClick();
        return card;
    }

    private void SubPageBack_Click(object sender, RoutedEventArgs e)
    {
        _activeSubPage = SubPageKind.None;
        SubPageView.Visibility = Visibility.Collapsed;
        MainView.Visibility = Visibility.Visible;
        RefreshLiveState();
        Md3Animations.AnimateViewSlideIn(MainView, fromX: -34);
    }

    private async void SubPageRadioSwitch_Click(object sender, RoutedEventArgs e)
    {
        bool targetOn = SubPageRadioSwitch.IsChecked == true;
        if (_activeSubPage == SubPageKind.WiFi)
        {
            await Task.Run(() => _systemControl.SetWifiRadio(targetOn));
            await Task.Delay(250);
            RefreshLiveState();
            await PopulateActiveSubPageAsync();
        }
        else if (_activeSubPage == SubPageKind.Bluetooth)
        {
            await Task.Run(() => _systemControl.SetBluetoothRadio(targetOn));
            await Task.Delay(250);
            RefreshLiveState();
            await PopulateActiveSubPageAsync();
        }
    }

    private async void SubPageRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe) Md3Animations.AnimatePopBounce(fe, 1.15);
        RefreshLiveState();
        await PopulateActiveSubPageAsync();
    }

    private void SubPageMoreSettings_Click(object sender, RoutedEventArgs e)
    {
        string uri = _activeSubPage switch
        {
            SubPageKind.WiFi => "ms-settings:network-wifi",
            SubPageKind.Bluetooth => "ms-settings:bluetooth",
            SubPageKind.Accessibility => "ms-settings:easeofaccess",
            SubPageKind.AudioOutput => "ms-settings:sound",
            _ => "ms-settings:"
        };
        HideAnimated();
        SystemControlService.OpenWindowsSettings(uri);
    }

    // --- Main Tile Click Handlers ---

    private async void WifiToggle_Click(object sender, RoutedEventArgs e)
    {
        Md3Animations.AnimatePopBounce(WifiTileContainer, 1.10);
        bool targetOn = !_wifiOn;
        bool ok = await Task.Run(() => _systemControl.SetWifiRadio(targetOn));
        if (!ok)
        {
            await OpenSubPageAsync(SubPageKind.WiFi);
            return;
        }
        await Task.Delay(200);
        RefreshLiveState();
    }

    private async void WifiSubmenu_Click(object sender, RoutedEventArgs e) => await OpenSubPageAsync(SubPageKind.WiFi);

    private async void BluetoothToggle_Click(object sender, RoutedEventArgs e)
    {
        Md3Animations.AnimatePopBounce(BluetoothTileContainer, 1.10);
        bool targetOn = !_bluetoothOn;
        bool ok = await Task.Run(() => _systemControl.SetBluetoothRadio(targetOn));
        if (!ok)
        {
            await OpenSubPageAsync(SubPageKind.Bluetooth);
            return;
        }
        await Task.Delay(200);
        RefreshLiveState();
    }

    private async void BluetoothSubmenu_Click(object sender, RoutedEventArgs e) => await OpenSubPageAsync(SubPageKind.Bluetooth);

    private void AirplaneTile_Click(object sender, RoutedEventArgs e)
    {
        Md3Animations.AnimatePopBounce(AirplaneTileButton, 1.08);
        HideAnimated();
        SystemControlService.OpenWindowsSettings("ms-settings:network-airplanemode");
    }

    private async void BatterySaverTile_Click(object sender, RoutedEventArgs e)
    {
        Md3Animations.AnimatePopBounce(BatterySaverTileButton, 1.10);
        await Task.Run(() => _systemControl.ToggleBatterySaver());
        await Task.Delay(180);
        RefreshLiveState();
    }

    private void DarkModeTile_Click(object sender, RoutedEventArgs e)
    {
        Md3Animations.AnimatePopBounce(DarkModeTileButton, 1.12);
        _onToggleDarkMode();
        RefreshThemeTiles();
    }

    private async void AccessibilitySubmenu_Click(object sender, RoutedEventArgs e) => await OpenSubPageAsync(SubPageKind.Accessibility);
    private async void AudioSubmenu_Click(object sender, RoutedEventArgs e) => await OpenSubPageAsync(SubPageKind.AudioOutput);

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSyncing) return;
        int pct = (int)Math.Round(e.NewValue);
        _systemControl.SetMasterVolume(pct);
        VolumeIcon.Text = _systemControl.GetVolumeGlyph(pct, false);
    }

    private void BrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSyncing) return;
        int pct = (int)Math.Round(e.NewValue);
        BrightnessSlider.ToolTip = $"Screen Brightness: {pct}%";
        var hwnd = new WindowInteropHelper(this).Handle;
        _ = _systemControl.SetDisplayBrightness(hwnd, pct);
    }

    private void MuteButton_Click(object sender, RoutedEventArgs e)
    {
        _systemControl.ToggleMute();
        RefreshLiveState();
    }

    private void DynamicColorChip_Click(object sender, RoutedEventArgs e)
    {
        Md3Animations.AnimatePopBounce(PaletteQuickChip, 1.12);
        _onToggleColorSource();
        RefreshThemeTiles();
    }

    private void BatterySettings_Click(object sender, RoutedEventArgs e) => SystemControlService.OpenWindowsSettings("ms-settings:powersleep");
    private void DisplaySettingsButton_Click(object sender, RoutedEventArgs e) => SystemControlService.OpenWindowsSettings("ms-settings:display");
    private void SettingsButton_Click(object sender, RoutedEventArgs e) => SystemControlService.OpenWindowsSettings("ms-settings:");

    private void ThemeStudioButton_Click(object sender, RoutedEventArgs e)
    {
        HideAnimated();
        _onOpenThemeStudio();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_activeSubPage != SubPageKind.None)
            {
                SubPageBack_Click(sender, e);
            }
            else
            {
                HideAnimated();
            }
        }
        else if (e.Key == Key.Back && _activeSubPage != SubPageKind.None)
        {
            SubPageBack_Click(sender, e);
        }
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (IsVisible) HideAnimated();
    }
}
