using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;

namespace Win11Md3.Theme;

/// <summary>
/// Canonical Material 3 Expressive geometric and organic shape catalog.
/// Geometries are generated smoothly in normalized [0..100] space with high angular
/// resolution and cached as frozen <see cref="StreamGeometry"/> instances for crisp,
/// zero-allocation vector rendering at any DPI.
/// </summary>
public enum Md3ShapeKind
{
    Circle,
    Squircle,
    Cookie4,
    Cookie6,
    Cookie7,
    Cookie9,
    Cookie12,
    Sunny,
    VerySunny,
    Clover4Leaf,
    Clover8Leaf,
    Flower,
    SoftBurst,
    Gem,
    Arch,
    Slanted,
    Pill
}

public static class Md3Shapes
{
    private static readonly ConcurrentDictionary<Md3ShapeKind, Geometry> s_unitCache = new();

    /// <summary>
    /// Returns a frozen vector <see cref="Geometry"/> normalized into a 100x100 bounding box,
    /// suitable for Stretch="Uniform" or Stretch="Fill" in a WPF <see cref="System.Windows.Shapes.Path"/>.
    /// </summary>
    public static Geometry GetUnitGeometry(Md3ShapeKind kind)
        => s_unitCache.GetOrAdd(kind, BuildUnitGeometry);

    /// <summary>
    /// Returns a frozen <see cref="Geometry"/> scaled to exact pixel/DIP dimensions (e.g. for UIElement.Clip).
    /// </summary>
    public static Geometry GetScaledGeometry(Md3ShapeKind kind, double width, double height)
    {
        var unit = GetUnitGeometry(kind);
        var bounds = unit.Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0 || width <= 0 || height <= 0)
        {
            return unit;
        }

