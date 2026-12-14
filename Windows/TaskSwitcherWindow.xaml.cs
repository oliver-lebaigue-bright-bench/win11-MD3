using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Win11Md3.Models;
using Win11Md3.Services;

namespace Win11Md3.Windows;

public partial class TaskSwitcherWindow : Window
{
    private readonly RunningWindowsService _runningWindows;
    private string _lastEdge = "Bottom";

    public TaskSwitcherWindow(RunningWindowsService runningWindows)
    {
        _runningWindows = runningWindows;
        InitializeComponent();
        SourceInitialized += (_, _) => WindowHelper.ConfigureAsFloatingShellBar(this, noActivate: false);
    }

    public void ShowAtMonitor(MonitorInfo monitor, Models.TaskbarLayoutSettings? layout = null)
    {
        RebuildList();
        UpdateLayout();

        bool isTop = layout?.Position == "Top";
        _lastEdge = layout?.Position ?? "Bottom";
        bool isVertical = layout?.IsVertical == true;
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

            int x = layout?.DockAlignment switch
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
        Theme.Md3Animations.AnimateFlyoutOpenDirectional(PanelRoot, _lastEdge);
        Theme.Md3Animations.AnimateStaggeredChildren(WindowsListPanel, staggerMs: 22, offsetY: isTop ? -10 : 10, maxAnimated: 10);
    }

    public void HideAnimated()
    {
        Theme.Md3Animations.AnimateFlyoutCloseDirectional(this, PanelRoot, _lastEdge);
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

        for (int i = 0; i < list.Count; i++)
        {
            WindowsListPanel.Children.Add(CreateWindowRow(list[i], isFirst: i == 0, isLast: i == list.Count - 1));
        }
    }

    private UIElement CreateWindowRow(RunningWindowInfo win, bool isFirst, bool isLast)
    {
        double topR = isFirst ? 18 : 6;
        double botR = isLast ? 18 : 6;

        var card = new Border
        {
            CornerRadius = new CornerRadius(topR, topR, botR, botR),
            Margin = new Thickness(0, 0, 0, isLast ? 0 : 3),
            Padding = new Thickness(6, 4, 6, 4)
        };
        card.SetResourceReference(Border.BackgroundProperty, win.IsForeground ? "Md3PrimaryContainer" : "Md3SurfaceContainerHigh");

        var row = new Grid { Height = 46 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        // M3 Expressive Squircle / Cookie7 icon frame
        var iconFrame = new Controls.Md3ShapeBadge
        {
            Width = 34,
            Height = 34,
            ShapeKind = win.IsForeground ? Theme.Md3ShapeKind.Cookie7 : Theme.Md3ShapeKind.Squircle,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        iconFrame.SetResourceReference(Controls.Md3ShapeBadge.FillProperty, win.IsForeground ? "Md3SurfaceContainerLowest" : "Md3SurfaceContainerHighest");
        if (win.Icon is not null)
        {
            iconFrame.Content = new Image { Source = win.Icon, Width = 20, Height = 20 };
        }
        else
        {
            var fallback = new TextBlock
            {
                Text = win.ProcessName.Length > 0 ? win.ProcessName[..1].ToUpperInvariant() : "W",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            };
            fallback.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSurface");
            iconFrame.Content = fallback;
        }
        content.Children.Add(iconFrame);

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock
        {
            Text = win.Title,
            FontSize = 13,
            FontWeight = win.IsForeground ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 340
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, win.IsForeground ? "Md3OnPrimaryContainer" : "Md3OnSurface");

        var proc = new TextBlock
        {
            Text = win.IsMinimized ? $"{win.ProcessName} • Minimized" : win.ProcessName,
            FontSize = 11
        };
        proc.SetResourceReference(TextBlock.ForegroundProperty, win.IsForeground ? "Md3OnPrimaryContainer" : "Md3OnSurfaceVariant");

        textStack.Children.Add(title);
        textStack.Children.Add(proc);
        content.Children.Add(textStack);

        var focusBtn = new Button
        {
            Style = (Style)FindResource("Md3SubtleTileButton"),
            Padding = new Thickness(6, 4, 10, 4),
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

        card.Child = row;
        return card;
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
