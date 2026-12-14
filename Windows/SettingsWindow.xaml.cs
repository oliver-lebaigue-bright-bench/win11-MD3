using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Win11Md3.Models;
using Win11Md3.Services;
using Win11Md3.Theme;

namespace Win11Md3.Windows;

public partial class SettingsWindow : Window
{
    private readonly SettingsService _settings;
    private readonly Action<string> _onSetThemeModeSetting;
    private readonly Action<Md3ColorSource, Color?, string?> _onSetColorSource;
    private readonly Action _onRescanWallpaper;
    private readonly Action<bool> _onHideNativeTaskbarChanged;
    private readonly Action<bool> _onShowOnAllMonitorsChanged;
    private readonly Action _onTaskbarLayoutChanged;
    private readonly Action _onOpenOnboarding;
    private readonly Action _onRestoreDefaults;
    private readonly Action _onExitApp;

    private string _activePage = "Appearance";
    private bool _isRefreshing;

    public SettingsWindow(
        SettingsService settings,
        Action<string> onSetThemeModeSetting,
        Action<Md3ColorSource, Color?, string?> onSetColorSource,
        Action onRescanWallpaper,
        Action<bool> onHideNativeTaskbarChanged,
        Action<bool> onShowOnAllMonitorsChanged,
        Action onTaskbarLayoutChanged,
        Action onOpenOnboarding,
        Action onRestoreDefaults,
        Action onExitApp,
        string initialPage = "Appearance")
    {
        _settings = settings;
        _onSetThemeModeSetting = onSetThemeModeSetting;
        _onSetColorSource = onSetColorSource;
        _onRescanWallpaper = onRescanWallpaper;
        _onHideNativeTaskbarChanged = onHideNativeTaskbarChanged;
        _onShowOnAllMonitorsChanged = onShowOnAllMonitorsChanged;
        _onTaskbarLayoutChanged = onTaskbarLayoutChanged;
        _onOpenOnboarding = onOpenOnboarding;
        _onRestoreDefaults = onRestoreDefaults;
        _onExitApp = onExitApp;

        InitializeComponent();
        SourceInitialized += (_, _) => Md3ThemeManager.ApplyWindowAttributes(this);
        Md3ThemeManager.ThemeChanged += OnThemeChanged;
        Closed += (_, _) => Md3ThemeManager.ThemeChanged -= OnThemeChanged;

        SelectPage(initialPage, animate: false);
        RefreshUi();
        Loaded += (_, _) =>
        {
            Panel activePanel = _activePage switch
            {
                "TaskbarLayout" => TaskbarLayoutPage,
                "Behavior" => BehaviorPage,
                _ => AppearancePage
            };
            Md3Animations.AnimateCardCascade(activePanel, staggerMs: 38, offsetY: 16);
        };
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(RefreshUi);
    }

    public void SelectPage(string page, bool animate = true)
    {
        string target = page is "TaskbarLayout" or "Behavior" ? page : "Appearance";
        bool pageChanged = target != _activePage;
        _activePage = target;

        AppearancePage.Visibility = _activePage == "Appearance" ? Visibility.Visible : Visibility.Collapsed;
        TaskbarLayoutPage.Visibility = _activePage == "TaskbarLayout" ? Visibility.Visible : Visibility.Collapsed;
        BehaviorPage.Visibility = _activePage == "Behavior" ? Visibility.Visible : Visibility.Collapsed;

        ApplyNavSelection(NavAppearanceBtn, _activePage == "Appearance");
        ApplyNavSelection(NavTaskbarLayoutBtn, _activePage == "TaskbarLayout");
        ApplyNavSelection(NavBehaviorBtn, _activePage == "Behavior");

        ContentScrollViewer.ScrollToTop();

        if (animate && IsLoaded && pageChanged)
        {
            Panel activePanel = _activePage switch
            {
                "TaskbarLayout" => TaskbarLayoutPage,
                "Behavior" => BehaviorPage,
                _ => AppearancePage
            };
            Md3Animations.AnimateCardCascade(activePanel, staggerMs: 34, offsetY: 14);
        }
    }

    private void ApplyNavSelection(Button button, bool selected)
    {
        if (selected)
        {
            button.SetResourceReference(Button.BackgroundProperty, "Md3SecondaryContainer");
            button.SetResourceReference(Button.ForegroundProperty, "Md3OnSecondaryContainer");
            button.FontWeight = FontWeights.SemiBold;
        }
        else
        {
            button.Background = Brushes.Transparent;
            button.SetResourceReference(Button.ForegroundProperty, "Md3OnSurface");
            button.FontWeight = FontWeights.Normal;
        }
    }

