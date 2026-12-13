using System.Windows;
using System.Windows.Controls;
using Win11Md3.Navigation;
using Win11Md3.Theme;

namespace Win11Md3.Views;

public partial class HomeView : UserControl
{
    private readonly NavigationService _navigation;

    public HomeView(NavigationService navigation)
    {
        _navigation = navigation;
        InitializeComponent();
    }

    private void OpenWorkspace_Click(object sender, RoutedEventArgs e)
    {
        _navigation.Navigate("workspace");
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        _navigation.Navigate("settings");
    }

    private void ToggleTheme_Click(object sender, RoutedEventArgs e)
    {
        Md3ThemeManager.ToggleMode();
    }
}
