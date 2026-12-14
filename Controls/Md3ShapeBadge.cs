using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Win11Md3.Theme;

namespace Win11Md3.Controls;

/// <summary>
/// Reusable Material 3 Expressive shape surface container.
/// Renders any <see cref="Md3ShapeKind"/> (Sunny, Cookie4/6/7/9/12, Clover4Leaf, Squircle,
/// Flower, Gem, Arch, etc.) with optional content clipping and subtle M3 spring hover rotation.
/// </summary>
public sealed class Md3ShapeBadge : ContentControl
{
    public static readonly DependencyProperty ShapeKindProperty =
        DependencyProperty.Register(nameof(ShapeKind), typeof(Md3ShapeKind), typeof(Md3ShapeBadge),
            new PropertyMetadata(Md3ShapeKind.Squircle, OnShapeVisualChanged));

    public static readonly DependencyProperty FillProperty =
        DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(Md3ShapeBadge),
            new PropertyMetadata(Brushes.Transparent, OnShapeVisualChanged));

    public static readonly DependencyProperty StrokeProperty =
        DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(Md3ShapeBadge),
            new PropertyMetadata(null, OnShapeVisualChanged));

    public static readonly DependencyProperty StrokeThicknessProperty =
        DependencyProperty.Register(nameof(StrokeThickness), typeof(double), typeof(Md3ShapeBadge),
            new PropertyMetadata(0.0, OnShapeVisualChanged));

    public static readonly DependencyProperty ShapeRotationProperty =
        DependencyProperty.Register(nameof(ShapeRotation), typeof(double), typeof(Md3ShapeBadge),
            new PropertyMetadata(0.0, OnRotationChanged));

    public static readonly DependencyProperty HoverRotateDegreesProperty =
        DependencyProperty.Register(nameof(HoverRotateDegrees), typeof(double), typeof(Md3ShapeBadge),
            new PropertyMetadata(0.0));

    public static readonly DependencyProperty ClipContentProperty =
        DependencyProperty.Register(nameof(ClipContent), typeof(bool), typeof(Md3ShapeBadge),
            new PropertyMetadata(false, OnClipChanged));

    public Md3ShapeKind ShapeKind
    {
        get => (Md3ShapeKind)GetValue(ShapeKindProperty);
        set => SetValue(ShapeKindProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Brush? Stroke
    {
        get => (Brush?)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public double StrokeThickness
    {
        get => (double)GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public double ShapeRotation
    {
        get => (double)GetValue(ShapeRotationProperty);
        set => SetValue(ShapeRotationProperty, value);
    }

    public double HoverRotateDegrees
    {
        get => (double)GetValue(HoverRotateDegreesProperty);
        set => SetValue(HoverRotateDegreesProperty, value);
    }

    public bool ClipContent
    {
        get => (bool)GetValue(ClipContentProperty);
        set => SetValue(ClipContentProperty, value);
    }

    private readonly Path _shapePath;
    private readonly RotateTransform _shapeRotateTransform;
    private readonly ContentPresenter _presenter;
    private readonly Grid _root;

    public Md3ShapeBadge()
    {
        Focusable = false;
        HorizontalContentAlignment = HorizontalAlignment.Center;
        VerticalContentAlignment = VerticalAlignment.Center;

        _shapeRotateTransform = new RotateTransform(0);
        _shapePath = new Path
        {
            Stretch = Stretch.Uniform,
            Data = Md3Shapes.GetUnitGeometry(ShapeKind),
            Fill = Fill,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _shapeRotateTransform,
            IsHitTestVisible = false
        };

        _presenter = new ContentPresenter
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };

        _root = new Grid();
        _root.Children.Add(_shapePath);
        _root.Children.Add(_presenter);

        Template = BuildControlTemplate();
        SizeChanged += (_, _) => UpdateClip();
        MouseEnter += (_, _) => AnimateHoverRotation(entering: true);
        MouseLeave += (_, _) => AnimateHoverRotation(entering: false);
    }

    private ControlTemplate BuildControlTemplate()
    {
        var template = new ControlTemplate(typeof(Md3ShapeBadge));
        var factory = new FrameworkElementFactory(typeof(Grid));
        factory.Name = "PART_Host";
        template.VisualTree = factory;
        return template;
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("PART_Host") is Grid host)
        {
            if (_root.Parent is Panel oldParent)
            {
                oldParent.Children.Remove(_root);
            }
            host.Children.Clear();
            host.Children.Add(_root);
        }

        SyncShapeVisuals();
        UpdatePresenterBinding();
        UpdateClip();
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        _presenter.Content = newContent;
        UpdatePresenterBinding();
    }

    private void UpdatePresenterBinding()
    {
        _presenter.Margin = Padding;
        _presenter.HorizontalAlignment = ClipContent ? HorizontalAlignment.Stretch : HorizontalContentAlignment;
        _presenter.VerticalAlignment = ClipContent ? VerticalAlignment.Stretch : VerticalContentAlignment;
        _presenter.RenderTransformOrigin = new Point(0.5, 0.5);
        _presenter.RenderTransform = ClipContent ? _shapeRotateTransform : Transform.Identity;
    }

    private void SyncShapeVisuals()
    {
        _shapePath.Data = Md3Shapes.GetUnitGeometry(ShapeKind);
        _shapePath.Fill = Fill;
        _shapePath.Stroke = Stroke;
        _shapePath.StrokeThickness = StrokeThickness;
        _shapePath.Stretch = ClipContent ? Stretch.Fill : Stretch.Uniform;
        _shapeRotateTransform.Angle = ShapeRotation;
    }

    private void UpdateClip()
    {
        if (!ClipContent || ActualWidth <= 0 || ActualHeight <= 0)
        {
            _presenter.Clip = null;
            return;
        }

        _presenter.Clip = Md3Shapes.GetScaledGeometry(ShapeKind, ActualWidth, ActualHeight);
    }

    private void AnimateHoverRotation(bool entering)
    {
        if (Math.Abs(HoverRotateDegrees) < 0.1 || !Md3Animations.IsMotionEnabled)
        {
            return;
        }

        double target = entering ? ShapeRotation + HoverRotateDegrees : ShapeRotation;
        var anim = new DoubleAnimation(target, TimeSpan.FromMilliseconds(entering ? 320 : 240))
        {
            EasingFunction = entering
                ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 }
                : new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        _shapeRotateTransform.BeginAnimation(RotateTransform.AngleProperty, anim);
    }

    private static void OnShapeVisualChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Md3ShapeBadge badge)
        {
            badge.SyncShapeVisuals();
            badge.UpdateClip();
        }
    }

    private static void OnRotationChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Md3ShapeBadge badge)
        {
            badge._shapeRotateTransform.BeginAnimation(RotateTransform.AngleProperty, null);
            badge._shapeRotateTransform.Angle = badge.ShapeRotation;
        }
    }

    private static void OnClipChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Md3ShapeBadge badge)
        {
            badge.UpdatePresenterBinding();
            badge.SyncShapeVisuals();
            badge.UpdateClip();
        }
    }
}