    public void RefreshUi()
    {
        _isRefreshing = true;
        try
        {
            RefreshAppearanceSection();
            RefreshTaskbarLayoutSection();
            RefreshBehaviorSection();
            RefreshConfigStatus();
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void RefreshAppearanceSection()
    {
        string modeSetting = _settings.Current.ThemeMode;
        LightBtn.Style = (Style)FindResource(modeSetting == "Light" ? "Md3TonalButton" : "Md3OutlinedButton");
        DarkBtn.Style = (Style)FindResource(modeSetting == "Dark" ? "Md3TonalButton" : "Md3OutlinedButton");
        SystemBtn.Style = (Style)FindResource(modeSetting == "System" ? "Md3TonalButton" : "Md3OutlinedButton");

        bool isDynamic = Md3ThemeManager.CurrentSource == Md3ColorSource.DynamicWallpaper;
        DynamicBtn.Style = (Style)FindResource(isDynamic ? "Md3TonalButton" : "Md3OutlinedButton");
        ManualSchemeBtn.Style = (Style)FindResource(!isDynamic ? "Md3TonalButton" : "Md3OutlinedButton");

        var wp = Md3ThemeManager.LastWallpaperResult;
        var thumb = WallpaperColorExtractor.LoadThumbnail(wp?.WallpaperPath, 260);
        WallpaperThumb.Source = thumb;
        PreviewWallpaperBg.Source = thumb;
        WallpaperPathText.Text = wp?.WallpaperPath ?? "No active wallpaper path reported";
        PaletteSummaryText.Text = isDynamic
            ? $"Active Dynamic Seed: {HctColorEngine.ToHex(Md3ThemeManager.CurrentSeedColor)} ({Md3ThemeManager.CurrentMode} mode)"
            : $"Manual Scheme: {Md3ThemeManager.CurrentPreset.Name} ({Md3ThemeManager.CurrentPreset.SeedHex}, {Md3ThemeManager.CurrentMode} mode)";

        ManualSchemeStatusText.Text = isDynamic
            ? $"{Md3ColorTokens.ManualPresets.Count} palettes available (Dynamic active)"
            : $"Active override: {Md3ThemeManager.CurrentPreset.Name}";

        CandidateSeedsPanel.Children.Clear();
        if (wp is not null && wp.CandidateSeeds.Count > 0)
        {
            CandidateSeedsPanel.Children.Add(new TextBlock
            {
                Text = "Wallpaper seeds:",
                Style = (Style)FindResource("Md3Caption"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            });

            foreach (var seed in wp.CandidateSeeds)
            {
                var c = seed;
                var swatch = new Button
                {
                    Width = 24,
                    Height = 24,
                    Margin = new Thickness(0, 0, 6, 0),
                    ToolTip = $"Use extracted seed {HctColorEngine.ToHex(c)}",
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                swatch.Template = CreateSwatchTemplate(c, c == Md3ThemeManager.CurrentSeedColor && isDynamic);
                Md3Animations.AttachPlayfulHover(swatch, hoverScale: 1.18, pressScale: 0.9, hoverLiftY: -1.5);
                swatch.Click += (_, _) =>
                {
                    Md3Animations.AnimatePopBounce(swatch, 1.24);
                    _onSetColorSource(Md3ColorSource.DynamicWallpaper, c, null);
                };
                CandidateSeedsPanel.Children.Add(swatch);
            }
        }

        RebuildManualSchemesGrid(!isDynamic);
    }

    private void RebuildManualSchemesGrid(bool manualModeActive)
    {
        ManualSchemesGrid.Children.Clear();

        Md3ShapeKind[] presetShapes =
        [
            Md3ShapeKind.Cookie7,
            Md3ShapeKind.Clover4Leaf,
            Md3ShapeKind.Sunny,
            Md3ShapeKind.Cookie9,
            Md3ShapeKind.Flower,
            Md3ShapeKind.Gem,
            Md3ShapeKind.Squircle,
            Md3ShapeKind.Cookie6,
            Md3ShapeKind.SoftBurst,
            Md3ShapeKind.Cookie4,
            Md3ShapeKind.Clover8Leaf,
            Md3ShapeKind.VerySunny
        ];

        for (int i = 0; i < Md3ColorTokens.ManualPresets.Count; i++)
        {
            var p = Md3ColorTokens.ManualPresets[i];
            var shapeKind = presetShapes[i % presetShapes.Length];
            bool selected = manualModeActive &&
                            string.Equals(Md3ThemeManager.CurrentPresetId, p.Id, StringComparison.OrdinalIgnoreCase);

            var card = new Border
            {
                // M3 Expressive selected-card shape morph (pill-soft 22 when active, 14 when resting)
                CornerRadius = new CornerRadius(selected ? 22 : 14),
                BorderThickness = new Thickness(selected ? 2 : 1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 8, 8),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            card.SetResourceReference(Border.BackgroundProperty, selected ? "Md3SurfaceContainerHighest" : "Md3SurfaceContainerHigh");
            card.SetResourceReference(Border.BorderBrushProperty, selected ? "Md3Primary" : "Md3OutlineVariant");

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // 3-tone Material You M3 Expressive clipped shape swatch
            var swatchHost = new Controls.Md3ShapeBadge
            {
                Width = 34,
                Height = 34,
                ShapeKind = shapeKind,
                ClipContent = true,
                HoverRotateDegrees = 22,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var swatchGrid = new Grid();
            swatchGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            swatchGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            swatchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            swatchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var topHalf = new Border { Background = Md3ColorTokens.BrushFromHex(p.SeedHex) };
            Grid.SetRow(topHalf, 0);
            Grid.SetColumnSpan(topHalf, 2);
            var botLeft = new Border { Background = Md3ColorTokens.BrushFromHex(p.PreviewContainerHex) };
            Grid.SetRow(botLeft, 1);
            Grid.SetColumn(botLeft, 0);
            var botRight = new Border { Background = Md3ColorTokens.BrushFromHex(p.PreviewAccentHex) };
            Grid.SetRow(botRight, 1);
            Grid.SetColumn(botRight, 1);
            swatchGrid.Children.Add(topHalf);
            swatchGrid.Children.Add(botLeft);
            swatchGrid.Children.Add(botRight);
            swatchHost.Content = swatchGrid;
            Grid.SetColumn(swatchHost, 0);
            row.Children.Add(swatchHost);

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            textStack.Children.Add(new TextBlock
            {
                Text = p.Name,
                Style = (Style)FindResource("Md3BodySmall"),
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Medium,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            textStack.Children.Add(new TextBlock
            {
                Text = p.SeedHex,
                Style = (Style)FindResource("Md3Caption"),
                FontSize = 10.5
            });
            Grid.SetColumn(textStack, 1);
            row.Children.Add(textStack);

            if (selected)
            {
                var check = new TextBlock
                {
                    Text = "\uE73E",
                    FontFamily = (FontFamily)FindResource("Md3IconFontFamily"),
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 0, 0)
                };
                check.SetResourceReference(TextBlock.ForegroundProperty, "Md3Primary");
                Grid.SetColumn(check, 2);
                row.Children.Add(check);
            }

            card.Child = row;
            Md3Animations.AttachPlayfulHover(card, hoverScale: 1.03, pressScale: 0.96, hoverLiftY: -1.5);
            card.MouseLeftButtonUp += (_, _) =>
            {
                Md3Animations.AnimatePopBounce(card, 1.06);
                _onSetColorSource(Md3ColorSource.ManualPreset, null, p.Id);
            };
            ManualSchemesGrid.Children.Add(card);
        }
    }

    private void RefreshTaskbarLayoutSection()
    {
        var layout = _settings.Current.TaskbarLayout;
        layout.Normalize();

        PosBottomBtn.Style = (Style)FindResource(layout.Position == "Bottom" ? "Md3TonalButton" : "Md3OutlinedButton");
        PosTopBtn.Style = (Style)FindResource(layout.Position == "Top" ? "Md3TonalButton" : "Md3OutlinedButton");
        PosLeftBtn.Style = (Style)FindResource(layout.Position == "Left" ? "Md3TonalButton" : "Md3OutlinedButton");
        PosRightBtn.Style = (Style)FindResource(layout.Position == "Right" ? "Md3TonalButton" : "Md3OutlinedButton");

        AlignLeftBtn.Content = layout.IsVertical ? "Top" : "Left";
        AlignRightBtn.Content = layout.IsVertical ? "Bottom" : "Right";
        AlignLeftBtn.Style = (Style)FindResource(layout.DockAlignment == "Left" ? "Md3TonalButton" : "Md3OutlinedButton");
        AlignCenterBtn.Style = (Style)FindResource(layout.DockAlignment == "Center" ? "Md3TonalButton" : "Md3OutlinedButton");
        AlignRightBtn.Style = (Style)FindResource(layout.DockAlignment == "Right" ? "Md3TonalButton" : "Md3OutlinedButton");

        CornerPillBtn.Style = (Style)FindResource(layout.CornerStyle == "Pill" ? "Md3TonalButton" : "Md3OutlinedButton");
        CornerRoundedBtn.Style = (Style)FindResource(layout.CornerStyle == "Rounded" ? "Md3TonalButton" : "Md3OutlinedButton");
        CornerSharpBtn.Style = (Style)FindResource(layout.CornerStyle == "Sharp" ? "Md3TonalButton" : "Md3OutlinedButton");

        SidesStandardBtn.Content = layout.IsVertical ? "Weather Top • Tray Bottom" : "Weather Left • Tray Right";
        SidesSwappedBtn.Content = layout.IsVertical ? "Tray Top • Weather Bottom" : "Tray Left • Weather Right";
        SidesStandardBtn.Style = (Style)FindResource(!layout.SwapSidePills ? "Md3TonalButton" : "Md3OutlinedButton");
        SidesSwappedBtn.Style = (Style)FindResource(layout.SwapSidePills ? "Md3TonalButton" : "Md3OutlinedButton");

        PillHeightSlider.Value = layout.PillHeight;
        PillHeightValueText.Text = $"{layout.PillHeight:0} px";
        EdgeMarginSlider.Value = layout.EdgeMargin;
        EdgeMarginValueText.Text = $"{layout.EdgeMargin:0} px";
        SideMarginSlider.Value = layout.SideMargin;
        SideMarginValueText.Text = $"{layout.SideMargin:0} px";
        IconSpacingSlider.Value = layout.IconSpacing;
        IconSpacingValueText.Text = $"{layout.IconSpacing:0} px";

        ShowWeatherPillCheck.IsChecked = layout.ShowWeatherPill;
        ShowDockPillCheck.IsChecked = layout.ShowDockPill;
        ShowTrayPillCheck.IsChecked = layout.ShowTrayPill;
        ReserveWorkAreaCheck.IsChecked = layout.ReserveWorkArea;

        EnableStartMenuCheck.IsChecked = layout.EnableStartMenuPanel;
        EnableQuickSettingsCheck.IsChecked = layout.EnableQuickSettingsPanel;
        EnableCalendarCheck.IsChecked = layout.EnableCalendarPanel;
        EnableWidgetsCheck.IsChecked = layout.EnableWidgetsPanel;
        EnableTaskSwitcherCheck.IsChecked = layout.EnableTaskSwitcherPanel;

        ShowStartBtnCheck.IsChecked = layout.ShowStartButton;
        ShowSearchBtnCheck.IsChecked = layout.ShowSearchButton;
        ShowTaskViewBtnCheck.IsChecked = layout.ShowTaskViewButton;
        ShowExplorerBtnCheck.IsChecked = layout.ShowExplorerButton;
        ShowPinnedAppsCheck.IsChecked = layout.ShowPinnedApps;
        ShowRunningUnpinnedCheck.IsChecked = layout.ShowRunningUnpinnedApps;
        ShowOverflowBtnCheck.IsChecked = layout.ShowOverflowButton;
        ShowSystemIconsCheck.IsChecked = layout.ShowSystemIcons;
        ShowClockBtnCheck.IsChecked = layout.ShowClockButton;
        ShowDateCheck.IsChecked = layout.ShowDate;
        Use24HourClockCheck.IsChecked = layout.Use24HourClock;
        ShowClockSecondsCheck.IsChecked = layout.ShowClockSeconds;

        RebuildDockOrderChips(layout);
        UpdateLivePreview(layout);
    }

    private void RebuildDockOrderChips(TaskbarLayoutSettings layout)
    {
        DockOrderPanel.Children.Clear();
        int count = layout.DockSectionOrder.Count;

        for (int i = 0; i < count; i++)
        {
            int index = i;
            string key = layout.DockSectionOrder[i];
            (string glyph, string label, bool isEnabled) = key switch
            {
                "Start" => ("\uE80F", "Start", layout.ShowStartButton),
                "Search" => ("\uE721", "Search", layout.ShowSearchButton),
                "TaskView" => ("\uE7C4", "Task View", layout.ShowTaskViewButton),
                "Explorer" => ("\uE8B7", "Files", layout.ShowExplorerButton),
                _ => ("\uE71D", "Apps", layout.ShowPinnedApps || layout.ShowRunningUnpinnedApps)
            };

            var chip = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 6, 8, 6),
                Margin = new Thickness(0, 0, 8, 8),
                Opacity = isEnabled ? 1.0 : 0.48
            };
            chip.SetResourceReference(Border.BackgroundProperty, "Md3SurfaceContainerHigh");
            chip.SetResourceReference(Border.BorderBrushProperty, "Md3OutlineVariant");

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var icon = new TextBlock
            {
                Text = glyph,
                FontFamily = (FontFamily)FindResource("Md3IconFontFamily"),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            icon.SetResourceReference(TextBlock.ForegroundProperty, "Md3Primary");
            row.Children.Add(icon);

            var title = new TextBlock
            {
                Text = label,
                Style = (Style)FindResource("Md3BodySmall"),
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            row.Children.Add(title);

            var leftBtn = new Button
            {
                Style = (Style)FindResource("Md3IconButton"),
                Width = 24,
                Height = 24,
                IsEnabled = index > 0,
                ToolTip = $"Move {label} left",
                Content = new TextBlock
                {
                    Text = "\uE76B",
                    FontFamily = (FontFamily)FindResource("Md3IconFontFamily"),
                    FontSize = 10
                }
            };
            leftBtn.Click += (_, _) => MoveDockSection(index, -1);
            row.Children.Add(leftBtn);

            var rightBtn = new Button
            {
                Style = (Style)FindResource("Md3IconButton"),
                Width = 24,
                Height = 24,
                IsEnabled = index < count - 1,
                ToolTip = $"Move {label} right",
                Content = new TextBlock
                {
                    Text = "\uE76C",
                    FontFamily = (FontFamily)FindResource("Md3IconFontFamily"),
                    FontSize = 10
                }
            };
            rightBtn.Click += (_, _) => MoveDockSection(index, +1);
            row.Children.Add(rightBtn);

            chip.Child = row;
            DockOrderPanel.Children.Add(chip);
        }
    }

    private void UpdateLivePreview(TaskbarLayoutSettings layout)
    {
        string alignLabel = layout.IsVertical
            ? (layout.DockAlignment == "Left" ? "Top" : layout.DockAlignment == "Right" ? "Bottom" : "Center")
            : layout.DockAlignment;
        PreviewSummaryText.Text = $"{layout.Position} • {alignLabel} • {layout.CornerStyle} • {layout.GetEffectiveThickness():0}px";

        PreviewTaskbarRow.Visibility = layout.IsVertical ? Visibility.Collapsed : Visibility.Visible;
        PreviewVerticalCol.Visibility = layout.IsVertical ? Visibility.Visible : Visibility.Collapsed;

        double scaledEdge = Math.Round(layout.EdgeMargin * 0.65);
        double scaledSide = Math.Round(layout.SideMargin * 0.65);
        double scaledGap = Math.Max(1, Math.Round(layout.IconSpacing * 0.6));
        var now = DateTime.Now;

        if (layout.IsVertical)
        {
            double scaledW = Math.Round(layout.GetVerticalThickness() * 0.62);
            double scaledRad = layout.CornerStyle switch
            {
                "Sharp" => 4,
                "Rounded" => 8,
                _ => scaledW / 2.0
            };

            PreviewVerticalCol.HorizontalAlignment = layout.Position == "Right" ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            PreviewVerticalCol.Margin = new Thickness(scaledEdge, scaledSide, scaledEdge, scaledSide);

            PreviewVertWeatherPill.Visibility = layout.ShowWeatherPill ? Visibility.Visible : Visibility.Collapsed;
            PreviewVertWeatherPill.Width = scaledW;
            PreviewVertWeatherPill.CornerRadius = new CornerRadius(scaledRad);
            PreviewVertWeatherPill.VerticalAlignment = layout.SwapSidePills ? VerticalAlignment.Bottom : VerticalAlignment.Top;

            PreviewVertTrayPill.Visibility = layout.ShowTrayPill ? Visibility.Visible : Visibility.Collapsed;
            PreviewVertTrayPill.Width = scaledW;
            PreviewVertTrayPill.CornerRadius = new CornerRadius(scaledRad);
            PreviewVertTrayPill.VerticalAlignment = layout.SwapSidePills ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            PreviewVertTrayIcon.Visibility = layout.ShowSystemIcons ? Visibility.Visible : Visibility.Collapsed;
            PreviewVertClockText.Visibility = layout.ShowClockButton ? Visibility.Visible : Visibility.Collapsed;
            PreviewVertClockText.Text = layout.Use24HourClock ? now.ToString("HH:mm") : now.ToString("h:mm");

            PreviewVertDockPill.Visibility = layout.ShowDockPill ? Visibility.Visible : Visibility.Collapsed;
            PreviewVertDockPill.Width = scaledW;
            PreviewVertDockPill.CornerRadius = new CornerRadius(scaledRad);

            bool topOccupied = layout.SwapSidePills ? layout.ShowTrayPill : layout.ShowWeatherPill;
            bool bottomOccupied = layout.SwapSidePills ? layout.ShowWeatherPill : layout.ShowTrayPill;
            PreviewVertDockPill.VerticalAlignment = layout.DockAlignment switch
            {
                "Left" => VerticalAlignment.Top,
                "Right" => VerticalAlignment.Bottom,
                _ => VerticalAlignment.Center
            };
            PreviewVertDockPill.Margin = layout.DockAlignment switch
            {
                "Left" => new Thickness(0, topOccupied ? 32 : 0, 0, 0),
                "Right" => new Thickness(0, 0, 0, bottomOccupied ? 32 : 0),
                _ => new Thickness(0)
            };

            PreviewVertDockItemsPanel.Children.Clear();
            double vIconSize = Math.Max(9, Math.Min(12, scaledW - 14));
            double vGap = Math.Max(1, Math.Round(layout.IconSpacing * 0.25));
            bool vAnyBefore = false;
            foreach (var section in layout.DockSectionOrder)
            {
                if (section == "Start" && !layout.ShowStartButton) continue;
                if (section == "Search" && !layout.ShowSearchButton) continue;
                if (section == "TaskView" && !layout.ShowTaskViewButton) continue;
                if (section == "Explorer" && !layout.ShowExplorerButton) continue;
                if (section == "Apps" && !layout.ShowPinnedApps && !layout.ShowRunningUnpinnedApps) continue;

                if (section == "Apps")
                {
                    for (int a = 0; a < 2; a++)
                    {
                        var appBadge = new Border
                        {
                            Width = vIconSize - 1,
                            Height = vIconSize - 1,
                            CornerRadius = new CornerRadius(3),
                            Margin = new Thickness(0, vAnyBefore ? vGap : 0, 0, 0),
                            Opacity = a == 0 ? 1.0 : 0.72
                        };
                        appBadge.SetResourceReference(Border.BackgroundProperty, a == 0 ? "Md3SecondaryContainer" : "Md3SurfaceContainerHighest");
                        PreviewVertDockItemsPanel.Children.Add(appBadge);
                        vAnyBefore = true;
                    }
                    continue;
                }

                var vItem = new Border
                {
                    Width = vIconSize,
                    Height = vIconSize,
                    CornerRadius = new CornerRadius(section == "Start" ? vIconSize / 2.0 : 4),
                    Margin = new Thickness(0, vAnyBefore ? vGap : 0, 0, 0)
                };
                if (section == "Start")
                {
                    vItem.SetResourceReference(Border.BackgroundProperty, "Md3PrimaryContainer");
                    var mark = new Border { Width = 5, Height = 5, CornerRadius = new CornerRadius(1.5) };
                    mark.SetResourceReference(Border.BackgroundProperty, "Md3Primary");
                    vItem.Child = mark;
                }
                else if (section == "Explorer")
                {
                    vItem.Background = Brushes.Transparent;
                    vItem.Child = new Border { Width = 9, Height = 7, CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xC9, 0x4D)) };
                }
                else
                {
                    vItem.Background = Brushes.Transparent;
                    var glyph = new TextBlock
                    {
                        Text = section == "Search" ? "\uE721" : "\uE7C4",
                        FontFamily = (FontFamily)FindResource("Md3IconFontFamily"),
                        FontSize = 8,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    glyph.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSurface");
                    vItem.Child = glyph;
                }
                PreviewVertDockItemsPanel.Children.Add(vItem);
                vAnyBefore = true;
            }
            return;
        }

        double scaledHeight = Math.Round(layout.PillHeight * 0.72);
        double scaledRadius = layout.CornerStyle switch
        {
            "Sharp" => 4,
            "Rounded" => 9,
            _ => scaledHeight / 2.0
        };

        PreviewTaskbarRow.VerticalAlignment = layout.Position == "Top" ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        PreviewTaskbarRow.Margin = new Thickness(scaledSide, scaledEdge, scaledSide, scaledEdge);

        PreviewWeatherPill.Visibility = layout.ShowWeatherPill ? Visibility.Visible : Visibility.Collapsed;
        PreviewWeatherPill.Height = scaledHeight;
        PreviewWeatherPill.CornerRadius = new CornerRadius(scaledRadius);
        PreviewWeatherPill.HorizontalAlignment = layout.SwapSidePills ? HorizontalAlignment.Right : HorizontalAlignment.Left;

        PreviewTrayPill.Visibility = layout.ShowTrayPill ? Visibility.Visible : Visibility.Collapsed;
        PreviewTrayPill.Height = scaledHeight;
        PreviewTrayPill.CornerRadius = new CornerRadius(scaledRadius);
        PreviewTrayPill.HorizontalAlignment = layout.SwapSidePills ? HorizontalAlignment.Left : HorizontalAlignment.Right;

        PreviewTrayIcons.Visibility = layout.ShowSystemIcons ? Visibility.Visible : Visibility.Collapsed;
        PreviewClockText.Visibility = layout.ShowClockButton ? Visibility.Visible : Visibility.Collapsed;
        PreviewDateText.Visibility = (layout.ShowClockButton && layout.ShowDate) ? Visibility.Visible : Visibility.Collapsed;
        PreviewClockText.Text = (layout.Use24HourClock, layout.ShowClockSeconds) switch
        {
            (true, true) => now.ToString("HH:mm:ss"),
            (true, false) => now.ToString("HH:mm"),
            (false, true) => now.ToString("h:mm:ss tt"),
            _ => now.ToString("h:mm tt")
        };

        PreviewDockPill.Visibility = layout.ShowDockPill ? Visibility.Visible : Visibility.Collapsed;
        PreviewDockPill.Height = scaledHeight;
        PreviewDockPill.CornerRadius = new CornerRadius(scaledRadius);

        bool leftOccupied = layout.SwapSidePills ? layout.ShowTrayPill : layout.ShowWeatherPill;
        bool rightOccupied = layout.SwapSidePills ? layout.ShowWeatherPill : layout.ShowTrayPill;
        PreviewDockPill.HorizontalAlignment = layout.DockAlignment switch
        {
            "Left" => HorizontalAlignment.Left,
            "Right" => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Center
        };
        PreviewDockPill.Margin = layout.DockAlignment switch
        {
            "Left" => new Thickness(leftOccupied ? 116 : 0, 0, 0, 0),
            "Right" => new Thickness(0, 0, rightOccupied ? 132 : 0, 0),
            _ => new Thickness(0)
        };

        // Rebuild mini dock icons in exact configured order
        PreviewDockItemsPanel.Children.Clear();
        double iconSize = Math.Max(18, scaledHeight - 6);
        bool anyBefore = false;
        foreach (var section in layout.DockSectionOrder)
        {
            if (section == "Start" && !layout.ShowStartButton) continue;
            if (section == "Search" && !layout.ShowSearchButton) continue;
            if (section == "TaskView" && !layout.ShowTaskViewButton) continue;
            if (section == "Explorer" && !layout.ShowExplorerButton) continue;
            if (section == "Apps" && !layout.ShowPinnedApps && !layout.ShowRunningUnpinnedApps) continue;

            if (section == "Apps")
            {
                for (int a = 0; a < 3; a++)
                {
                    var appBadge = new Border
                    {
                        Width = iconSize - 2,
                        Height = iconSize - 2,
                        CornerRadius = new CornerRadius(5),
                        Margin = new Thickness(anyBefore ? scaledGap : 0, 0, 0, 0),
                        Opacity = a == 0 ? 1.0 : 0.72
                    };
                    appBadge.SetResourceReference(Border.BackgroundProperty, a == 0 ? "Md3SecondaryContainer" : "Md3SurfaceContainerHighest");
                    PreviewDockItemsPanel.Children.Add(appBadge);
                    anyBefore = true;
                }
                continue;
            }

            var item = new Border
            {
                Width = iconSize,
                Height = iconSize,
                CornerRadius = new CornerRadius(section == "Start" ? Math.Min(scaledRadius, iconSize / 2.0) : 6),
                Margin = new Thickness(anyBefore ? scaledGap : 0, 0, 0, 0)
            };

            if (section == "Start")
            {
                item.SetResourceReference(Border.BackgroundProperty, "Md3PrimaryContainer");
                var mark = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2) };
                mark.SetResourceReference(Border.BackgroundProperty, "Md3Primary");
                item.Child = mark;
            }
            else if (section == "Explorer")
            {
                item.Background = Brushes.Transparent;
                item.Child = new Border { Width = 12, Height = 9, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xC9, 0x4D)) };
            }
            else
            {
                item.Background = Brushes.Transparent;
                var glyph = new TextBlock
                {
                    Text = section == "Search" ? "\uE721" : "\uE7C4",
                    FontFamily = (FontFamily)FindResource("Md3IconFontFamily"),
                    FontSize = 10,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                glyph.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSurface");
                item.Child = glyph;
            }

            PreviewDockItemsPanel.Children.Add(item);
            anyBefore = true;
        }
    }

    private void RefreshBehaviorSection()
    {
        int displayCount = WindowHelper.GetAllMonitors().Count;
        ShowOnAllMonitorsCheck.Content = $"Show floating taskbar on all connected displays ({displayCount} detected)";
        ShowOnAllMonitorsCheck.IsChecked = _settings.Current.ShowOnAllMonitors;
        HideNativeTaskbarCheck.IsChecked = _settings.Current.HideNativeTaskbar;
        AutoHideFullscreenCheck.IsChecked = _settings.Current.AutoHideOnFullscreen;
        ReducedMotionCheck.IsChecked = _settings.Current.ReducedMotion;
        LaunchAtSignInCheck.IsChecked = _settings.Current.LaunchAtSignIn;
    }

    private void RefreshConfigStatus()
    {
        SidebarVersionText.Text = AppVersionInfo.DisplayVersion;
        AboutVersionBadgeText.Text = AppVersionInfo.DisplayVersion;
        AboutVersionLineText.Text = _settings.PreviousAppVersion is { Length: > 0 } prev
            ? $"{AppVersionInfo.FullVersionLine} • Upgraded from v{prev}"
            : AppVersionInfo.FullVersionLine;
        AboutRuntimeText.Text = $"{AppVersionInfo.RuntimeSummary} • Config: {_settings.SettingsFilePath}";

        ConfigPathText.Text = _settings.SettingsFilePath;
        if (_settings.LastSavedUtc is DateTime savedUtc)
        {
            string localTime = savedUtc.ToLocalTime().ToString("h:mm:ss tt");
            SidebarConfigStatusText.Text = $"Saved at {localTime}";
            ConfigSavedDetailText.Text = $"Last saved at {localTime} with automatic backup — preserved across sessions and app updates.";
        }
        else
        {
            SidebarConfigStatusText.Text = "Saved in LocalAppData";
            ConfigSavedDetailText.Text = "Saved automatically with atomic backup — preserved across sessions and app updates.";
        }
    }

    private void CommitTaskbarLayoutChange(bool pulsePreview = true)
    {
        _settings.Save();
        _onTaskbarLayoutChanged();
        RefreshUi();
        if (pulsePreview)
        {
            Md3Animations.AnimateLayoutPulse(PreviewViewport);
        }
    }

    private void MoveDockSection(int index, int delta)
    {
        var order = _settings.Current.TaskbarLayout.DockSectionOrder;
        int target = index + delta;
        if (index < 0 || index >= order.Count || target < 0 || target >= order.Count) return;
        (order[index], order[target]) = (order[target], order[index]);
        CommitTaskbarLayoutChange(pulsePreview: true);
        if (target >= 0 && target < DockOrderPanel.Children.Count && DockOrderPanel.Children[target] is FrameworkElement movedChip)
        {
            Md3Animations.AnimatePopBounce(movedChip, 1.08);
        }
    }

    private static ControlTemplate CreateSwatchTemplate(Color color, bool selected)
    {
        var path = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
        path.SetValue(System.Windows.Shapes.Path.DataProperty, Md3Shapes.GetUnitGeometry(Md3ShapeKind.Cookie6));
        path.SetValue(System.Windows.Shapes.Path.StretchProperty, Stretch.Uniform);
        path.SetValue(System.Windows.Shapes.Shape.FillProperty, new SolidColorBrush(color));
        path.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, selected ? 2.2 : 0.8);
        path.SetValue(System.Windows.Shapes.Shape.StrokeProperty, selected ? Brushes.White : new SolidColorBrush(Color.FromArgb(80, 0, 0, 0)));
        return new ControlTemplate(typeof(Button)) { VisualTree = path };
    }

    // --- Navigation Handlers ---
    private void NavAppearance_Click(object sender, RoutedEventArgs e) => SelectPage("Appearance");
    private void NavTaskbarLayout_Click(object sender, RoutedEventArgs e) => SelectPage("TaskbarLayout");
    private void NavBehavior_Click(object sender, RoutedEventArgs e) => SelectPage("Behavior");

    // --- Appearance Handlers ---
    private void LightBtn_Click(object sender, RoutedEventArgs e) => _onSetThemeModeSetting("Light");
    private void DarkBtn_Click(object sender, RoutedEventArgs e) => _onSetThemeModeSetting("Dark");
    private void SystemBtn_Click(object sender, RoutedEventArgs e) => _onSetThemeModeSetting("System");
    private void DynamicBtn_Click(object sender, RoutedEventArgs e) => _onSetColorSource(Md3ColorSource.DynamicWallpaper, null, null);
    private void ManualSchemeBtn_Click(object sender, RoutedEventArgs e) => _onSetColorSource(Md3ColorSource.ManualPreset, null, _settings.Current.ManualPresetId);
    private void RescanWallpaper_Click(object sender, RoutedEventArgs e) => _onRescanWallpaper();

    // --- Taskbar Layout Handlers ---
    private void PosBottom_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.TaskbarLayout.Position = "Bottom";
        CommitTaskbarLayoutChange();
    }

    private void PosTop_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.TaskbarLayout.Position = "Top";
        CommitTaskbarLayoutChange();
    }

