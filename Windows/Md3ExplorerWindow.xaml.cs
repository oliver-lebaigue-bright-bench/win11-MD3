using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Win11Md3.Models;
using Win11Md3.Services;
using Win11Md3.Theme;

namespace Win11Md3.Windows;

public partial class Md3ExplorerWindow : Window
{
    private sealed class ExplorerTab
    {
        public string Location { get; set; } = HomeToken; // HomeToken or real directory path
        public Stack<string> BackStack { get; } = new();
        public Stack<string> ForwardStack { get; } = new();
        public string Title => Location == HomeToken ? "Home" : (Path.GetFileName(Location) is { Length: > 0 } n ? n : Location);
    }

    private const string HomeToken = "::HOME::";

    private readonly List<ExplorerTab> _tabs = [];
    private int _activeTabIndex;
    private List<ExplorerItem> _currentItems = [];
    private ExplorerItem? _selectedItem;
    private string? _clipboardPath;
    private bool _clipboardIsCut;
    private bool _sortByDate;
    private bool _gridView;

    private readonly (string Name, string Path, string Glyph)[] _quickFolders;

    public Md3ExplorerWindow(string? initialPath = null)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Md3ThemeManager.ApplyWindowAttributes(this);
        StateChanged += (_, _) => RootGrid.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);

        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _quickFolders =
        [
            ("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "\uE7F4"),
            ("Downloads", Path.Combine(userProfile, "Downloads"), "\uE896"),
            ("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "\uE8A5"),
            ("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "\uEB9F"),
            ("Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "\uEC4F"),
            ("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "\uE714")
        ];

        _tabs.Add(new ExplorerTab { Location = string.IsNullOrWhiteSpace(initialPath) ? HomeToken : initialPath });
        _activeTabIndex = 0;

        RebuildSidebar();
        RefreshActiveTab();
    }

    private ExplorerTab ActiveTab => _tabs[_activeTabIndex];

    private void RebuildTabs()
    {
        TabsPanel.Children.Clear();
        for (int i = 0; i < _tabs.Count; i++)
        {
            int idx = i;
            var tab = _tabs[i];
            bool isActive = i == _activeTabIndex;

            var border = new Border
            {
                Width = 210,
                Height = 32,
                CornerRadius = new CornerRadius(12, 12, 0, 0),
                Margin = new Thickness(0, 0, 4, 0),
                Padding = new Thickness(12, 0, 6, 0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            border.SetResourceReference(Border.BackgroundProperty, isActive ? "Md3SurfaceContainerLow" : "Md3SurfaceContainer");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = new TextBlock
            {
                Text = tab.Location == HomeToken ? "\uE80F" : "\uE8B7",
                FontFamily = (FontFamily)FindResource("Md3IconFontFamily"),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            icon.SetResourceReference(TextBlock.ForegroundProperty, isActive ? "Md3Primary" : "Md3OnSurfaceVariant");
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            var title = new TextBlock
            {
                Text = tab.Title,
                FontSize = 12,
                FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSurface");
            Grid.SetColumn(title, 1);
            grid.Children.Add(title);

            if (_tabs.Count > 1)
            {
                var closeBtn = new Button
                {
                    Style = (Style)FindResource("Md3IconButton"),
                    Width = 24,
                    Height = 24,
                    Content = new TextBlock
                    {
                        Text = "\uE711",
                        FontFamily = (FontFamily)FindResource("Md3IconFontFamily"),
                        FontSize = 9
                    }
                };
                closeBtn.Click += (_, e) =>
                {
                    e.Handled = true;
                    CloseTab(idx);
                };
                Grid.SetColumn(closeBtn, 2);
                grid.Children.Add(closeBtn);
            }

            border.Child = grid;
            border.MouseLeftButtonDown += (_, _) =>
            {
                _activeTabIndex = idx;
                RefreshActiveTab();
            };

            TabsPanel.Children.Add(border);
        }
    }

    private void RebuildSidebar()
    {
        SidebarPanel.Children.Clear();

        AddSidebarItem("Home", HomeToken, "\uE80F");
        SidebarPanel.Children.Add(new Border { Height = 1, Margin = new Thickness(8, 8, 8, 8) }.WithResource(Border.BackgroundProperty, "Md3OutlineVariant"));

        foreach (var q in _quickFolders)
        {
            if (Directory.Exists(q.Path))
            {
                AddSidebarItem(q.Name, q.Path, q.Glyph);
            }
        }

        SidebarPanel.Children.Add(new Border { Height = 1, Margin = new Thickness(8, 10, 8, 8) }.WithResource(Border.BackgroundProperty, "Md3OutlineVariant"));
        SidebarPanel.Children.Add(new TextBlock
        {
            Text = "This PC",
            Style = (Style)FindResource("Md3Caption"),
            Margin = new Thickness(12, 0, 0, 6)
        });

        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady))
        {
            string label = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                ? $"Local Disk ({drive.Name.TrimEnd('\\')})"
                : $"{drive.VolumeLabel} ({drive.Name.TrimEnd('\\')})";
            AddSidebarItem(label, drive.RootDirectory.FullName, "\uEDA2");
        }
    }

    private void AddSidebarItem(string label, string location, string glyph)
    {
        bool selected = string.Equals(ActiveTab.Location, location, StringComparison.OrdinalIgnoreCase);

        var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var ico = new TextBlock
        {
            Text = glyph,
            FontFamily = (FontFamily)FindResource("Md3IconFontFamily"),
            FontSize = 14,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        ico.SetResourceReference(TextBlock.ForegroundProperty, selected ? "Md3OnPrimaryContainer" : "Md3Primary");

        var txt = new TextBlock
        {
            Text = label,
            FontSize = 12.5,
            FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        txt.SetResourceReference(TextBlock.ForegroundProperty, selected ? "Md3OnPrimaryContainer" : "Md3OnSurface");

        row.Children.Add(ico);
        row.Children.Add(txt);

        var btn = new Button
        {
            Style = (Style)FindResource("Md3SubtleTileButton"),
            Height = 36,
            Padding = new Thickness(12, 0, 10, 0),
            Margin = new Thickness(0, 1, 0, 1),
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
            Content = row
        };
        if (selected)
        {
            btn.SetResourceReference(BackgroundProperty, "Md3PrimaryContainer");
        }
        btn.Click += (_, _) => NavigateTo(location);
        SidebarPanel.Children.Add(btn);
    }

    private void NavigateTo(string destination, bool recordHistory = true)
    {
        if (string.Equals(ActiveTab.Location, destination, StringComparison.OrdinalIgnoreCase))
        {
            RefreshActiveTab();
            return;
        }

        if (recordHistory)
        {
            ActiveTab.BackStack.Push(ActiveTab.Location);
            ActiveTab.ForwardStack.Clear();
        }

        ActiveTab.Location = destination;
        ExplorerSearchBox.Text = string.Empty;
        _selectedItem = null;
        RefreshActiveTab();
    }

    private void RefreshActiveTab()
    {
        RebuildTabs();
        RebuildSidebar();
        RebuildBreadcrumbs();

        BackButton.IsEnabled = ActiveTab.BackStack.Count > 0;
        ForwardButton.IsEnabled = ActiveTab.ForwardStack.Count > 0;
        UpButton.IsEnabled = ActiveTab.Location != HomeToken;

        SearchPlaceholder.Text = $"Search {ActiveTab.Title}";

        if (ActiveTab.Location == HomeToken)
        {
            HomeScrollViewer.Visibility = Visibility.Visible;
            FolderContentGrid.Visibility = Visibility.Collapsed;
            RenderHomeView();
            Md3Animations.AnimateStaggeredChildren(QuickAccessCardsGrid, staggerMs: 24, offsetY: 10);
        }
        else
        {
            HomeScrollViewer.Visibility = Visibility.Collapsed;
            FolderContentGrid.Visibility = Visibility.Visible;
            LoadDirectoryItems(ActiveTab.Location);
            RenderFolderItems();
            Md3Animations.AnimateViewSlideIn(FolderContentGrid, fromX: 18);
        }
    }

    private void RebuildBreadcrumbs()
    {
        BreadcrumbsPanel.Children.Clear();
        if (ActiveTab.Location == HomeToken)
        {
            AddBreadcrumbButton("Home", HomeToken, isLast: true);
            return;
        }

        AddBreadcrumbButton("Home", HomeToken, isLast: false);

        var parts = ActiveTab.Location.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        string cumulative = string.Empty;
        for (int i = 0; i < parts.Length; i++)
        {
            cumulative = i == 0 && parts[i].EndsWith(':')
                ? parts[i] + Path.DirectorySeparatorChar
                : Path.Combine(cumulative, parts[i]);

            string target = cumulative;
            AddBreadcrumbButton(parts[i], target, isLast: i == parts.Length - 1);
        }
    }

    private void AddBreadcrumbButton(string label, string path, bool isLast)
    {
        var btn = new Button
        {
            Style = (Style)FindResource("Md3SubtleTileButton"),
            Padding = new Thickness(8, 3, 8, 3),
            Content = new TextBlock
            {
                Text = label,
                FontSize = 12,
                FontWeight = isLast ? FontWeights.SemiBold : FontWeights.Normal
            }
        };
        btn.Click += (_, _) => NavigateTo(path);
        BreadcrumbsPanel.Children.Add(btn);

        if (!isLast)
        {
            BreadcrumbsPanel.Children.Add(new TextBlock
            {
                Text = "\uE00F",
                FontFamily = (FontFamily)FindResource("Md3IconFontFamily"),
                FontSize = 9,
                Margin = new Thickness(2, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center
            }.WithResource(TextBlock.ForegroundProperty, "Md3OnSurfaceVariant"));
        }
    }

    private void RenderHomeView()
    {
        QuickAccessCardsGrid.Children.Clear();
        Theme.Md3ShapeKind[] qaShapes =
        [
            Theme.Md3ShapeKind.Squircle,
            Theme.Md3ShapeKind.Cookie7,
            Theme.Md3ShapeKind.Clover4Leaf,
            Theme.Md3ShapeKind.Sunny,
            Theme.Md3ShapeKind.Flower,
            Theme.Md3ShapeKind.Gem
        ];
        string[] qaContainerKeys = ["Md3PrimaryContainer", "Md3SecondaryContainer", "Md3TertiaryContainer"];
        string[] qaOnKeys = ["Md3OnPrimaryContainer", "Md3OnSecondaryContainer", "Md3OnTertiaryContainer"];

        for (int i = 0; i < _quickFolders.Length; i++)
        {
            var q = _quickFolders[i];
            var cardGrid = new Grid { Margin = new Thickness(14, 12, 14, 12) };
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var iconBg = new Controls.Md3ShapeBadge
            {
                Width = 38,
                Height = 38,
                ShapeKind = qaShapes[i % qaShapes.Length],
                HoverRotateDegrees = 18,
                VerticalAlignment = VerticalAlignment.Center
            };
            iconBg.SetResourceReference(Controls.Md3ShapeBadge.FillProperty, qaContainerKeys[i % qaContainerKeys.Length]);
            iconBg.Content = new TextBlock
            {
                Text = q.Glyph,
                FontFamily = (FontFamily)FindResource("Md3IconFontFamily"),
                FontSize = 15,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }.WithResource(TextBlock.ForegroundProperty, qaOnKeys[i % qaOnKeys.Length]);
            Grid.SetColumn(iconBg, 0);
            cardGrid.Children.Add(iconBg);

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            stack.Children.Add(new TextBlock { Text = q.Name, FontSize = 13, FontWeight = FontWeights.SemiBold }.WithResource(TextBlock.ForegroundProperty, "Md3OnSurface"));
            stack.Children.Add(new TextBlock { Text = "Pinned to Quick access", FontSize = 11 }.WithResource(TextBlock.ForegroundProperty, "Md3OnSurfaceVariant"));
            Grid.SetColumn(stack, 1);
            cardGrid.Children.Add(stack);

            var btn = new Button
            {
                Style = (Style)FindResource("Md3SubtleTileButton"),
                Margin = new Thickness(0, 0, 12, 12),
                HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch,
                Content = cardGrid
            };
            btn.SetResourceReference(BackgroundProperty, "Md3SurfaceContainerHigh");
            string path = q.Path;
            btn.Click += (_, _) =>
            {
                if (Directory.Exists(path)) NavigateTo(path);
            };
            QuickAccessCardsGrid.Children.Add(btn);
        }

        // Real Recent files list
        string filter = ExplorerSearchBox.Text.Trim();
        var recent = RecentFilesService.LoadRecentFiles(16);
        if (!string.IsNullOrEmpty(filter))
        {
            recent = recent.Where(r => r.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        RecentFilesListPanel.Children.Clear();
        foreach (var file in recent)
        {
            var row = new Grid { Height = 38, Margin = new Thickness(10, 0, 10, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });

            var nameStack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (file.Icon is not null)
            {
                nameStack.Children.Add(new Image { Source = file.Icon, Width = 18, Height = 18, Margin = new Thickness(0, 0, 10, 0) });
            }
            nameStack.Children.Add(new TextBlock { Text = file.Name, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis }.WithResource(TextBlock.ForegroundProperty, "Md3OnSurface"));
            Grid.SetColumn(nameStack, 0);
            row.Children.Add(nameStack);

            var dateTxt = new TextBlock { Text = file.Subtitle, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }.WithResource(TextBlock.ForegroundProperty, "Md3OnSurfaceVariant");
            Grid.SetColumn(dateTxt, 1);
            row.Children.Add(dateTxt);

            var locTxt = new TextBlock { Text = file.LocationName, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }.WithResource(TextBlock.ForegroundProperty, "Md3OnSurfaceVariant");
            Grid.SetColumn(locTxt, 2);
            row.Children.Add(locTxt);

            var btn = new Button
            {
                Style = (Style)FindResource("Md3SubtleTileButton"),
                HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch,
                Content = row,
                ToolTip = file.TargetPath
            };
            btn.Click += (_, _) => RecentFilesService.OpenFile(file.TargetPath);
            RecentFilesListPanel.Children.Add(btn);
        }

        StatusText.Text = $"{recent.Count} recent items";
    }

    private void LoadDirectoryItems(string directoryPath)
    {
        var items = new List<ExplorerItem>();
        try
        {
            var dirInfo = new DirectoryInfo(directoryPath);
            foreach (var d in dirInfo.EnumerateDirectories())
            {
                if ((d.Attributes & FileAttributes.System) != 0 && (d.Attributes & FileAttributes.Hidden) != 0) continue;
                items.Add(new ExplorerItem
                {
                    Name = d.Name,
                    FullPath = d.FullName,
                    IsDirectory = true,
                    LastModified = d.LastWriteTime,
                    TypeOrLocation = "File folder",
                    Icon = AppDiscoveryService.ExtractIconForPath(d.FullName)
                });
            }

            foreach (var f in dirInfo.EnumerateFiles())
            {
                if ((f.Attributes & FileAttributes.System) != 0 && (f.Attributes & FileAttributes.Hidden) != 0) continue;
                items.Add(new ExplorerItem
                {
                    Name = f.Name,
                    FullPath = f.FullName,
                    IsDirectory = false,
                    LastModified = f.LastWriteTime,
                    SizeBytes = f.Length,
                    TypeOrLocation = string.IsNullOrWhiteSpace(f.Extension) ? "File" : $"{f.Extension.TrimStart('.').ToUpperInvariant()} File",
                    Icon = AppDiscoveryService.ExtractIconForPath(f.FullName)
                });
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Access error: {ex.Message}";
        }

        _currentItems = _sortByDate
            ? items.OrderByDescending(i => i.IsDirectory).ThenByDescending(i => i.LastModified).ToList()
            : items.OrderByDescending(i => i.IsDirectory).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void RenderFolderItems()
    {
        string filter = ExplorerSearchBox.Text.Trim();
        var visible = string.IsNullOrEmpty(filter)
            ? _currentItems
            : _currentItems.Where(i => i.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

        FolderListPanel.Children.Clear();
        FolderGridPanel.Children.Clear();

        FolderColumnHeaders.Visibility = _gridView ? Visibility.Collapsed : Visibility.Visible;
        FolderListPanel.Visibility = _gridView ? Visibility.Collapsed : Visibility.Visible;
        FolderGridPanel.Visibility = _gridView ? Visibility.Visible : Visibility.Collapsed;

        foreach (var item in visible)
        {
            bool isSelected = _selectedItem is not null && string.Equals(_selectedItem.FullPath, item.FullPath, StringComparison.OrdinalIgnoreCase);

            if (_gridView)
            {
                var tile = new StackPanel { Width = 104, Margin = new Thickness(6) };
                if (item.Icon is not null)
                {
                    tile.Children.Add(new Image { Source = item.Icon, Width = 36, Height = 36, HorizontalAlignment = System.Windows.HorizontalAlignment.Center });
                }
                tile.Children.Add(new TextBlock
                {
                    Text = item.Name,
                    FontSize = 11.5,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    MaxHeight = 34,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 6, 0, 0)
                }.WithResource(TextBlock.ForegroundProperty, "Md3OnSurface"));

                var btn = CreateItemButton(item, tile, isSelected);
                btn.Height = 96;
                FolderGridPanel.Children.Add(btn);
            }
            else
            {
                var row = new Grid { Height = 36, Margin = new Thickness(10, 0, 10, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });

                var nameStack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (item.Icon is not null)
                {
                    nameStack.Children.Add(new Image { Source = item.Icon, Width = 18, Height = 18, Margin = new Thickness(0, 0, 10, 0) });
                }
                nameStack.Children.Add(new TextBlock { Text = item.Name, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis }.WithResource(TextBlock.ForegroundProperty, "Md3OnSurface"));
                Grid.SetColumn(nameStack, 0);
                row.Children.Add(nameStack);

                var date = new TextBlock { Text = item.DateModifiedText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }.WithResource(TextBlock.ForegroundProperty, "Md3OnSurfaceVariant");
                Grid.SetColumn(date, 1);
                row.Children.Add(date);

                var type = new TextBlock { Text = item.TypeOrLocation, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }.WithResource(TextBlock.ForegroundProperty, "Md3OnSurfaceVariant");
                Grid.SetColumn(type, 2);
                row.Children.Add(type);

                var size = new TextBlock { Text = item.SizeText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = System.Windows.HorizontalAlignment.Right }.WithResource(TextBlock.ForegroundProperty, "Md3OnSurfaceVariant");
                Grid.SetColumn(size, 3);
                row.Children.Add(size);

                var btn = CreateItemButton(item, row, isSelected);
                btn.HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch;
                FolderListPanel.Children.Add(btn);
            }
        }

        StatusText.Text = $"{visible.Count} item{(visible.Count == 1 ? "" : "s")}" +
                          (_selectedItem is not null ? $"  •  Selected: {_selectedItem.Name}" : "");
    }

    private Button CreateItemButton(ExplorerItem item, UIElement content, bool isSelected)
    {
        var btn = new Button
        {
            Style = (Style)FindResource("Md3SubtleTileButton"),
            Content = content,
            ToolTip = item.FullPath
        };
        if (isSelected)
        {
            btn.SetResourceReference(BackgroundProperty, "Md3PrimaryContainer");
        }

        btn.Click += (_, _) =>
        {
            _selectedItem = item;
            RenderFolderItems();
        };
        btn.MouseDoubleClick += (_, _) =>
        {
            if (item.IsDirectory) NavigateTo(item.FullPath);
            else RecentFilesService.OpenFile(item.FullPath);
        };
        return btn;
    }

    // --- Real File Operations (normal user permissions + Recycle Bin confirmation) ---

    private void NewFolder_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveTab.Location == HomeToken || !Directory.Exists(ActiveTab.Location))
        {
            System.Windows.MessageBox.Show("Navigate into a folder (e.g., Documents or Desktop) to create a new folder.", "MD3 File Manager", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        string baseName = "New folder";
        string candidate = Path.Combine(ActiveTab.Location, baseName);
        int n = 2;
        while (Directory.Exists(candidate))
        {
            candidate = Path.Combine(ActiveTab.Location, $"{baseName} ({n++})");
        }

        try
        {
            Directory.CreateDirectory(candidate);
            RefreshActiveTab();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Could not create folder: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Cut_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedItem is null) return;
        _clipboardPath = _selectedItem.FullPath;
        _clipboardIsCut = true;
        ClipboardStatusText.Text = $"Ready to move: {_selectedItem.Name}";
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedItem is null) return;
        _clipboardPath = _selectedItem.FullPath;
        _clipboardIsCut = false;
        ClipboardStatusText.Text = $"Copied: {_selectedItem.Name}";
    }

    private void Paste_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_clipboardPath) || ActiveTab.Location == HomeToken || !Directory.Exists(ActiveTab.Location)) return;
        try
        {
            string name = Path.GetFileName(_clipboardPath);
            string dest = Path.Combine(ActiveTab.Location, name);

            if (File.Exists(_clipboardPath))
            {
                if (File.Exists(dest))
                {
                    dest = Path.Combine(ActiveTab.Location, $"{Path.GetFileNameWithoutExtension(name)} - Copy{Path.GetExtension(name)}");
                }
                if (_clipboardIsCut) File.Move(_clipboardPath, dest);
                else File.Copy(_clipboardPath, dest);
            }
            else if (Directory.Exists(_clipboardPath))
            {
                if (_clipboardIsCut) Directory.Move(_clipboardPath, dest);
                else CopyDirectoryRecursive(_clipboardPath, dest);
            }

            if (_clipboardIsCut)
            {
                _clipboardPath = null;
                ClipboardStatusText.Text = string.Empty;
            }
            RefreshActiveTab();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Paste failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedItem is null) return;
        string? newName = PromptForText("Rename item", "New name:", _selectedItem.Name);
        if (string.IsNullOrWhiteSpace(newName) || newName == _selectedItem.Name) return;

        try
        {
            string parent = Path.GetDirectoryName(_selectedItem.FullPath)!;
            string dest = Path.Combine(parent, newName);
            if (_selectedItem.IsDirectory) Directory.Move(_selectedItem.FullPath, dest);
            else File.Move(_selectedItem.FullPath, dest);
            _selectedItem = null;
            RefreshActiveTab();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Rename failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedItem is null) return;
        var confirm = System.Windows.MessageBox.Show(
            $"Move \"{_selectedItem.Name}\" to the Recycle Bin?",
            "Confirm Delete",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes) return;

        if (MoveToRecycleBin(_selectedItem.FullPath))
        {
            _selectedItem = null;
            RefreshActiveTab();
        }
        else
        {
            System.Windows.MessageBox.Show("Could not move item to Recycle Bin.", "Delete Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), overwrite: false);
        }
        foreach (var dir in Directory.GetDirectories(sourceDir))
        {
            CopyDirectoryRecursive(dir, Path.Combine(destDir, Path.GetFileName(dir)));
        }
    }

    private static string? PromptForText(string title, string label, string initialValue)
    {
        var dlg = new Window
        {
            Title = title,
            Width = 380,
            Height = 165,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ResizeMode = ResizeMode.NoResize
        };
        dlg.SetResourceReference(BackgroundProperty, "Md3Surface");

        var sp = new StackPanel { Margin = new Thickness(18) };
        sp.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 8) }.WithResource(TextBlock.ForegroundProperty, "Md3OnSurface"));
        var tb = new TextBox { Text = initialValue, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 14) };
        sp.Children.Add(tb);

        var btns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var ok = new Button { Content = "OK", Width = 80, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        ok.Click += (_, _) => { dlg.DialogResult = true; dlg.Close(); };
        var cancel = new Button { Content = "Cancel", Width = 80, IsCancel = true };
        btns.Children.Add(ok);
        btns.Children.Add(cancel);
        sp.Children.Add(btns);
        dlg.Content = sp;

        return dlg.ShowDialog() == true ? tb.Text.Trim() : null;
    }

    private static bool MoveToRecycleBin(string path)
    {
        var op = new SHFILEOPSTRUCT
        {
            wFunc = 0x0003, // FO_DELETE
            pFrom = path + "\0\0",
            fFlags = 0x0040 | 0x0010 // FOF_ALLOWUNDO | FOF_NOCONFIRMATION (we already prompted)
        };
        return SHFileOperation(ref op) == 0;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public nint hwnd;
        public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pTo;
        public ushort fFlags;
        public bool fAnyOperationsAborted;
        public nint hNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT FileOp);

    private void NewTab_Click(object sender, RoutedEventArgs e)
    {
        _tabs.Add(new ExplorerTab { Location = HomeToken });
        _activeTabIndex = _tabs.Count - 1;
        RefreshActiveTab();
    }

    private void CloseTab(int idx)
    {
        if (_tabs.Count <= 1) return;
        _tabs.RemoveAt(idx);
        _activeTabIndex = Math.Clamp(_activeTabIndex, 0, _tabs.Count - 1);
        RefreshActiveTab();
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveTab.BackStack.Count == 0) return;
        ActiveTab.ForwardStack.Push(ActiveTab.Location);
        ActiveTab.Location = ActiveTab.BackStack.Pop();
        RefreshActiveTab();
    }

    private void Forward_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveTab.ForwardStack.Count == 0) return;
        ActiveTab.BackStack.Push(ActiveTab.Location);
        ActiveTab.Location = ActiveTab.ForwardStack.Pop();
        RefreshActiveTab();
    }

    private void Up_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveTab.Location == HomeToken) return;
        var parent = Directory.GetParent(ActiveTab.Location);
        NavigateTo(parent?.FullName ?? HomeToken);
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: FrameworkElement icon })
        {
            Md3Animations.AnimateIconSpinPop(icon, 360);
        }
        RefreshActiveTab();
    }

    private void ExplorerSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(ExplorerSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (ActiveTab.Location == HomeToken) RenderHomeView();
        else RenderFolderItems();
    }

    private void SortToggle_Click(object sender, RoutedEventArgs e)
    {
        _sortByDate = !_sortByDate;
        SortToggleButton.Content = _sortByDate ? "Sort: Date" : "Sort: Name";
        RefreshActiveTab();
    }

    private void ViewToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe) Md3Animations.AnimatePopBounce(fe, 1.07);
        _gridView = !_gridView;
        ViewToggleButton.Content = _gridView ? "View: Grid" : "View: List";
        if (ActiveTab.Location != HomeToken) RenderFolderItems();
    }

    private void OpenNativeExplorer_Click(object sender, RoutedEventArgs e)
    {
        SystemControlService.OpenNativeExplorer(ActiveTab.Location == HomeToken ? null : ActiveTab.Location);
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

internal static class FrameworkElementExtensions
{
    public static T WithResource<T>(this T element, DependencyProperty property, object resourceKey) where T : FrameworkElement
    {
        element.SetResourceReference(property, resourceKey);
        return element;
    }
}
