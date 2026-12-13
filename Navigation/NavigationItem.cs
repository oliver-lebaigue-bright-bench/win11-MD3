using System.Windows.Controls;
using System.Windows.Media;

namespace Win11Md3.Navigation;

public sealed class NavigationItem
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public required Geometry Icon { get; init; }
    public required Func<UserControl> CreateView { get; init; }
}