        var clone = unit.Clone();
        var group = new TransformGroup();
        group.Children.Add(new TranslateTransform(-bounds.Left, -bounds.Top));
        group.Children.Add(new ScaleTransform(width / bounds.Width, height / bounds.Height));
        clone.Transform = group;
        clone.Freeze();
        return clone;
    }

    private static Geometry BuildUnitGeometry(Md3ShapeKind kind) => kind switch
    {
        Md3ShapeKind.Circle => CreateEllipseUnit(),
        Md3ShapeKind.Squircle => CreateSuperellipse(exponent: 3.6, samples: 96),
        Md3ShapeKind.Cookie4 => CreateScallopedPolar(lobes: 4, depth: 0.115, phaseOffset: Math.PI / 4, sharpness: 1.15, samples: 128),
        Md3ShapeKind.Cookie6 => CreateScallopedPolar(lobes: 6, depth: 0.105, phaseOffset: 0, sharpness: 1.15, samples: 144),
        Md3ShapeKind.Cookie7 => CreateScallopedPolar(lobes: 7, depth: 0.098, phaseOffset: -Math.PI / 2, sharpness: 1.15, samples: 168),
        Md3ShapeKind.Cookie9 => CreateScallopedPolar(lobes: 9, depth: 0.088, phaseOffset: -Math.PI / 2, sharpness: 1.15, samples: 180),
        Md3ShapeKind.Cookie12 => CreateScallopedPolar(lobes: 12, depth: 0.072, phaseOffset: 0, sharpness: 1.1, samples: 216),
        Md3ShapeKind.Sunny => CreateSunnyPolar(lobes: 8, depth: 0.145, phaseOffset: Math.PI / 8, samples: 192),
        Md3ShapeKind.VerySunny => CreateSunnyPolar(lobes: 12, depth: 0.125, phaseOffset: 0, samples: 240),
        Md3ShapeKind.Clover4Leaf => CreateCloverPolar(lobes: 4, depth: 0.215, phaseOffset: Math.PI / 4, samples: 160),
        Md3ShapeKind.Clover8Leaf => CreateCloverPolar(lobes: 8, depth: 0.135, phaseOffset: Math.PI / 8, samples: 192),
        Md3ShapeKind.Flower => CreateCloverPolar(lobes: 6, depth: 0.165, phaseOffset: -Math.PI / 2, samples: 180),
        Md3ShapeKind.SoftBurst => CreateSunnyPolar(lobes: 10, depth: 0.175, phaseOffset: -Math.PI / 2, samples: 200),
        Md3ShapeKind.Gem => CreateRoundedPolygon(sides: 6, cornerRoundness: 0.28, rotationDeg: 30),
        Md3ShapeKind.Arch => CreateArchUnit(),
        Md3ShapeKind.Slanted => CreateSlantedUnit(),
        Md3ShapeKind.Pill => CreatePillUnit(),
        _ => CreateEllipseUnit()
    };

    private static Geometry CreateEllipseUnit()
    {
        var g = new EllipseGeometry(new Point(50, 50), 50, 50);
        g.Freeze();
        return g;
    }

    private static Geometry CreatePillUnit()
    {
        var g = new RectangleGeometry(new Rect(0, 12, 100, 76), 38, 38);
        g.Freeze();
        return g;
    }

    /// <summary>
    /// Smooth superellipse (squircle): |x|^n + |y|^n = 1.
    /// </summary>
    private static Geometry CreateSuperellipse(double exponent, int samples)
    {
        var pts = new List<Point>(samples);
        double inv = 2.0 / exponent;
        for (int i = 0; i < samples; i++)
        {
            double t = 2.0 * Math.PI * i / samples;
            double ct = Math.Cos(t);
            double st = Math.Sin(t);
            double x = Math.Sign(ct) * Math.Pow(Math.Abs(ct), inv);
            double y = Math.Sign(st) * Math.Pow(Math.Abs(st), inv);
            pts.Add(new Point(50.0 + 50.0 * x, 50.0 + 50.0 * y));
        }
        return NormalizeAndFreeze(pts);
    }

    /// <summary>
    /// Scalloped cookie silhouette with broad, rounded lobes and gentle creases.
    /// </summary>
    private static Geometry CreateScallopedPolar(int lobes, double depth, double phaseOffset, double sharpness, int samples)
    {
        var pts = new List<Point>(samples);
        for (int i = 0; i < samples; i++)
        {
            double theta = 2.0 * Math.PI * i / samples;
            double wave = Math.Cos(lobes * (theta - phaseOffset));
            // Slightly flatten crests and soften valleys for an authentic M3 cookie profile
            double shaped = Math.Sign(wave) * Math.Pow(Math.Abs(wave), 1.0 / sharpness);
            double r = 1.0 - depth * (0.5 - 0.5 * shaped);
            pts.Add(new Point(50.0 + 50.0 * r * Math.Cos(theta), 50.0 + 50.0 * r * Math.Sin(theta)));
        }
        return NormalizeAndFreeze(pts);
    }

    /// <summary>
    /// M3 Expressive Sunny / SoftBurst profile: rounded radiating rays with smooth rounded valleys.
    /// </summary>
    private static Geometry CreateSunnyPolar(int lobes, double depth, double phaseOffset, int samples)
    {
        var pts = new List<Point>(samples);
        for (int i = 0; i < samples; i++)
        {
            double theta = 2.0 * Math.PI * i / samples;
            double c = Math.Cos(lobes * (theta - phaseOffset));
            double r = 1.0 - depth * (0.5 - 0.5 * c);
            pts.Add(new Point(50.0 + 50.0 * r * Math.Cos(theta), 50.0 + 50.0 * r * Math.Sin(theta)));
        }
        return NormalizeAndFreeze(pts);
    }

    /// <summary>
    /// M3 Expressive Clover / Flower profile: plump overlapping petals with distinct soft pinches.
    /// </summary>
    private static Geometry CreateCloverPolar(int lobes, double depth, double phaseOffset, int samples)
    {
        var pts = new List<Point>(samples);
        for (int i = 0; i < samples; i++)
        {
            double theta = 2.0 * Math.PI * i / samples;
            double s = Math.Abs(Math.Cos(lobes * 0.5 * (theta - phaseOffset)));
            // Broaden petal tips with sqrt-like power while keeping smooth pinched valleys
            double petal = Math.Pow(s, 0.72);
            double r = (1.0 - depth) + depth * petal;
            pts.Add(new Point(50.0 + 50.0 * r * Math.Cos(theta), 50.0 + 50.0 * r * Math.Sin(theta)));
        }
        return NormalizeAndFreeze(pts);
    }

    /// <summary>
    /// Rounded regular polygon (Gem / Soft Pentagon / Soft Hexagon).
    /// </summary>
    private static Geometry CreateRoundedPolygon(int sides, double cornerRoundness, double rotationDeg)
    {
        double rot = rotationDeg * Math.PI / 180.0;
        var vertices = new Point[sides];
        for (int i = 0; i < sides; i++)
        {
            double a = rot + 2.0 * Math.PI * i / sides;
            vertices[i] = new Point(50.0 + 50.0 * Math.Cos(a), 50.0 + 50.0 * Math.Sin(a));
        }

        var sg = new StreamGeometry();
        using (var ctx = sg.Open())
        {
            for (int i = 0; i < sides; i++)
            {
                var prev = vertices[(i - 1 + sides) % sides];
                var curr = vertices[i];
                var next = vertices[(i + 1) % sides];

                var pStart = Lerp(curr, prev, cornerRoundness);
                var pEnd = Lerp(curr, next, cornerRoundness);

                if (i == 0)
                {
                    ctx.BeginFigure(pStart, isFilled: true, isClosed: true);
                }
                else
                {
                    ctx.LineTo(pStart, isStroked: true, isSmoothJoin: true);
                }

                ctx.QuadraticBezierTo(curr, pEnd, isStroked: true, isSmoothJoin: true);
            }
        }
        sg.Freeze();
        return sg;
    }

    /// <summary>
    /// M3 Expressive Arch: semicircular dome top with softly rounded bottom corners.
    /// </summary>
    private static Geometry CreateArchUnit()
    {
        var sg = new StreamGeometry();
        using (var ctx = sg.Open())
        {
            double rBottom = 18.0;
            ctx.BeginFigure(new Point(0, 50), isFilled: true, isClosed: true);
            ctx.ArcTo(new Point(100, 50), new Size(50, 50), 0, false, SweepDirection.Clockwise, true, true);
            ctx.LineTo(new Point(100, 100 - rBottom), true, true);
            ctx.ArcTo(new Point(100 - rBottom, 100), new Size(rBottom, rBottom), 0, false, SweepDirection.Clockwise, true, true);
            ctx.LineTo(new Point(rBottom, 100), true, true);
            ctx.ArcTo(new Point(0, 100 - rBottom), new Size(rBottom, rBottom), 0, false, SweepDirection.Clockwise, true, true);
            ctx.LineTo(new Point(0, 50), true, true);
        }
        sg.Freeze();
        return sg;
    }

    /// <summary>
    /// M3 Expressive Slanted container: soft rounded tilted rectangle.
    /// </summary>
    private static Geometry CreateSlantedUnit()
    {
        var corners = new[]
        {
            new Point(16, 4),
            new Point(96, 4),
            new Point(84, 96),
            new Point(4, 96)
        };
        var sg = new StreamGeometry();
        using (var ctx = sg.Open())
        {
            for (int i = 0; i < 4; i++)
            {
                var prev = corners[(i + 3) % 4];
                var curr = corners[i];
                var next = corners[(i + 1) % 4];
                var pStart = Lerp(curr, prev, 0.24);
                var pEnd = Lerp(curr, next, 0.24);
                if (i == 0) ctx.BeginFigure(pStart, true, true);
                else ctx.LineTo(pStart, true, true);
                ctx.QuadraticBezierTo(curr, pEnd, true, true);
            }
        }
        sg.Freeze();
        return sg;
    }

    private static Point Lerp(Point a, Point b, double t)
        => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    private static Geometry NormalizeAndFreeze(List<Point> pts)
    {
        double minX = pts.Min(p => p.X);
        double maxX = pts.Max(p => p.X);
        double minY = pts.Min(p => p.Y);
        double maxY = pts.Max(p => p.Y);
        double spanX = Math.Max(0.001, maxX - minX);
        double spanY = Math.Max(0.001, maxY - minY);
        double scale = 100.0 / Math.Max(spanX, spanY);
        double offsetX = (100.0 - spanX * scale) * 0.5;
        double offsetY = (100.0 - spanY * scale) * 0.5;

        var sg = new StreamGeometry();
        using (var ctx = sg.Open())
        {
            Point Map(Point p) => new((p.X - minX) * scale + offsetX, (p.Y - minY) * scale + offsetY);
            ctx.BeginFigure(Map(pts[0]), isFilled: true, isClosed: true);
            for (int i = 1; i < pts.Count; i++)
            {
                ctx.LineTo(Map(pts[i]), isStroked: true, isSmoothJoin: true);
            }
        }
        sg.Freeze();
        return sg;
    }
}
