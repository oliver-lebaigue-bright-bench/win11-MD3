using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Win11Md3.Navigation;
using Win11Md3.Theme;
using Win11Md3.Views;

namespace Win11Md3;

public partial class MainWindow : Window
{
    private readonly NavigationService _navigation = new();
    private readonly Dictionary<string, RadioButton> _navButtons = new(StringComparer.OrdinalIgnoreCase);

    public MainWindow()
    {
        InitializeComponent();

        SourceInitialized += (_, _) => Md3ThemeManager.ApplyWindowAttributes(this);
        StateChanged += OnWindowStateChanged;
        Md3ThemeManager.ThemeChanged += OnThemeChanged;
        Closed += (_, _) => Md3ThemeManager.ThemeChanged -= OnThemeChanged;

        RegisterDestinations();
        BuildNavigationRail();
        _navigation.PropertyChanged += OnNavigationPropertyChanged;

        UpdateThemeIcon();
        _navigation.Navigate("home");
    }

    private void RegisterDestinations()
    {
        _navigation.Register(new NavigationItem
        {
            Key = "home",
            Label = "Home",
            Icon = (Geometry)Application.Current.FindResource("IconHome"),
            CreateView = () => new HomeView(_navigation)
        });

        _navigation.Register(new NavigationItem
        {
            Key = "workspace",
            Label = "Workspace",
            Icon = (Geometry)Application.Current.FindResource("IconWorkspace"),
            CreateView = () => new WorkspaceView()
        });

        _navigation.Register(new NavigationItem
        {
            Key = "settings",
            Label = "Settings",
            Icon = (Geometry)Application.Current.FindResource("IconSettings"),
            CreateView = () => new SettingsView()
        });
    }

    private void BuildNavigationRail()
    {
        var navStyle = (Style)Application.Current.FindResource("Md3NavRailItem");

        foreach (var item in _navigation.Items)
        {
            var button = new RadioButton
            {
                Style = navStyle,
                Content = item.Label,
                Tag = item.Icon
            };

            button.Click += (_, _) => _navigation.Navigate(item.Key);
            _navButtons[item.Key] = button;
            NavRailItemsPanel.Children.Add(button);
        }
    }

    private void OnNavigationPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NavigationService.SelectedItem) && _navigation.SelectedItem is not null)
        {
            if (_navButtons.TryGetValue(_navigation.SelectedItem.Key, out var button))
            {
                button.IsChecked = true;
            }
        }

        if (e.PropertyName == nameof(NavigationService.CurrentView) && _navigation.CurrentView is not null)
        {
            PageHost.Content = _navigation.CurrentView;
            AnimatePageEntrance();
        }
    }

    private void AnimatePageEntrance()
    {
        var fade = new DoubleAnimation
        {
            From = 0.0,
            To = 1.0,
            Duration = TimeSpan.FromMilliseconds(150),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        PageHost.BeginAnimation(OpacityProperty, fade);
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        UpdateThemeIcon();
    }

    private void UpdateThemeIcon()
    {
        var iconKey = Md3ThemeManager.CurrentMode == Md3ThemeMode.Dark ? "IconLightMode" : "IconDarkMode";
        ThemeToggleIcon.Data = (Geometry)Application.Current.FindResource(iconKey);
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            RootGrid.Margin = new Thickness(7);
            MaximizeIconPath.Data = (Geometry)Application.Current.FindResource("IconRestore");
        }
        else
        {
            RootGrid.Margin = new Thickness(0);
            MaximizeIconPath.Data = (Geometry)Application.Current.FindResource("IconMaximize");
        }
    }

    private void FabButton_Click(object sender, RoutedEventArgs e)
    {
        _navigation.Navigate("workspace");
    }

    private void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
    {
        Md3ThemeManager.ToggleMode();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
