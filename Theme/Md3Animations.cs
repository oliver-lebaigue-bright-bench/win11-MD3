using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Win11Md3.Theme;

/// <summary>
/// Material 3 Expressive spring motion helpers for playful, responsive micro-interactions.
/// Automatically respects both the app's ReducedMotion setting and Windows' ClientAreaAnimation preference.
/// </summary>
public static class Md3Animations
{
    public static bool ReducedMotionOverride { get; set; }

    public static bool IsMotionEnabled =>
        !ReducedMotionOverride && SystemParameters.ClientAreaAnimation;

    public static BackEase ExpressiveSpringOut(double amplitude = 0.36) => new()
    {
        EasingMode = EasingMode.EaseOut,
        Amplitude = amplitude
    };

    public static CubicEase SnappyEaseOut() => new()
    {
        EasingMode = EasingMode.EaseOut
    };

    public static CubicEase SnappyEaseIn() => new()
    {
        EasingMode = EasingMode.EaseIn
    };

    /// <summary>
    /// Ensures the element has a TransformGroup containing ScaleTransform, RotateTransform, and TranslateTransform.
    /// </summary>
    public static (ScaleTransform Scale, RotateTransform Rotate, TranslateTransform Translate) EnsureTransforms(
        FrameworkElement element,
        Point? origin = null)
    {
        element.RenderTransformOrigin = origin ?? new Point(0.5, 0.5);

        if (element.RenderTransform is TransformGroup tg &&
            tg.Children.Count == 3 &&
            tg.Children[0] is ScaleTransform s &&
            tg.Children[1] is RotateTransform r &&
            tg.Children[2] is TranslateTransform t)
        {
            return (s, r, t);
        }

        var scale = new ScaleTransform(1, 1);
        var rotate = new RotateTransform(0);
        var translate = new TranslateTransform(0, 0);
        var group = new TransformGroup();
        group.Children.Add(scale);
        group.Children.Add(rotate);
        group.Children.Add(translate);
        element.RenderTransform = group;
        return (scale, rotate, translate);
    }

