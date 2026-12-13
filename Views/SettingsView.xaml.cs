using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Win11Md3.Theme;

namespace Win11Md3.Views;

public partial class SettingsView : UserControl
{
    private bool _syncing;

    public SettingsView()
    {
        InitializeComponent();
        BuildPaletteChips();
        Loaded += (_, _) =>
        {
            Md3ThemeManager.ThemeChanged += OnThemeChanged;
            SyncWithTheme();
        };
        Unloaded += (_, _) => Md3ThemeManager.ThemeChanged -= OnThemeChanged;
    }

    private void BuildPaletteChips()
    {
        var chipStyle = (Style)Application.Current.FindResource("Md3FilterChip");

        foreach (var preset in Enum.GetValues<Md3PalettePreset>())
        {
            var swatch = new Ellipse
            {
                Width = 14,
                Height = 14,
                Fill = Md3ColorTokens.BrushFromHex(Md3ColorTokens.GetSeedSwatchHex(preset)),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            var label = new TextBlock
            {
                Text = Md3ColorTokens.GetDisplayName(preset),
                VerticalAlignment = VerticalAlignment.Center
            };

            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(swatch);
            content.Children.Add(label);

            var chip = new RadioButton
            {
                GroupName = "PalettePresetGroup",
                Style = chipStyle,
                Content = content,
                Tag = preset,
                Margin = new Thickness(0, 0, 10, 10),
                IsChecked = preset == Md3ThemeManager.CurrentPreset
            };

            chip.Checked += (_, _) =>
            {
                if (!_syncing)
                {
                    Md3ThemeManager.SetPreset(preset);
                }
            };

            PaletteChipsPanel.Children.Add(chip);
        }
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        SyncWithTheme();
    }

    private void SyncWithTheme()
    {
        _syncing = true;
        DarkModeSwitch.IsChecked = Md3ThemeManager.CurrentMode == Md3ThemeMode.Dark;

        foreach (var child in PaletteChipsPanel.Children.OfType<RadioButton>())
        {
            if (child.Tag is Md3PalettePreset preset)
            {
                child.IsChecked = preset == Md3ThemeManager.CurrentPreset;
            }
        }

        _syncing = false;
    }

    private void DarkModeSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncing)
        {
            return;
        }

        var mode = DarkModeSwitch.IsChecked == true ? Md3ThemeMode.Dark : Md3ThemeMode.Light;
        Md3ThemeManager.ApplyTheme(mode, Md3ThemeManager.CurrentPreset);
    }
}
