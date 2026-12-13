using System.Windows.Media;

namespace Win11Md3.Theme;

/// <summary>
/// Perceptually uniform Material Design 3 HCT (Hue, Chroma, Tone) color engine
/// based on CAM16 (hue &amp; chroma) + CIE L* (tone) from Material Color Utilities.
/// Generates full MD3 tonal palettes (Primary, Secondary, Tertiary, Neutral, NeutralVariant, Error)
/// for Light and Dark modes from any seed color extracted from the user's wallpaper.
/// </summary>
public static class HctColorEngine
{
    private static readonly double[] WhitePointD65 = [95.047, 100.0, 108.883];

    // CAM16 viewing conditions (default sRGB, adapting luminance ~11.72, Yb = 18.41865)
    private const double Aw = 29.980997194447333;
    private const double Nbb = 1.0169191804458755;
    private const double Ncb = 1.0169191804458755;
    private const double C = 0.69;
    private const double Nc = 1.0;
    private static readonly double[] RgbD = [1.02117770275752, 0.9863077294280124, 0.9339605082802299];
    private const double Fl = 0.3884814537800353;
    private const double FlRoot = 0.7894826179304937;
    private const double Z = 1.909169568483652;

    public readonly record struct HctColor(double Hue, double Chroma, double Tone);

    public static HctColor FromColor(Color color)
    {
        var (x, y, z) = RgbToXyz(color.R, color.G, color.B);
        double tone = LstarFromY(y);
        var (hue, chroma) = XyzToCam16HueChroma(x, y, z);
        return new HctColor(hue, chroma, tone);
    }

    public static Color ToColor(double hue, double chroma, double tone)
    {
        tone = Math.Clamp(tone, 0.0, 100.0);
        if (tone <= 0.0001) return Color.FromRgb(0, 0, 0);
        if (tone >= 99.9999) return Color.FromRgb(255, 255, 255);

        hue = SanitizeDegrees(hue);
        if (chroma < 0.0001)
        {
            byte gray = (byte)Math.Clamp(Math.Round(Delinearize(YFromLstar(tone) / 100.0) * 255.0), 0, 255);
            return Color.FromRgb(gray, gray, gray);
        }

        // Binary search chroma down to maximum in-gamut chroma at target hue & tone
        double low = 0.0;
        double high = chroma;
        Color? best = FindColorByJ(hue, chroma, tone);
        if (best.HasValue)
        {
            return best.Value;
        }

        Color fallback = FindColorByJ(hue, 0.0, tone) ?? GrayFromTone(tone);
        for (int i = 0; i < 14; i++)
        {
            double mid = (low + high) * 0.5;
            var candidate = FindColorByJ(hue, mid, tone);
            if (candidate.HasValue)
            {
                fallback = candidate.Value;
                low = mid;
            }
            else
            {
                high = mid;
            }
        }

        return fallback;
    }