    /// <summary>
    /// Playful spring pop-up for the three floating taskbar pills on launch.
    /// </summary>
    public static void AnimateTaskbarPillEntrance(FrameworkElement pillRoot, int delayMs = 0)
    {
        if (!IsMotionEnabled)
        {
            pillRoot.Opacity = 1;
            return;
        }

        var (scale, _, translate) = EnsureTransforms(pillRoot, new Point(0.5, 1.0));
        var delay = TimeSpan.FromMilliseconds(delayMs);
        var dur = TimeSpan.FromMilliseconds(460);
        var spring = ExpressiveSpringOut(0.45);

        pillRoot.Opacity = 0;
        translate.Y = 36;
        scale.ScaleX = 0.88;
        scale.ScaleY = 0.88;

        pillRoot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { BeginTime = delay });
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(36, 0, dur) { BeginTime = delay, EasingFunction = spring });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.88, 1.0, dur) { BeginTime = delay, EasingFunction = spring });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.88, 1.0, dur) { BeginTime = delay, EasingFunction = spring });
    }

    /// <summary>
    /// Expressive Material 3 flyout entrance: springs up from the taskbar with gentle overshoot.
    /// </summary>
    public static void AnimateFlyoutOpen(FrameworkElement surface, double slideOffsetY = 26, int delayMs = 0)
    {
        if (!IsMotionEnabled)
        {
            surface.Opacity = 1;
            return;
        }

        var (scale, _, translate) = EnsureTransforms(surface, new Point(0.5, 0.92));
        var delay = TimeSpan.FromMilliseconds(delayMs);
        var spatialDur = TimeSpan.FromMilliseconds(360);
        var spring = ExpressiveSpringOut(0.32);

        surface.BeginAnimation(UIElement.OpacityProperty, null);
        translate.BeginAnimation(TranslateTransform.YProperty, null);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);

        surface.Opacity = 0;
        translate.Y = slideOffsetY;
        scale.ScaleX = 0.94;
        scale.ScaleY = 0.94;

        surface.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { BeginTime = delay });
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(slideOffsetY, 0, spatialDur) { BeginTime = delay, EasingFunction = spring });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, spatialDur) { BeginTime = delay, EasingFunction = spring });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, spatialDur) { BeginTime = delay, EasingFunction = spring });
    }

    /// <summary>
    /// Snappy reverse tuck-away animation before hiding a flyout window.
    /// </summary>
    public static void AnimateFlyoutClose(Window window, FrameworkElement surface, Action? onFinished = null)
    {
        if (!window.IsVisible)
        {
            onFinished?.Invoke();
            return;
        }

        if (!IsMotionEnabled)
        {
            window.Hide();
            onFinished?.Invoke();
            return;
        }

        var (scale, _, translate) = EnsureTransforms(surface, new Point(0.5, 0.92));
        var dur = TimeSpan.FromMilliseconds(135);
        var ease = SnappyEaseIn();

        var fade = new DoubleAnimation(surface.Opacity, 0, dur) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            window.Hide();
            // Reset transforms cleanly for next show
            surface.BeginAnimation(UIElement.OpacityProperty, null);
            surface.Opacity = 1;
            translate.BeginAnimation(TranslateTransform.YProperty, null);
            translate.Y = 0;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.ScaleX = 1;
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            scale.ScaleY = 1;
            onFinished?.Invoke();
        };

        surface.BeginAnimation(UIElement.OpacityProperty, fade);
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 16, dur) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.96, dur) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.96, dur) { EasingFunction = ease });
    }

    /// <summary>
    /// Playful squishy bounce when clicking a tile, toggle, or dock icon.
    /// </summary>
    public static void AnimatePopBounce(FrameworkElement target, double peakScale = 1.12)
    {
        if (!IsMotionEnabled) return;

        var (scale, _, _) = EnsureTransforms(target);

        var sx = new DoubleAnimationUsingKeyFrames();
        sx.KeyFrames.Add(new EasingDoubleKeyFrame(0.88, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(75)), SnappyEaseOut()));
        sx.KeyFrames.Add(new EasingDoubleKeyFrame(peakScale, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(185)), ExpressiveSpringOut(0.4)));
        sx.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(310)), SnappyEaseOut()));

        var sy = sx.Clone();
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
    }

    /// <summary>
    /// Joyful celebratory hop on a dock app icon when launching an application.
    /// </summary>
    public static void AnimateDockLaunchHop(FrameworkElement target)
    {
        if (!IsMotionEnabled) return;

        var (scale, _, translate) = EnsureTransforms(target, new Point(0.5, 1.0));

        var hopY = new DoubleAnimationUsingKeyFrames();
        hopY.KeyFrames.Add(new EasingDoubleKeyFrame(-10, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(130)), SnappyEaseOut()));
        hopY.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(270)), new BounceEase { Bounces = 2, Bounciness = 2.4, EasingMode = EasingMode.EaseOut }));

        var stretchY = new DoubleAnimationUsingKeyFrames();
        stretchY.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110)), SnappyEaseOut()));
        stretchY.KeyFrames.Add(new EasingDoubleKeyFrame(0.92, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(210)), SnappyEaseIn()));
        stretchY.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320)), ExpressiveSpringOut(0.35)));

        translate.BeginAnimation(TranslateTransform.YProperty, hopY);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, stretchY);
    }

    /// <summary>
    /// Playful Start button logo wiggle + pop when opening the Start Menu.
    /// </summary>
    public static void AnimateStartMarkWiggle(FrameworkElement mark)
    {
        if (!IsMotionEnabled) return;

        var (scale, rotate, _) = EnsureTransforms(mark);

        var rot = new DoubleAnimationUsingKeyFrames();
        rot.KeyFrames.Add(new EasingDoubleKeyFrame(-10, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90)), SnappyEaseOut()));
        rot.KeyFrames.Add(new EasingDoubleKeyFrame(7, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200)), ExpressiveSpringOut(0.45)));
        rot.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(340)), SnappyEaseOut()));

        var pop = new DoubleAnimationUsingKeyFrames();
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.16, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120)), ExpressiveSpringOut(0.4)));
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300)), SnappyEaseOut()));

        rotate.BeginAnimation(RotateTransform.AngleProperty, rot);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop.Clone());
    }

    /// <summary>
    /// Cascading spring wave for grids of tiles/cards (Start Menu pinned grid, Quick Access cards, etc.).
    /// </summary>
    public static void AnimateStaggeredChildren(Panel panel, int staggerMs = 16, double offsetY = 12, int maxAnimated = 24)
    {
        if (!IsMotionEnabled) return;

        int index = 0;
        foreach (UIElement child in panel.Children)
        {
            if (index >= maxAnimated) break;
            if (child is not FrameworkElement fe) continue;

            var (scale, _, translate) = EnsureTransforms(fe);
            var delay = TimeSpan.FromMilliseconds(index * staggerMs);
            var dur = TimeSpan.FromMilliseconds(280);
            var spring = ExpressiveSpringOut(0.35);

            fe.Opacity = 0;
            translate.Y = offsetY;
            scale.ScaleX = 0.92;
            scale.ScaleY = 0.92;

            fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)) { BeginTime = delay });
            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(offsetY, 0, dur) { BeginTime = delay, EasingFunction = spring });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1.0, dur) { BeginTime = delay, EasingFunction = spring });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1.0, dur) { BeginTime = delay, EasingFunction = spring });

            index++;
        }
    }

    /// <summary>
    /// Attaches expressive spring hover-pop and press-squish micro-interactions to any interactive tile/card.
    /// </summary>
    public static void AttachPlayfulHover(FrameworkElement target, double hoverScale = 1.06, double pressScale = 0.92, double hoverLiftY = -1.5)
    {
        var (scale, _, translate) = EnsureTransforms(target);

        void AnimateTo(double s, double y, double ms, IEasingFunction? ease)
        {
            if (!IsMotionEnabled)
            {
                scale.ScaleX = 1;
                scale.ScaleY = 1;
                translate.Y = 0;
                return;
            }
            var dur = TimeSpan.FromMilliseconds(ms);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(s, dur) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(s, dur) { EasingFunction = ease });
            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, dur) { EasingFunction = ease });
        }

        target.MouseEnter += (_, _) => AnimateTo(hoverScale, hoverLiftY, 200, ExpressiveSpringOut(0.5));
        target.MouseLeave += (_, _) => AnimateTo(1.0, 0, 170, SnappyEaseOut());
        target.PreviewMouseLeftButtonDown += (_, _) => AnimateTo(pressScale, 0.5, 75, SnappyEaseOut());
        target.PreviewMouseLeftButtonUp += (_, _) => AnimateTo(target.IsMouseOver ? hoverScale : 1.0, target.IsMouseOver ? hoverLiftY : 0, 190, ExpressiveSpringOut(0.5));
    }

    /// <summary>
    /// Smooth horizontal glide when transitioning between sub-views (Pinned <-> All Apps, Onboarding steps, Explorer folders).
    /// </summary>
    public static void AnimateViewSlideIn(FrameworkElement view, double fromX = 22)
    {
        if (!IsMotionEnabled)
        {
            view.Opacity = 1;
            return;
        }

        var (_, _, translate) = EnsureTransforms(view);
        var dur = TimeSpan.FromMilliseconds(260);
        var spring = ExpressiveSpringOut(0.24);

        view.Opacity = 0;
        translate.X = fromX;
        view.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)));
        translate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(fromX, 0, dur) { EasingFunction = spring });
    }
}