    private void PosLeft_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.TaskbarLayout.Position = "Left";
        CommitTaskbarLayoutChange();
    }

    private void PosRight_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.TaskbarLayout.Position = "Right";
        CommitTaskbarLayoutChange();
    }

    private void AlignLeft_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.TaskbarLayout.DockAlignment = "Left";
        CommitTaskbarLayoutChange();
    }

    private void AlignCenter_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.TaskbarLayout.DockAlignment = "Center";
        CommitTaskbarLayoutChange();
    }

    private void AlignRight_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.TaskbarLayout.DockAlignment = "Right";
        CommitTaskbarLayoutChange();
    }

    private void CornerPill_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.TaskbarLayout.CornerStyle = "Pill";
        CommitTaskbarLayoutChange();
    }

    private void CornerRounded_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.TaskbarLayout.CornerStyle = "Rounded";
        CommitTaskbarLayoutChange();
    }

    private void CornerSharp_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.TaskbarLayout.CornerStyle = "Sharp";
        CommitTaskbarLayoutChange();
    }

    private void SidesStandard_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.TaskbarLayout.SwapSidePills = false;
        CommitTaskbarLayoutChange();
    }

    private void SidesSwapped_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.TaskbarLayout.SwapSidePills = true;
        CommitTaskbarLayoutChange();
    }

    private void LayoutSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isRefreshing || !IsLoaded) return;
        var layout = _settings.Current.TaskbarLayout;
        layout.PillHeight = Math.Round(PillHeightSlider.Value);
        layout.EdgeMargin = Math.Round(EdgeMarginSlider.Value);
        layout.SideMargin = Math.Round(SideMarginSlider.Value);
        layout.IconSpacing = Math.Round(IconSpacingSlider.Value);
        CommitTaskbarLayoutChange(pulsePreview: false);
    }

    private void LayoutToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_isRefreshing) return;
        var layout = _settings.Current.TaskbarLayout;
        layout.ReserveWorkArea = ReserveWorkAreaCheck.IsChecked == true;
        layout.ShowWeatherPill = ShowWeatherPillCheck.IsChecked == true;
        layout.ShowDockPill = ShowDockPillCheck.IsChecked == true;
        layout.ShowTrayPill = ShowTrayPillCheck.IsChecked == true;

        layout.EnableStartMenuPanel = EnableStartMenuCheck.IsChecked == true;
        layout.EnableQuickSettingsPanel = EnableQuickSettingsCheck.IsChecked == true;
        layout.EnableCalendarPanel = EnableCalendarCheck.IsChecked == true;
        layout.EnableWidgetsPanel = EnableWidgetsCheck.IsChecked == true;
        layout.EnableTaskSwitcherPanel = EnableTaskSwitcherCheck.IsChecked == true;

        layout.ShowStartButton = ShowStartBtnCheck.IsChecked == true;
        layout.ShowSearchButton = ShowSearchBtnCheck.IsChecked == true;
        layout.ShowTaskViewButton = ShowTaskViewBtnCheck.IsChecked == true;
        layout.ShowExplorerButton = ShowExplorerBtnCheck.IsChecked == true;
        layout.ShowPinnedApps = ShowPinnedAppsCheck.IsChecked == true;
        layout.ShowRunningUnpinnedApps = ShowRunningUnpinnedCheck.IsChecked == true;
        layout.ShowOverflowButton = ShowOverflowBtnCheck.IsChecked == true;
        layout.ShowSystemIcons = ShowSystemIconsCheck.IsChecked == true;
        layout.ShowClockButton = ShowClockBtnCheck.IsChecked == true;
        layout.ShowDate = ShowDateCheck.IsChecked == true;
        layout.Use24HourClock = Use24HourClockCheck.IsChecked == true;
        layout.ShowClockSeconds = ShowClockSecondsCheck.IsChecked == true;
        CommitTaskbarLayoutChange();
    }

    private void ResetTaskbarLayout_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.TaskbarLayout.ResetToDefaults();
        CommitTaskbarLayoutChange();
    }

    private void OpenConfigFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_settings.SettingsDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", _settings.SettingsDirectory) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell launch errors.
        }
    }

    // --- Behavior & Recovery Handlers ---
    private void ShowOnAllMonitors_Click(object sender, RoutedEventArgs e)
    {
        bool all = ShowOnAllMonitorsCheck.IsChecked == true;
        _settings.Current.ShowOnAllMonitors = all;
        _settings.Save();
        _onShowOnAllMonitorsChanged(all);
        RefreshConfigStatus();
    }

    private void HideNativeTaskbar_Click(object sender, RoutedEventArgs e)
    {
        bool hide = HideNativeTaskbarCheck.IsChecked == true;
        _settings.Current.HideNativeTaskbar = hide;
        _settings.Save();
        _onHideNativeTaskbarChanged(hide);
        RefreshConfigStatus();
    }

    private void BehaviorCheck_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.AutoHideOnFullscreen = AutoHideFullscreenCheck.IsChecked == true;
        _settings.Current.ReducedMotion = ReducedMotionCheck.IsChecked == true;
        Md3Animations.ReducedMotionOverride = _settings.Current.ReducedMotion;
        _settings.Save();
        RefreshConfigStatus();
    }

    private void LaunchAtSignIn_Click(object sender, RoutedEventArgs e)
    {
        _settings.SetLaunchAtSignIn(LaunchAtSignInCheck.IsChecked == true);
        RefreshUi();
    }

    private void OpenTaskbarSettings_Click(object sender, RoutedEventArgs e) => SystemControlService.OpenWindowsSettings("ms-settings:taskbar");
    private void OpenOnboarding_Click(object sender, RoutedEventArgs e) => _onOpenOnboarding();
    private void RestoreDefaults_Click(object sender, RoutedEventArgs e) => _onRestoreDefaults();
    private void ExitApp_Click(object sender, RoutedEventArgs e) => _onExitApp();
}