    /// <summary>
    /// Generates a full Material Design 3 Tonal Spot color scheme from a seed color.
    /// </summary>
    public static Md3ColorScheme GenerateScheme(Color seed, Md3ThemeMode mode)
    {
        var hct = FromColor(seed);
        double hue = hct.Hue;
        double primaryChroma = Math.Max(48.0, hct.Chroma);
        double secondaryChroma = 16.0;
        double tertiaryHue = SanitizeDegrees(hue + 60.0);
        double tertiaryChroma = 24.0;
        double neutralChroma = 6.0;
        double neutralVariantChroma = 10.0;
        const double errorHue = 25.0;
        const double errorChroma = 84.0;

        string Hex(double h, double c, double t) => ToHex(ToColor(h, c, t));
        string HexAlpha(double h, double c, double t, byte a)
        {
            var col = ToColor(h, c, t);
            return $"#{a:X2}{col.R:X2}{col.G:X2}{col.B:X2}";
        }

        if (mode == Md3ThemeMode.Light)
        {
            var onSurface = ToColor(hue, neutralChroma, 10);
            var primary = ToColor(hue, primaryChroma, 40);
            return new Md3ColorScheme(
                Primary: ToHex(primary),
                OnPrimary: Hex(hue, primaryChroma, 100),
                PrimaryContainer: Hex(hue, primaryChroma, 90),
                OnPrimaryContainer: Hex(hue, primaryChroma, 10),
                Secondary: Hex(hue, secondaryChroma, 40),
                OnSecondary: Hex(hue, secondaryChroma, 100),
                SecondaryContainer: Hex(hue, secondaryChroma, 90),
                OnSecondaryContainer: Hex(hue, secondaryChroma, 10),
                Tertiary: Hex(tertiaryHue, tertiaryChroma, 40),
                OnTertiary: Hex(tertiaryHue, tertiaryChroma, 100),
                TertiaryContainer: Hex(tertiaryHue, tertiaryChroma, 90),
                OnTertiaryContainer: Hex(tertiaryHue, tertiaryChroma, 10),
                Error: Hex(errorHue, errorChroma, 40),
                OnError: Hex(errorHue, errorChroma, 100),
                ErrorContainer: Hex(errorHue, errorChroma, 90),
                OnErrorContainer: Hex(errorHue, errorChroma, 10),
                Surface: Hex(hue, neutralChroma, 98),
                SurfaceDim: Hex(hue, neutralChroma, 87),
                SurfaceBright: Hex(hue, neutralChroma, 98),
                SurfaceContainerLowest: Hex(hue, neutralChroma, 100),
                SurfaceContainerLow: Hex(hue, neutralChroma, 96),
                SurfaceContainer: Hex(hue, neutralChroma, 94),
                SurfaceContainerHigh: Hex(hue, neutralChroma, 92),
                SurfaceContainerHighest: Hex(hue, neutralChroma, 90),
                OnSurface: ToHex(onSurface),
                OnSurfaceVariant: Hex(hue, neutralVariantChroma, 30),
                Outline: Hex(hue, neutralVariantChroma, 50),
                OutlineVariant: Hex(hue, neutralVariantChroma, 80),
                InverseSurface: Hex(hue, neutralChroma, 20),
                InverseOnSurface: Hex(hue, neutralChroma, 95),
                InversePrimary: Hex(hue, primaryChroma, 80),
                Scrim: "#52000000",
                StateHover: $"#14{onSurface.R:X2}{onSurface.G:X2}{onSurface.B:X2}",
                StatePressed: $"#1F{onSurface.R:X2}{onSurface.G:X2}{onSurface.B:X2}",
                TaskbarSurface: HexAlpha(hue, neutralChroma, 96, 0xFA),
                TaskbarDockSurface: HexAlpha(hue, neutralChroma, 94, 0xFA),
                ShellSurface: HexAlpha(hue, neutralChroma, 94, 0xF7),
                ShellBorder: HexAlpha(hue, neutralVariantChroma, 80, 0xB8),
                TileRestSurface: "#B8FFFFFF",
                TileRestBorder: "#14000000",
                ShadowColor: HexAlpha(hue, neutralChroma, 20, 0x2E)
            );
        }
        else
        {
            var onSurface = ToColor(hue, neutralChroma, 90);
            return new Md3ColorScheme(
                Primary: Hex(hue, primaryChroma, 80),
                OnPrimary: Hex(hue, primaryChroma, 20),
                PrimaryContainer: Hex(hue, primaryChroma, 30),
                OnPrimaryContainer: Hex(hue, primaryChroma, 90),
                Secondary: Hex(hue, secondaryChroma, 80),
                OnSecondary: Hex(hue, secondaryChroma, 20),
                SecondaryContainer: Hex(hue, secondaryChroma, 30),
                OnSecondaryContainer: Hex(hue, secondaryChroma, 90),
                Tertiary: Hex(tertiaryHue, tertiaryChroma, 80),
                OnTertiary: Hex(tertiaryHue, tertiaryChroma, 20),
                TertiaryContainer: Hex(tertiaryHue, tertiaryChroma, 30),
                OnTertiaryContainer: Hex(tertiaryHue, tertiaryChroma, 90),
                Error: Hex(errorHue, errorChroma, 80),
                OnError: Hex(errorHue, errorChroma, 20),
                ErrorContainer: Hex(errorHue, errorChroma, 30),
                OnErrorContainer: Hex(errorHue, errorChroma, 90),
                Surface: Hex(hue, neutralChroma, 6),
                SurfaceDim: Hex(hue, neutralChroma, 6),
                SurfaceBright: Hex(hue, neutralChroma, 24),
                SurfaceContainerLowest: Hex(hue, neutralChroma, 4),
                SurfaceContainerLow: Hex(hue, neutralChroma, 10),
                SurfaceContainer: Hex(hue, neutralChroma, 12),
                SurfaceContainerHigh: Hex(hue, neutralChroma, 17),
                SurfaceContainerHighest: Hex(hue, neutralChroma, 22),
                OnSurface: ToHex(onSurface),
                OnSurfaceVariant: Hex(hue, neutralVariantChroma, 80),
                Outline: Hex(hue, neutralVariantChroma, 60),
                OutlineVariant: Hex(hue, neutralVariantChroma, 30),
                InverseSurface: Hex(hue, neutralChroma, 90),
                InverseOnSurface: Hex(hue, neutralChroma, 20),
                InversePrimary: Hex(hue, primaryChroma, 40),
                Scrim: "#80000000",
                StateHover: $"#14{onSurface.R:X2}{onSurface.G:X2}{onSurface.B:X2}",
                StatePressed: $"#1F{onSurface.R:X2}{onSurface.G:X2}{onSurface.B:X2}",
                TaskbarSurface: HexAlpha(hue, neutralChroma, 10, 0xFA),
                TaskbarDockSurface: HexAlpha(hue, neutralChroma, 13, 0xFA),
                ShellSurface: HexAlpha(hue, neutralChroma, 13, 0xF8),
                ShellBorder: HexAlpha(hue, neutralVariantChroma, 32, 0xB8),
                TileRestSurface: "#14FFFFFF",
                TileRestBorder: "#1CFFFFFF",
                ShadowColor: "#58080410"
            );
        }
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static Color GrayFromTone(double tone)
    {
        byte g = (byte)Math.Clamp(Math.Round(Delinearize(YFromLstar(tone) / 100.0) * 255.0), 0, 255);
        return Color.FromRgb(g, g, g);
    }

    private static Color? FindColorByJ(double hue, double chroma, double tone)
    {
        double targetY = YFromLstar(tone);
        double minJ = 0.0;
        double maxJ = 100.0;
        Color? bestColor = null;
        double bestDelta = 1000.0;

        for (int i = 0; i < 20; i++)
        {
            double midJ = (minJ + maxJ) * 0.5;
            var xyz = Cam16ToXyz(midJ, chroma, hue);
            double lstar = LstarFromY(xyz.Y);
            double delta = Math.Abs(lstar - tone);

            if (delta < 0.25)
            {
                var rgb = XyzToRgbInGamut(xyz.X, xyz.Y, xyz.Z);
                if (rgb.HasValue)
                {
                    if (delta < bestDelta)
                    {
                        bestDelta = delta;
                        bestColor = rgb.Value;
                    }
                }
            }

            if (xyz.Y < targetY)
            {
                minJ = midJ;
            }
            else
            {
                maxJ = midJ;
            }
        }

        return bestColor;
    }

    private static (double X, double Y, double Z) RgbToXyz(byte r, byte g, byte b)
    {
        double lr = Linearize(r / 255.0) * 100.0;
        double lg = Linearize(g / 255.0) * 100.0;
        double lb = Linearize(b / 255.0) * 100.0;

        double x = 0.41233895 * lr + 0.35762064 * lg + 0.18051042 * lb;
        double y = 0.2126 * lr + 0.7152 * lg + 0.0722 * lb;
        double z = 0.01932141 * lr + 0.11916382 * lg + 0.95034478 * lb;
        return (x, y, z);
    }

    private static Color? XyzToRgbInGamut(double x, double y, double z)
    {
        double lr = (3.2413774792388685 * x - 1.5376652402851851 * y - 0.49885366846268053 * z) / 100.0;
        double lg = (-0.9691452513005321 * x + 1.8758853451067872 * y + 0.04156585616912061 * z) / 100.0;
        double lb = (0.05562093689691305 * x - 0.20395524564742123 * y + 1.0571799111220335 * z) / 100.0;

        const double eps = 0.0025;
        if (lr < -eps || lr > 1.0 + eps || lg < -eps || lg > 1.0 + eps || lb < -eps || lb > 1.0 + eps)
        {
            return null;
        }

        byte r = (byte)Math.Clamp(Math.Round(Delinearize(Math.Clamp(lr, 0.0, 1.0)) * 255.0), 0, 255);
        byte g = (byte)Math.Clamp(Math.Round(Delinearize(Math.Clamp(lg, 0.0, 1.0)) * 255.0), 0, 255);
        byte b = (byte)Math.Clamp(Math.Round(Delinearize(Math.Clamp(lb, 0.0, 1.0)) * 255.0), 0, 255);
        return Color.FromRgb(r, g, b);
    }

    private static (double Hue, double Chroma) XyzToCam16HueChroma(double x, double y, double z)
    {
        double rT = 0.401288 * x + 0.650173 * y - 0.051461 * z;
        double gT = -0.250268 * x + 1.204414 * y + 0.045854 * z;
        double bT = -0.002079 * x + 0.048952 * y + 0.953127 * z;

        double rD = RgbD[0] * rT;
        double gD = RgbD[1] * gT;
        double bD = RgbD[2] * bT;

        double rAF = Math.Pow(Fl * Math.Abs(rD) / 100.0, 0.42);
        double gAF = Math.Pow(Fl * Math.Abs(gD) / 100.0, 0.42);
        double bAF = Math.Pow(Fl * Math.Abs(bD) / 100.0, 0.42);

        double rA = Math.Sign(rD) * 400.0 * rAF / (rAF + 27.13);
        double gA = Math.Sign(gD) * 400.0 * gAF / (gAF + 27.13);
        double bA = Math.Sign(bD) * 400.0 * bAF / (bAF + 27.13);

        double a = (11.0 * rA - 12.0 * gA + bA) / 11.0;
        double b = (rA + gA - 2.0 * bA) / 9.0;
        double u = (20.0 * rA + 20.0 * gA + 21.0 * bA) / 20.0;
        double p2 = (40.0 * rA + 20.0 * gA + bA) / 20.0;

        double atan2 = Math.Atan2(b, a);
        double hue = SanitizeDegrees(atan2 * 180.0 / Math.PI);
        double ac = p2 * Nbb;
        double j = ac <= 0.0 ? 0.0 : 100.0 * Math.Pow(ac / Aw, C * Z);

        double huePrime = hue < 20.14 ? hue + 360.0 : hue;
        double eHue = 0.25 * (Math.Cos(huePrime * Math.PI / 180.0 + 2.0) + 3.8);
        double p1 = 50000.0 / 13.0 * eHue * Nc * Ncb;
        double t = p1 * Math.Sqrt(a * a + b * b) / (u + 0.305);
        double alpha = Math.Pow(t, 0.9) * Math.Pow(1.64 - Math.Pow(0.29, 0.18418651851244416), 0.73);
        double chroma = alpha * Math.Sqrt(j / 100.0);

        return (hue, chroma);
    }

    private static (double X, double Y, double Z) Cam16ToXyz(double j, double c, double h)
    {
        double alpha = (c == 0.0 || j == 0.0) ? 0.0 : c / Math.Sqrt(j / 100.0);
        double t = Math.Pow(alpha / Math.Pow(1.64 - Math.Pow(0.29, 0.18418651851244416), 0.73), 1.0 / 0.9);
        double hRad = h * Math.PI / 180.0;

        double eHue = 0.25 * (Math.Cos(hRad + 2.0) + 3.8);
        double ac = Aw * Math.Pow(j / 100.0, 1.0 / (C * Z));
        double p1 = eHue * (50000.0 / 13.0) * Nc * Ncb;
        double p2 = ac / Nbb;

        double hSin = Math.Sin(hRad);
        double hCos = Math.Cos(hRad);

        double gamma = 23.0 * (p2 + 0.305) * t / (23.0 * p1 + 11.0 * t * hCos + 108.0 * t * hSin);
        double a = gamma * hCos;
        double b = gamma * hSin;

        double rA = (460.0 * p2 + 451.0 * a + 288.0 * b) / 1403.0;
        double gA = (460.0 * p2 - 891.0 * a - 261.0 * b) / 1403.0;
        double bA = (460.0 * p2 - 220.0 * a - 6300.0 * b) / 1403.0;

        double rCBase = Math.Max(0.0, 27.13 * Math.Abs(rA) / (400.0 - Math.Abs(rA)));
        double rC = Math.Sign(rA) * (100.0 / Fl) * Math.Pow(rCBase, 1.0 / 0.42);
        double gCBase = Math.Max(0.0, 27.13 * Math.Abs(gA) / (400.0 - Math.Abs(gA)));
        double gC = Math.Sign(gA) * (100.0 / Fl) * Math.Pow(gCBase, 1.0 / 0.42);
        double bCBase = Math.Max(0.0, 27.13 * Math.Abs(bA) / (400.0 - Math.Abs(bA)));
        double bC = Math.Sign(bA) * (100.0 / Fl) * Math.Pow(bCBase, 1.0 / 0.42);

        double rF = rC / RgbD[0];
        double gF = gC / RgbD[1];
        double bF = bC / RgbD[2];

        double x = 1.86206786 * rF - 1.01125463 * gF + 0.14918677 * bF;
        double y = 0.38752654 * rF + 0.62144744 * gF - 0.00897398 * bF;
        double z = -0.01584150 * rF - 0.03412294 * gF + 1.04996444 * bF;
        return (x, y, z);
    }

    private static double Linearize(double channel) =>
        channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);

    private static double Delinearize(double channel) =>
        channel <= 0.0031308 ? 12.92 * channel : 1.055 * Math.Pow(channel, 1.0 / 2.4) - 0.055;

    private static double LstarFromY(double y)
    {
        double yn = y / WhitePointD65[1];
        double f = yn > 216.0 / 24389.0 ? Math.Cbrt(yn) : (24389.0 / 27.0 * yn + 16.0) / 116.0;
        return 116.0 * f - 16.0;
    }

    private static double YFromLstar(double lstar)
    {
        double ft = (lstar + 16.0) / 116.0;
        double yr = ft > 6.0 / 29.0 ? ft * ft * ft : (116.0 * ft - 16.0) / (24389.0 / 27.0);
        return yr * WhitePointD65[1];
    }

    private static double SanitizeDegrees(double degrees)
    {
        double d = degrees % 360.0;
        return d < 0 ? d + 360.0 : d;
    }
}
