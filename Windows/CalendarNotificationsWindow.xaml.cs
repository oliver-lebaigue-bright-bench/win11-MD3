using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Win11Md3.Services;

namespace Win11Md3.Windows;

public partial class CalendarNotificationsWindow : Window
{
    private readonly List<(string Title, string Detail, DateTime Time)> _companionNotices = [];
    private DateTime _displayedMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private string _lastEdge = "Bottom";
    private int _focusMinutes = 30;
    private TimeSpan _focusRemaining;
    private bool _focusRunning;
    private readonly DispatcherTimer _focusTimer;

    public CalendarNotificationsWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowHelper.ConfigureAsFloatingShellBar(this, noActivate: false);

        _focusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _focusTimer.Tick += OnFocusTick;

        PushNotice("Windows 11 MD3 active", "System app notifications open via Windows Center (Win+N).");
    }

    public void PushNotice(string title, string detail)
    {
        _companionNotices.Insert(0, (title, detail, DateTime.Now));
        if (_companionNotices.Count > 3) _companionNotices.RemoveAt(_companionNotices.Count - 1);
        Dispatcher.Invoke(RebuildNotifications);
    }

    public void ShowAtMonitor(MonitorInfo monitor, Models.TaskbarLayoutSettings? layout = null)
    {
        FullDateHeader.Text = DateTime.Now.ToString("dddd, MMMM d");
        RebuildCalendar();
        RebuildNotifications();
        UpdateLayout();

        bool isTop = layout?.Position == "Top";
        _lastEdge = layout?.Position ?? "Bottom";
        bool isVertical = layout?.IsVertical == true;
        bool traySwapped = layout?.SwapSidePills == true;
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
                int vy = traySwapped
                    ? monitor.PhysicalBounds.Top
                    : monitor.PhysicalBounds.Bottom - (int)Math.Round(pxH);
                return (vx, vy);
            }

            int x = traySwapped
                ? monitor.PhysicalBounds.Left
                : monitor.PhysicalBounds.Right - (int)Math.Round(pxW);
            int y = isTop
                ? monitor.PhysicalBounds.Top + (int)Math.Round(clearanceDip * s)
                : monitor.PhysicalBounds.Bottom - (int)Math.Round(pxH) - (int)Math.Round(clearanceDip * s);
            return (x, y);
        });
        Activate();
        Theme.Md3Animations.AnimateFlyoutOpenDirectional(CalendarCard, _lastEdge, delayMs: 0);
        Theme.Md3Animations.AnimateFlyoutOpenDirectional(NotificationsCard, _lastEdge, delayMs: 55);
    }

    public void HideAnimated()
    {
        Theme.Md3Animations.AnimateFlyoutCloseDirectional(this, PanelStack, _lastEdge);
    }

    private void RebuildNotifications()
    {
        NotificationsListPanel.Children.Clear();
        int count = _companionNotices.Count;
        for (int i = 0; i < count; i++)
        {
            var notice = _companionNotices[i];
            bool isFirst = i == 0;
            bool isLast = i == count - 1;
            double topR = isFirst ? 16 : 6;
            double botR = isLast ? 16 : 6;

            var card = new Border
            {
                CornerRadius = new CornerRadius(topR, topR, botR, botR),
                Padding = new Thickness(10, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, isLast ? 0 : 3)
            };
            card.SetResourceReference(Border.BackgroundProperty, "Md3SurfaceContainerHigh");

            var outer = new Grid();
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var badge = new Controls.Md3ShapeBadge
            {
                Width = 28,
                Height = 28,
                ShapeKind = i % 2 == 0 ? Theme.Md3ShapeKind.Cookie7 : Theme.Md3ShapeKind.Squircle,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.SetResourceReference(Controls.Md3ShapeBadge.FillProperty, i == 0 ? "Md3PrimaryContainer" : "Md3SecondaryContainer");
            var glyph = new TextBlock
            {
                Text = "\uEA8F",
                FontFamily = (System.Windows.Media.FontFamily)FindResource("Md3IconFontFamily"),
                FontSize = 12,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            glyph.SetResourceReference(TextBlock.ForegroundProperty, i == 0 ? "Md3OnPrimaryContainer" : "Md3OnSecondaryContainer");
            badge.Content = glyph;
            Grid.SetColumn(badge, 0);
            outer.Children.Add(badge);

            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var top = new Grid();
            var title = new TextBlock
            {
                Text = notice.Title,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSurface");
            var time = new TextBlock
            {
                Text = notice.Time.ToString("h:mm tt"),
                FontSize = 11,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right
            };
            time.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSurfaceVariant");
            top.Children.Add(title);
            top.Children.Add(time);

            var body = new TextBlock
            {
                Text = notice.Detail,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            };
            body.SetResourceReference(TextBlock.ForegroundProperty, "Md3OnSurfaceVariant");

            sp.Children.Add(top);
            sp.Children.Add(body);
            Grid.SetColumn(sp, 1);
            outer.Children.Add(sp);
            card.Child = outer;
            NotificationsListPanel.Children.Add(card);
        }
    }

    private void RebuildCalendar()
    {
        MonthYearHeader.Text = _displayedMonth.ToString("MMMM yyyy");
        CalendarDaysGrid.Children.Clear();

        var firstOfMonth = new DateTime(_displayedMonth.Year, _displayedMonth.Month, 1);
        int startOffset = (int)firstOfMonth.DayOfWeek;
        var cursor = firstOfMonth.AddDays(-startOffset);
        var today = DateTime.Today;

        for (int i = 0; i < 42; i++)
        {
            bool isCurrentMonth = cursor.Month == _displayedMonth.Month;
            bool isToday = cursor.Date == today;

            var txt = new TextBlock
            {
                Text = cursor.Day.ToString(),
                FontSize = 13,
                FontWeight = isToday ? FontWeights.SemiBold : FontWeights.Normal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = isCurrentMonth || isToday ? 1.0 : 0.45
            };
            txt.SetResourceReference(TextBlock.ForegroundProperty, isToday ? "Md3OnPrimary" : "Md3OnSurface");

            if (isToday)
            {
                // Iconic M3 Expressive Cookie9 scalloped badge highlighting today's date
                var todayBadge = new Controls.Md3ShapeBadge
                {
                    Width = 36,
                    Height = 36,
                    ShapeKind = Theme.Md3ShapeKind.Cookie9,
                    HoverRotateDegrees = 20,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 2),
                    ToolTip = $"Today • {today:dddd, MMMM d}",
                    Content = txt
                };
                todayBadge.SetResourceReference(Controls.Md3ShapeBadge.FillProperty, "Md3Primary");
                CalendarDaysGrid.Children.Add(todayBadge);
            }
            else
            {
                var cell = new Border
                {
                    Width = 36,
                    Height = 36,
                    CornerRadius = new CornerRadius(18),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 2),
                    Child = txt
                };
                CalendarDaysGrid.Children.Add(cell);
            }

            cursor = cursor.AddDays(1);
        }
    }

    private void OnFocusTick(object? sender, EventArgs e)
    {
        _focusRemaining = _focusRemaining.Subtract(TimeSpan.FromSeconds(1));
        if (_focusRemaining <= TimeSpan.Zero)
        {
            _focusTimer.Stop();
            _focusRunning = false;
            FocusButtonIcon.Text = "\uE768";
            FocusButtonText.Text = "Focus";
            FocusDurationText.Text = $"{_focusMinutes} mins";
            PushNotice("Focus session complete", $"Completed {_focusMinutes} minute focus timer.");
            return;
        }

        FocusDurationText.Text = $"{(int)_focusRemaining.TotalMinutes:D2}:{_focusRemaining.Seconds:D2}";
    }

    private void PrevMonth_Click(object sender, RoutedEventArgs e)
    {
        _displayedMonth = _displayedMonth.AddMonths(-1);
        RebuildCalendar();
        Theme.Md3Animations.AnimateViewSlideIn(CalendarDaysGrid, fromX: -20);
    }

    private void NextMonth_Click(object sender, RoutedEventArgs e)
    {
        _displayedMonth = _displayedMonth.AddMonths(1);
        RebuildCalendar();
        Theme.Md3Animations.AnimateViewSlideIn(CalendarDaysGrid, fromX: 20);
    }

    private void TodayButton_Click(object sender, RoutedEventArgs e)
    {
        _displayedMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        RebuildCalendar();
        Theme.Md3Animations.AnimatePopBounce(CalendarDaysGrid, 1.03);
    }

    private void DecreaseFocus_Click(object sender, RoutedEventArgs e)
    {
        if (_focusRunning) return;
        _focusMinutes = Math.Max(5, _focusMinutes - 5);
        FocusDurationText.Text = $"{_focusMinutes} mins";
    }

    private void IncreaseFocus_Click(object sender, RoutedEventArgs e)
    {
        if (_focusRunning) return;
        _focusMinutes = Math.Min(120, _focusMinutes + 5);
        FocusDurationText.Text = $"{_focusMinutes} mins";
    }

    private void FocusStart_Click(object sender, RoutedEventArgs e)
    {
        Theme.Md3Animations.AnimatePopBounce(FocusStartButton, 1.12);
        if (_focusRunning)
        {
            _focusTimer.Stop();
            _focusRunning = false;
            FocusButtonIcon.Text = "\uE768";
            FocusButtonText.Text = "Focus";
            FocusDurationText.Text = $"{_focusMinutes} mins";
        }
        else
        {
            _focusRemaining = TimeSpan.FromMinutes(_focusMinutes);
            _focusRunning = true;
            FocusButtonIcon.Text = "\uE71A";
            FocusButtonText.Text = "Stop";
            FocusDurationText.Text = $"{(int)_focusRemaining.TotalMinutes:D2}:{_focusRemaining.Seconds:D2}";
            _focusTimer.Start();
        }
    }

    private void OpenWindowsNotifications_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        SystemControlService.OpenWindowsNotifications();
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
