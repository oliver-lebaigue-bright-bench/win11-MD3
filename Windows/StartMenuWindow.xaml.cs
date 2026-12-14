using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Win11Md3.Models;
using Win11Md3.Services;

namespace Win11Md3.Windows;

public partial class StartMenuWindow : Window
{
    private readonly AppDiscoveryService _appDiscovery;
    private readonly SettingsService _settings;
    private readonly Action _onOpenSettings;
    private readonly Action _onOpenOnboarding;
    private readonly Action _onOpenMd3Explorer;
    private readonly Action _onPinsChanged;
    private readonly Action _onRestoreDefaults;
    private readonly Action _onExitApp;

    private List<InstalledApp> _pinnedApps = [];
    private List<RecentFileItem> _recentFiles = [];
    private List<InstalledApp> _currentSearchResults = [];
    private int _currentPage;
    private bool _suppressDeactivate;
    private string _lastEdge = "Bottom";

    public StartMenuWindow(
        AppDiscoveryService appDiscovery,
        SettingsService settings,
        Action onOpenSettings,
        Action onOpenOnboarding,
        Action onOpenMd3Explorer,
        Action onPinsChanged,
        Action onRestoreDefaults,
        Action onExitApp)
    {
        _appDiscovery = appDiscovery;
        _settings = settings;
        _onOpenSettings = onOpenSettings;
        _onOpenOnboarding = onOpenOnboarding;
        _onOpenMd3Explorer = onOpenMd3Explorer;
        _onPinsChanged = onPinsChanged;
        _onRestoreDefaults = onRestoreDefaults;
        _onExitApp = onExitApp;

        InitializeComponent();
        SourceInitialized += (_, _) => WindowHelper.ConfigureAsFloatingShellBar(this, noActivate: false);

        string user = Environment.UserName;
        UserNameText.Text = user;
        UserInitialText.Text = string.IsNullOrWhiteSpace(user) ? "W" : user[..1].ToUpperInvariant();
    }

    public void ShowAtMonitor(MonitorInfo monitor, bool focusSearch = false, TaskbarLayoutSettings? layout = null)
    {
        RefreshContent();
        layout ??= _settings.Current.TaskbarLayout;

        double clearanceDip = Math.Max(36, layout.GetEffectiveThickness() + layout.EdgeMargin - 4);
        double maxH = Math.Max(520, monitor.DipHeight - (layout.IsVertical ? 24 : clearanceDip + 40));
        double maxW = Math.Max(480, monitor.DipWidth - (layout.IsVertical ? clearanceDip + 24 : 24));
        Height = Math.Min(758, maxH);
        Width = Math.Min(674, maxW);

        bool isTop = layout.Position == "Top";
        _lastEdge = layout.Position;
        Show();
        double s = monitor.DpiScale;
        WindowHelper.PlaceWindowPhysical(this, monitor, (pxW, pxH) =>
        {
            if (layout.IsVertical)
            {
                int vx = layout.Position == "Right"
                    ? monitor.PhysicalBounds.Right - (int)Math.Round(pxW) - (int)Math.Round(clearanceDip * s)
                    : monitor.PhysicalBounds.Left + (int)Math.Round(clearanceDip * s);
                int sidePad = (int)Math.Round(Math.Max(0, layout.SideMargin - 8) * s);
                int vy = layout.DockAlignment switch
                {
                    "Left" => monitor.PhysicalBounds.Top + sidePad,
                    "Right" => monitor.PhysicalBounds.Bottom - (int)Math.Round(pxH) - sidePad,
                    _ => monitor.PhysicalBounds.Top + (int)Math.Round((monitor.PhysicalBounds.Height - pxH) / 2.0)
                };
                vy = Math.Clamp(vy, monitor.PhysicalBounds.Top, Math.Max(monitor.PhysicalBounds.Top, monitor.PhysicalBounds.Bottom - (int)Math.Round(pxH)));
                return (vx, vy);
            }

            int x = layout.DockAlignment switch
            {
                "Left" => monitor.PhysicalBounds.Left + (int)Math.Round(Math.Max(0, layout.SideMargin - 8) * s),
                "Right" => monitor.PhysicalBounds.Right - (int)Math.Round(pxW) - (int)Math.Round(Math.Max(0, layout.SideMargin - 8) * s),
                _ => monitor.PhysicalBounds.Left + (int)Math.Round((monitor.PhysicalBounds.Width - pxW) / 2.0)
            };
            int y = isTop
                ? monitor.PhysicalBounds.Top + (int)Math.Round(clearanceDip * s)
                : monitor.PhysicalBounds.Bottom - (int)Math.Round(pxH) - (int)Math.Round(clearanceDip * s);
            return (x, y);
        });
        Activate();
        Theme.Md3Animations.AnimateFlyoutOpenDirectional(ShellRoot, _lastEdge);
        Theme.Md3Animations.AnimateStaggeredChildren(PinnedAppsGrid, staggerMs: 12, offsetY: isTop ? -10 : 10, maxAnimated: 18);
        Theme.Md3Animations.AnimateStaggeredChildren(RecommendedGrid, staggerMs: 18, offsetY: isTop ? -8 : 8, maxAnimated: 6);

        if (focusSearch)
        {
            SearchBox.Focus();
            Keyboard.Focus(SearchBox);
        }
    }

