using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Win11Md3.Models;
using Win11Md3.Services;

namespace Win11Md3.Windows;

public partial class TaskSwitcherWindow : Window
{
    private readonly RunningWindowsService _runningWindows;

    public TaskSwitcherWindow(RunningWindowsService runningWindows)
    {
        _runningWindows = runningWindows;
        InitializeComponent();
        SourceInitialized += (_, _) => WindowHelper.ConfigureAsFloatingShellBar(this, noActivate: false);
    }

    public void ShowAtMonitor(MonitorInfo monitor)
    {
        RebuildList();
        UpdateLayout();

        Show();
        double s = monitor.DpiScale;
        WindowHelper.PlaceWindowPhysical(this, monitor, (pxW, pxH) =>
        {
            int x = monitor.PhysicalBounds.Left + (int)Math.Round((monitor.PhysicalBounds.Width - pxW) / 2.0);
            int y = monitor.PhysicalBounds.Bottom - (int)Math.Round(pxH) - (int)Math.Round(44 * s);
            return (x, y);
        });
        Activate();
        Theme.Md3Animations.AnimateFlyoutOpen(PanelRoot, slideOffsetY: 26);
        Theme.Md3Animations.AnimateStaggeredChildren(WindowsListPanel, staggerMs: 22, offsetY: 10, maxAnimated: 10);
    }

    public void HideAnimated()
    {
        Theme.Md3Animations.AnimateFlyoutClose(this, PanelRoot);
    }

    private void RebuildList()
    {
        WindowsListPanel.Children.Clear();
        var list = _runningWindows.GetRunningWindows();

        if (list.Count == 0)
        {
            WindowsListPanel.Children.Add(new TextBlock
            {
                Text = "No other open application windows detected.",
                Style = (Style)FindResource("Md3BodyMedium"),
                Margin = new Thickness(4, 8, 4, 8)
            });
            return;
        }

        foreach (var win in list)
        {
            WindowsListPanel.Children.Add(CreateWindowRow(win));
        }
    }

    private UIElement CreateWindowRow(RunningWindowInfo win)
    {
        var row = new Grid { Height = 48, Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (win.Icon is not null)
        {
            content.Children.Add(new Image { Source = win.Icon, Width = 22, Height = 22, Margin = new Thickness(0, 0, 12, 0) });
        }

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock
        {
            Text = win.Title,
            FontSize = 13,
            FontWeight = win.IsForeground ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 360
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSurface");

        var proc = new TextBlock
        {
            Text = win.IsMinimized ? $"{win.ProcessName} • Minimized" : win.ProcessName,
            FontSize = 11
        };
        proc.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSurfaceVariant");

        textStack.Children.Add(title);
        textStack.Children.Add(proc);
        content.Children.Add(textStack);

        var focusBtn = new Button
        {
            Style = (Style)FindResource("Md3SubtleTileButton"),
            Padding = new Thickness(10, 4, 10, 4),
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
            Content = content
        };
        focusBtn.Click += (_, _) =>
        {
            Hide();
            RunningWindowsService.ActivateWindow(win.Hwnd);
        };
        Grid.SetColumn(focusBtn, 0);
        row.Children.Add(focusBtn);

        var closeBtn = new Button
        {
            Style = (Style)FindResource("Md3IconButton"),
            Width = 32,
            Height = 32,
            ToolTip = "Close window",
            Content = new TextBlock
            {
                Text = "\uE711",
                FontFamily = (System.Windows.Media.FontFamily)FindResource("Md3IconFontFamily"),
                FontSize = 10
            }
        };
        closeBtn.Click += (_, _) =>
        {
            RunningWindowsService.CloseWindow(win.Hwnd);
            Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(250);
                RebuildList();
            });
        };
        Grid.SetColumn(closeBtn, 1);
        row.Children.Add(closeBtn);

        return row;
    }

    private void OpenNativeTaskView_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        SystemControlService.OpenWindowsTaskView();
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) HideAnimated();
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (IsVisible) HideAnimated();
    }
}
