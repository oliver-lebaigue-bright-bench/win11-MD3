using System.Collections.ObjectModel;
using System.Windows.Controls;

namespace Win11Md3.Navigation;

public sealed class NavigationService : ObservableObject
{
    private readonly Dictionary<string, UserControl> _viewCache = new(StringComparer.OrdinalIgnoreCase);
    private NavigationItem? _selectedItem;
    private UserControl? _currentView;

    public ObservableCollection<NavigationItem> Items { get; } = [];

    public NavigationItem? SelectedItem
    {
        get => _selectedItem;
        private set => SetProperty(ref _selectedItem, value);
    }

    public UserControl? CurrentView
    {
        get => _currentView;
        private set => SetProperty(ref _currentView, value);
    }

    public void Register(NavigationItem item)
    {
        Items.Add(item);
    }

    public void Navigate(string key)
    {
        var item = Items.FirstOrDefault(i => string.Equals(i.Key, key, StringComparison.OrdinalIgnoreCase));
        if (item is null)
        {
            return;
        }

        if (!_viewCache.TryGetValue(item.Key, out var view))
        {
            view = item.CreateView();
            _viewCache[item.Key] = view;
        }

        SelectedItem = item;
        CurrentView = view;
    }
}