    public void HideAnimated()
    {
        Theme.Md3Animations.AnimateFlyoutCloseDirectional(this, ShellRoot, _lastEdge);
    }

    public void RefreshContent()
    {
        SearchBox.Text = string.Empty;
        ShowHomeView();
        RebuildPinnedApps();
        RebuildRecommended();
    }

    private void RebuildPinnedApps()
    {
        _pinnedApps = _settings.Current.PinnedStartAppIds
            .Select(id => _appDiscovery.FindById(id))
            .Where(a => a is not null)
            .Cast<InstalledApp>()
            .ToList();

        int pageCount = Math.Max(1, (int)Math.Ceiling(_pinnedApps.Count / 18.0));
        _currentPage = Math.Clamp(_currentPage, 0, pageCount - 1);

        PinnedAppsGrid.Children.Clear();
        var pageItems = _pinnedApps.Skip(_currentPage * 18).Take(18).ToList();
        foreach (var app in pageItems)
        {
            PinnedAppsGrid.Children.Add(CreatePinnedTile(app));
        }

        // Fill empty cells to keep exact 6x3 alignment
        for (int i = pageItems.Count; i < 18; i++)
        {
            PinnedAppsGrid.Children.Add(new Border { Width = 92, Height = 84 });
        }

        // Pips pager
        PipsPagerPanel.Children.Clear();
        if (pageCount > 1)
        {
            for (int p = 0; p < pageCount; p++)
            {
                int targetPage = p;
                var dot = new Button
                {
                    Width = 14,
                    Height = 14,
                    Margin = new Thickness(0, 2, 0, 2),
                    Style = (Style)FindResource("Md3IconButton"),
                    ToolTip = $"Page {p + 1}"
                };
                var ellipse = new System.Windows.Shapes.Ellipse
                {
                    Width = p == _currentPage ? 6 : 4,
                    Height = p == _currentPage ? 6 : 4
                };
                ellipse.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,
                    p == _currentPage ? "Md3Primary" : "Md3OutlineVariant");
                dot.Content = ellipse;
                dot.Click += (_, _) =>
                {
                    _currentPage = targetPage;
                    RebuildPinnedApps();
                };
                PipsPagerPanel.Children.Add(dot);
            }
        }
    }

    private void RebuildRecommended()
    {
        _recentFiles = RecentFilesService.LoadRecentFiles(6);
        RecommendedGrid.Children.Clear();

        if (_recentFiles.Count == 0)
        {
            RecommendedGrid.Children.Add(new TextBlock
            {
                Text = "No recent files found yet.",
                Style = (Style)FindResource("Md3BodyMedium"),
                Margin = new Thickness(10, 8, 0, 0)
            });
            return;
        }

        foreach (var file in _recentFiles.Take(6))
        {
            RecommendedGrid.Children.Add(CreateRecentFileButton(file));
        }
    }

    private void RebuildAllApps()
    {
        AllAppsListPanel.Children.Clear();
        var grouped = _appDiscovery.Apps.GroupBy(a => a.SortLetter).OrderBy(g => g.Key);

        foreach (var group in grouped)
        {
            var headerRow = new Grid { Margin = new Thickness(8, 10, 8, 4) };
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var letterBadge = new Controls.Md3ShapeBadge
            {
                Width = 26,
                Height = 26,
                ShapeKind = Theme.Md3ShapeKind.Squircle
            };
            letterBadge.SetResourceReference(Controls.Md3ShapeBadge.FillProperty, "Md3SecondaryContainer");
            var letterText = new TextBlock
            {
                Text = group.Key,
                FontFamily = (FontFamily)FindResource("Md3FontFamily"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            letterText.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSecondaryContainer");
            letterBadge.Content = letterText;
            Grid.SetColumn(letterBadge, 0);
            headerRow.Children.Add(letterBadge);

            var line = new Border
            {
                Height = 1,
                Margin = new Thickness(10, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.45
            };
            line.SetResourceReference(Border.BackgroundProperty, "Md3OutlineVariant");
            Grid.SetColumn(line, 1);
            headerRow.Children.Add(line);

            AllAppsListPanel.Children.Add(headerRow);

            foreach (var app in group)
            {
                AllAppsListPanel.Children.Add(CreateAppListRow(app));
            }
        }
    }

    private Button CreatePinnedTile(InstalledApp app)
    {
        var stack = new StackPanel
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center
        };

        stack.Children.Add(CreateAppIconVisual(app, 32));
        stack.Children.Add(new TextBlock
        {
            Text = app.Name,
            FontFamily = (FontFamily)FindResource("Md3FontFamily"),
            FontSize = 11.5,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 84,
            Margin = new Thickness(0, 7, 0, 0)
        });

        var btn = new Button
        {
            Style = (Style)FindResource("Md3SubtleTileButton"),
            Height = 84,
            Content = stack,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalContentAlignment = System.Windows.VerticalAlignment.Center,
            ToolTip = app.Name
        };

        btn.Click += (_, _) => LaunchAndHide(app);
        btn.ContextMenu = CreateAppContextMenu(app);
        return btn;
    }

    private Grid CreateAppListRow(InstalledApp app)
    {
        var row = new Grid { Height = 44, Margin = new Thickness(0, 1, 0, 1) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(CreateAppIconVisual(app, 24));
        content.Children.Add(new TextBlock
        {
            Text = app.Name,
            FontFamily = (FontFamily)FindResource("Md3FontFamily"),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var launchBtn = new Button
        {
            Style = (Style)FindResource("Md3SubtleTileButton"),
            Padding = new Thickness(10, 6, 10, 6),
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
            Content = content
        };
        launchBtn.Click += (_, _) => LaunchAndHide(app);
        launchBtn.ContextMenu = CreateAppContextMenu(app);
        Grid.SetColumn(launchBtn, 0);
        row.Children.Add(launchBtn);

        bool isPinned = _settings.Current.PinnedStartAppIds.Contains(app.Id, StringComparer.OrdinalIgnoreCase);
        var pinBtn = new Button
        {
            Style = (Style)FindResource("Md3ChipButton"),
            Content = isPinned ? "Pinned" : "Pin",
            Margin = new Thickness(6, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        pinBtn.Click += (_, _) =>
        {
            TogglePinStart(app);
            RebuildAllApps();
        };
        Grid.SetColumn(pinBtn, 1);
        row.Children.Add(pinBtn);

        return row;
    }

    private Button CreateRecentFileButton(RecentFileItem file)
    {
        var grid = new Grid { Height = 54, Margin = new Thickness(6, 2, 6, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        if (file.Icon is not null)
        {
            var img = new Image
            {
                Source = file.Icon,
                Width = 28,
                Height = 28,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(img, 0);
            grid.Children.Add(img);
        }

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
        var title = new TextBlock
        {
            Text = file.Name,
            FontFamily = (FontFamily)FindResource("Md3FontFamily"),
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSurface");

        var sub = new TextBlock
        {
            Text = file.Subtitle,
            FontFamily = (FontFamily)FindResource("Md3FontFamily"),
            FontSize = 11.5,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSurfaceVariant");

        textStack.Children.Add(title);
        textStack.Children.Add(sub);
        Grid.SetColumn(textStack, 1);
        grid.Children.Add(textStack);

        var btn = new Button
        {
            Style = (Style)FindResource("Md3SubtleTileButton"),
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch,
            Content = grid,
            ToolTip = file.TargetPath
        };
        btn.Click += (_, _) =>
        {
            Hide();
            RecentFilesService.OpenFile(file.TargetPath);
        };
        return btn;
    }

    private ContextMenu CreateAppContextMenu(InstalledApp app)
    {
        var menu = new ContextMenu();
        menu.Opened += (_, _) => _suppressDeactivate = true;
        menu.Closed += (_, _) => _suppressDeactivate = false;

        var openItem = new MenuItem { Header = "Open" };
        openItem.Click += (_, _) => LaunchAndHide(app);
        menu.Items.Add(openItem);

        bool pinnedStart = _settings.Current.PinnedStartAppIds.Contains(app.Id, StringComparer.OrdinalIgnoreCase);
        var pinStart = new MenuItem { Header = pinnedStart ? "Unpin from Start" : "Pin to Start" };
        pinStart.Click += (_, _) => TogglePinStart(app);
        menu.Items.Add(pinStart);

        bool pinnedTaskbar = _settings.Current.PinnedTaskbarAppIds.Contains(app.Id, StringComparer.OrdinalIgnoreCase);
        var pinTaskbar = new MenuItem { Header = pinnedTaskbar ? "Unpin from Taskbar" : "Pin to Taskbar" };
        pinTaskbar.Click += (_, _) => TogglePinTaskbar(app);
        menu.Items.Add(pinTaskbar);

        return menu;
    }

    private void TogglePinStart(InstalledApp app)
    {
        var list = _settings.Current.PinnedStartAppIds;
        int idx = list.FindIndex(id => string.Equals(id, app.Id, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) list.RemoveAt(idx);
        else list.Add(app.Id);

        _settings.Save();
        RebuildPinnedApps();
        _onPinsChanged();
    }

    private void TogglePinTaskbar(InstalledApp app)
    {
        var list = _settings.Current.PinnedTaskbarAppIds;
        int idx = list.FindIndex(id => string.Equals(id, app.Id, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) list.RemoveAt(idx);
        else list.Add(app.Id);

        _settings.Save();
        _onPinsChanged();
    }

    private UIElement CreateAppIconVisual(InstalledApp app, double size)
    {
        if (app.Icon is not null)
        {
            return new Image
            {
                Source = app.Icon,
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform
            };
        }

        var badge = new Controls.Md3ShapeBadge
        {
            Width = size,
            Height = size,
            ShapeKind = Theme.Md3ShapeKind.Squircle
        };
        badge.SetResourceReference(Controls.Md3ShapeBadge.FillProperty, "Md3PrimaryContainer");
        var txt = new TextBlock
        {
            Text = app.Name.Length > 0 ? app.Name[..1].ToUpperInvariant() : "A",
            FontSize = size * 0.45,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        txt.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnPrimaryContainer");
        badge.Content = txt;
        return badge;
    }

    private void LaunchAndHide(InstalledApp app)
    {
        Hide();
        AppDiscoveryService.LaunchApp(app);
    }

    private void ShowHomeView()
    {
        HomeView.Visibility = Visibility.Visible;
        AllAppsView.Visibility = Visibility.Collapsed;
        SearchResultsView.Visibility = Visibility.Collapsed;
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        string q = SearchBox.Text.Trim();
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(q) ? Visibility.Visible : Visibility.Collapsed;
        ClearSearchButton.Visibility = string.IsNullOrEmpty(q) ? Visibility.Collapsed : Visibility.Visible;

        if (string.IsNullOrEmpty(q))
        {
            ShowHomeView();
            return;
        }

        HomeView.Visibility = Visibility.Collapsed;
        AllAppsView.Visibility = Visibility.Collapsed;
        SearchResultsView.Visibility = Visibility.Visible;

        _currentSearchResults = _appDiscovery.Search(q).Take(24).ToList();
        var matchingFiles = _recentFiles
            .Where(f => f.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Take(6)
            .ToList();

        SearchResultsPanel.Children.Clear();
        SearchResultsHeader.Text = _currentSearchResults.Count > 0
            ? $"Installed apps ({_currentSearchResults.Count})"
            : "No matching apps";

        foreach (var app in _currentSearchResults)
        {
            SearchResultsPanel.Children.Add(CreateAppListRow(app));
        }

        if (matchingFiles.Count > 0)
        {
            SearchResultsPanel.Children.Add(new TextBlock
            {
                Text = "Recent files",
                Style = (Style)FindResource("Md3TitleSmall"),
                Margin = new Thickness(8, 14, 0, 6)
            });
            foreach (var f in matchingFiles)
            {
                SearchResultsPanel.Children.Add(CreateRecentFileButton(f));
            }
        }

        Theme.Md3Animations.AnimateStaggeredChildren(SearchResultsPanel, staggerMs: 14, offsetY: 8, maxAnimated: 12);
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (!string.IsNullOrEmpty(SearchBox.Text))
            {
                SearchBox.Text = string.Empty;
            }
            else
            {
                Hide();
            }
        }
        else if (e.Key == Key.Enter && SearchResultsView.Visibility == Visibility.Visible && _currentSearchResults.Count > 0)
        {
            LaunchAndHide(_currentSearchResults[0]);
        }
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (!_suppressDeactivate && IsVisible)
        {
            HideAnimated();
        }
    }

    private void ClearSearchButton_Click(object sender, RoutedEventArgs e) => SearchBox.Text = string.Empty;

    private void AllAppsButton_Click(object sender, RoutedEventArgs e)
    {
        RebuildAllApps();
        HomeView.Visibility = Visibility.Collapsed;
        SearchResultsView.Visibility = Visibility.Collapsed;
        AllAppsView.Visibility = Visibility.Visible;
        Theme.Md3Animations.AnimateViewSlideIn(AllAppsView, fromX: 28);
    }

    private void BackToPinnedButton_Click(object sender, RoutedEventArgs e)
    {
        ShowHomeView();
        Theme.Md3Animations.AnimateViewSlideIn(HomeView, fromX: -28);
    }

    private void RecommendedMoreButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _onOpenMd3Explorer();
    }

    private void UserAccountButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = UserAccountButton };
        menu.Opened += (_, _) => _suppressDeactivate = true;
        menu.Closed += (_, _) => _suppressDeactivate = false;

        var themePreview = new MenuItem { Header = "Welcome & Dynamic Wallpaper Preview" };
        themePreview.Click += (_, _) => { Hide(); _onOpenOnboarding(); };
        menu.Items.Add(themePreview);

        var accountsSettings = new MenuItem { Header = "Windows Account Settings..." };
        accountsSettings.Click += (_, _) => { Hide(); SystemControlService.OpenWindowsSettings("ms-settings:yourinfo"); };
        menu.Items.Add(accountsSettings);

        var lockItem = new MenuItem { Header = "Lock Windows" };
        lockItem.Click += (_, _) => { Hide(); SystemControlService.LockSession(); };
        menu.Items.Add(lockItem);

        menu.IsOpen = true;
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe) Theme.Md3Animations.AnimateIconSpinPop(fe, 180);
        Hide();
        _onOpenSettings();
    }

    private void PowerButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = PowerButton };
        menu.Opened += (_, _) => _suppressDeactivate = true;
        menu.Closed += (_, _) => _suppressDeactivate = false;

        var lockItem = new MenuItem { Header = "Lock" };
        lockItem.Click += (_, _) => { Hide(); SystemControlService.LockSession(); };
        menu.Items.Add(lockItem);

        var sleepItem = new MenuItem { Header = "Sleep" };
        sleepItem.Click += (_, _) =>
        {
            Hide();
            System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false);
        };
        menu.Items.Add(sleepItem);

        var restartItem = new MenuItem { Header = "Restart Windows..." };
        restartItem.Click += (_, _) =>
        {
            Hide();
            if (System.Windows.MessageBox.Show("Restart Windows now?", "Restart", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                Process.Start(new ProcessStartInfo("shutdown", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false });
            }
        };
        menu.Items.Add(restartItem);

        var shutdownItem = new MenuItem { Header = "Shut down Windows..." };
        shutdownItem.Click += (_, _) =>
        {
            Hide();
            if (System.Windows.MessageBox.Show("Shut down Windows now?", "Shut down", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                Process.Start(new ProcessStartInfo("shutdown", "/s /t 0") { CreateNoWindow = true, UseShellExecute = false });
            }
        };
        menu.Items.Add(shutdownItem);

        menu.Items.Add(new Separator());

        var restoreItem = new MenuItem { Header = "Restore Windows Defaults" };
        restoreItem.Click += (_, _) => { Hide(); _onRestoreDefaults(); };
        menu.Items.Add(restoreItem);

        var exitItem = new MenuItem { Header = "Exit Windows 11 MD3" };
        exitItem.Click += (_, _) => { Hide(); _onExitApp(); };
        menu.Items.Add(exitItem);

        menu.IsOpen = true;
    }
}
