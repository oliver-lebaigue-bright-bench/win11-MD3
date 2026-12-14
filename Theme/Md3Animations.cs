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
    /// Playful spring pop-up for the three floating taskbar pills on launch,
    /// gliding inward from whichever screen edge the taskbar occupies.
    /// </summary>
    public static void AnimateTaskbarPillEntrance(FrameworkElement pillRoot, int delayMs = 0, string edge = "Bottom")
    {
        if (!IsMotionEnabled)
        {
            pillRoot.Opacity = 1;
            return;
        }

        Point origin = edge switch
        {
            "Top" => new Point(0.5, 0.0),
            "Left" => new Point(0.0, 0.5),
            "Right" => new Point(1.0, 0.5),
            _ => new Point(0.5, 1.0)
        };
        var (scale, _, translate) = EnsureTransforms(pillRoot, origin);
        var delay = TimeSpan.FromMilliseconds(delayMs);
        var dur = TimeSpan.FromMilliseconds(460);
        var spring = ExpressiveSpringOut(0.45);

        pillRoot.Opacity = 0;
        scale.ScaleX = 0.88;
        scale.ScaleY = 0.88;
        translate.X = 0;
        translate.Y = 0;

        pillRoot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { BeginTime = delay });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.88, 1.0, dur) { BeginTime = delay, EasingFunction = spring });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.88, 1.0, dur) { BeginTime = delay, EasingFunction = spring });

        switch (edge)
        {
            case "Left":
                translate.X = -36;
                translate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-36, 0, dur) { BeginTime = delay, EasingFunction = spring });
                break;
            case "Right":
                translate.X = 36;
                translate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(36, 0, dur) { BeginTime = delay, EasingFunction = spring });
                break;
            case "Top":
                translate.Y = -36;
                translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-36, 0, dur) { BeginTime = delay, EasingFunction = spring });
                break;
            default:
                translate.Y = 36;
                translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(36, 0, dur) { BeginTime = delay, EasingFunction = spring });
                break;
        }
    }

    /// <summary>
    /// Expressive Material 3 flyout entrance gliding outward from the active taskbar edge (Bottom, Top, Left, or Right).
    /// </summary>
    public static void AnimateFlyoutOpenDirectional(FrameworkElement surface, string edge = "Bottom", int delayMs = 0)
    {
        if (!IsMotionEnabled)
        {
            surface.Opacity = 1;
            return;
        }

        Point origin = edge switch
        {
            "Top" => new Point(0.5, 0.08),
            "Left" => new Point(0.08, 0.5),
            "Right" => new Point(0.92, 0.5),
            _ => new Point(0.5, 0.92)
        };

        var (scale, _, translate) = EnsureTransforms(surface, origin);
        var delay = TimeSpan.FromMilliseconds(delayMs);
        var spatialDur = TimeSpan.FromMilliseconds(360);
        var spring = ExpressiveSpringOut(0.32);

        surface.BeginAnimation(UIElement.OpacityProperty, null);
        translate.BeginAnimation(TranslateTransform.XProperty, null);
        translate.BeginAnimation(TranslateTransform.YProperty, null);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);

        surface.Opacity = 0;
        translate.X = 0;
        translate.Y = 0;
        scale.ScaleX = 0.93;
        scale.ScaleY = 0.93;

        surface.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { BeginTime = delay });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.93, 1.0, spatialDur) { BeginTime = delay, EasingFunction = spring });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.93, 1.0, spatialDur) { BeginTime = delay, EasingFunction = spring });

        switch (edge)
        {
            case "Left":
                translate.X = -28;
                translate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-28, 0, spatialDur) { BeginTime = delay, EasingFunction = spring });
                break;
            case "Right":
                translate.X = 28;
                translate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(28, 0, spatialDur) { BeginTime = delay, EasingFunction = spring });
                break;
            case "Top":
                translate.Y = -24;
                translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-24, 0, spatialDur) { BeginTime = delay, EasingFunction = spring });
                break;
            default:
                translate.Y = 26;
                translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(26, 0, spatialDur) { BeginTime = delay, EasingFunction = spring });
                break;
        }
    }

    /// <summary>
    /// Snappy reverse tuck-away animation toward the active taskbar edge before hiding a flyout window.
    /// </summary>
    public static void AnimateFlyoutCloseDirectional(Window window, FrameworkElement surface, string edge = "Bottom", Action? onFinished = null)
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

        Point origin = edge switch
        {
            "Top" => new Point(0.5, 0.08),
            "Left" => new Point(0.08, 0.5),
            "Right" => new Point(0.92, 0.5),
            _ => new Point(0.5, 0.92)
        };

        var (scale, _, translate) = EnsureTransforms(surface, origin);
        var dur = TimeSpan.FromMilliseconds(140);
        var ease = SnappyEaseIn();

        var fade = new DoubleAnimation(surface.Opacity, 0, dur) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            window.Hide();
            surface.BeginAnimation(UIElement.OpacityProperty, null);
            surface.Opacity = 1;
            translate.BeginAnimation(TranslateTransform.XProperty, null);
            translate.BeginAnimation(TranslateTransform.YProperty, null);
            translate.X = 0;
            translate.Y = 0;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            scale.ScaleX = 1;
            scale.ScaleY = 1;
            onFinished?.Invoke();
        };

        surface.BeginAnimation(UIElement.OpacityProperty, fade);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.95, dur) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.95, dur) { EasingFunction = ease });

        switch (edge)
        {
            case "Left":
                translate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -18, dur) { EasingFunction = ease });
                break;
            case "Right":
                translate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, 18, dur) { EasingFunction = ease });
                break;
            case "Top":
                translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -16, dur) { EasingFunction = ease });
                break;
            default:
                translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 16, dur) { EasingFunction = ease });
                break;
        }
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
    /// Joyful celebratory hop on a dock app icon when launching an application, hopping inward from the active taskbar edge.
    /// </summary>
    public static void AnimateDockLaunchHop(FrameworkElement target, string edge = "Bottom")
    {
        if (!IsMotionEnabled) return;

        bool horizontalHop = edge is "Left" or "Right";
        Point origin = edge switch
        {
            "Top" => new Point(0.5, 0.0),
            "Left" => new Point(0.0, 0.5),
            "Right" => new Point(1.0, 0.5),
            _ => new Point(0.5, 1.0)
        };
        var (scale, _, translate) = EnsureTransforms(target, origin);
        double dir = edge is "Top" or "Left" ? 10 : -10;

        var hop = new DoubleAnimationUsingKeyFrames();
        hop.KeyFrames.Add(new EasingDoubleKeyFrame(dir, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(130)), SnappyEaseOut()));
        hop.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(290)), new BounceEase { Bounces = 2, Bounciness = 2.4, EasingMode = EasingMode.EaseOut }));

        var stretch = new DoubleAnimationUsingKeyFrames();
        stretch.KeyFrames.Add(new EasingDoubleKeyFrame(1.14, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110)), SnappyEaseOut()));
        stretch.KeyFrames.Add(new EasingDoubleKeyFrame(0.91, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(210)), SnappyEaseIn()));
        stretch.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(330)), ExpressiveSpringOut(0.38)));

        if (horizontalHop)
        {
            translate.BeginAnimation(TranslateTransform.XProperty, hop);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, stretch);
        }
        else
        {
            translate.BeginAnimation(TranslateTransform.YProperty, hop);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, stretch);
        }
    }

    /// <summary>
    /// Spring pop-in when a newly opened app icon appears on the taskbar dock.
    /// </summary>
    public static void AnimateNewSlotAppear(FrameworkElement slot)
    {
        if (!IsMotionEnabled) return;

        var (scale, _, _) = EnsureTransforms(slot);
        var dur = TimeSpan.FromMilliseconds(320);
        var spring = ExpressiveSpringOut(0.55);

        slot.Opacity = 0;
        scale.ScaleX = 0.5;
        scale.ScaleY = 0.5;

        slot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.5, 1.0, dur) { EasingFunction = spring });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.5, 1.0, dur) { EasingFunction = spring });
    }

    /// <summary>
    /// Smooth Material 3 spring morph of the running/foreground app indicator bar.
    /// </summary>
    public static void AnimateIndicatorMorph(FrameworkElement indicator, bool isVertical, bool isForeground)
    {
        if (!IsMotionEnabled) return;

        double targetLen = isForeground ? 16 : 6;
        double startLen = isForeground ? 6 : 16;
        var prop = isVertical ? FrameworkElement.HeightProperty : FrameworkElement.WidthProperty;
        indicator.BeginAnimation(prop, new DoubleAnimation(startLen, targetLen, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = ExpressiveSpringOut(0.45)
        });
    }

    /// <summary>
    /// Subtle magnetic neighbor wave on adjacent dock icons when hovering across the taskbar.
    /// </summary>
    public static void AnimateNeighborWave(Panel container, UIElement hoveredChild, bool entering)
    {
        if (!IsMotionEnabled) return;
        int idx = container.Children.IndexOf(hoveredChild);
        if (idx < 0) return;

        for (int offset = -1; offset <= 1; offset += 2)
        {
            int neighborIdx = idx + offset;
            if (neighborIdx < 0 || neighborIdx >= container.Children.Count) continue;
            if (container.Children[neighborIdx] is not FrameworkElement neighbor) continue;

            var (scale, _, _) = EnsureTransforms(neighbor);
            double target = entering ? 1.06 : 1.0;
            var dur = TimeSpan.FromMilliseconds(entering ? 190 : 160);
            var ease = entering ? (IEasingFunction)ExpressiveSpringOut(0.4) : SnappyEaseOut();
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(target, dur) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(target, dur) { EasingFunction = ease });
        }
    }

    /// <summary>
    /// Tactile spring squish-pulse on a taskbar pill or live preview when layout settings change.
    /// </summary>
    public static void AnimateLayoutPulse(FrameworkElement target)
    {
        if (!IsMotionEnabled) return;

        var (scale, _, _) = EnsureTransforms(target);
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0.96, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70)), SnappyEaseOut()));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(1.025, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200)), ExpressiveSpringOut(0.45)));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(330)), SnappyEaseOut()));

        scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim.Clone());
    }

    /// <summary>
    /// Smooth 360-degree playful spin + gentle pop for Refresh or Settings gear icons.
    /// </summary>
    public static void AnimateIconSpinPop(FrameworkElement icon, double degrees = 360)
    {
        if (!IsMotionEnabled) return;

        var (scale, rotate, _) = EnsureTransforms(icon);
        var dur = TimeSpan.FromMilliseconds(420);
        rotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, degrees, dur)
        {
            EasingFunction = ExpressiveSpringOut(0.28)
        });

        var pop = new DoubleAnimationUsingKeyFrames();
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.18, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150)), ExpressiveSpringOut(0.4)));
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(360)), SnappyEaseOut()));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop.Clone());
    }

    /// <summary>
    /// Gentle micro-pulse for live status updates (clock minute change, weather refresh, volume/network change).
    /// </summary>
    public static void AnimateSubtlePulse(FrameworkElement target, double peakScale = 1.09)
    {
        if (!IsMotionEnabled) return;

        var (scale, _, _) = EnsureTransforms(target);
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(peakScale, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(130)), ExpressiveSpringOut(0.4)));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300)), SnappyEaseOut()));

        scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim.Clone());
    }

    /// <summary>
    /// Cascading spring card reveal for Settings pages and multi-card layouts.
    /// </summary>
    public static void AnimateCardCascade(Panel container, int staggerMs = 36, double offsetY = 16, int maxAnimated = 10)
    {
        if (!IsMotionEnabled) return;

        int index = 0;
        foreach (UIElement child in container.Children)
        {
            if (index >= maxAnimated) break;
            if (child is not FrameworkElement fe || fe.Visibility != Visibility.Visible) continue;

            var (scale, _, translate) = EnsureTransforms(fe, new Point(0.5, 0.25));
            var delay = TimeSpan.FromMilliseconds(index * staggerMs);
            var dur = TimeSpan.FromMilliseconds(320);
            var spring = ExpressiveSpringOut(0.28);

            fe.Opacity = 0;
            translate.Y = offsetY;
            scale.ScaleX = 0.97;
            scale.ScaleY = 0.97;

            fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { BeginTime = delay });
            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(offsetY, 0, dur) { BeginTime = delay, EasingFunction = spring });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.97, 1.0, dur) { BeginTime = delay, EasingFunction = spring });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.97, 1.0, dur) { BeginTime = delay, EasingFunction = spring });
            index++;
        }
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
