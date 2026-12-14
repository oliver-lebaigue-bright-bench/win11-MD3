using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Win11Md3.Theme;

public sealed record WallpaperExtractionResult(
    bool Succeeded,
    string? WallpaperPath,
    Color SeedColor,
    IReadOnlyList<Color> CandidateSeeds,
    string StatusMessage
);

/// <summary>
/// Reads the active Windows desktop wallpaper safely in user-mode, extracts dominant &amp; accent
/// seed colors using perceptual HCT scoring (Material You style), and watches for live wallpaper changes.
/// </summary>
public sealed class WallpaperColorExtractor : IDisposable
{
    private const uint SpiGetDeskWallpaper = 0x0073;
    private FileSystemWatcher? _transcodedWatcher;
    private System.Threading.Timer? _debounceTimer;
    private string? _lastSignature;

    public event EventHandler<WallpaperExtractionResult>? WallpaperChanged;

    public WallpaperExtractionResult CurrentResult { get; private set; } = new(
        false,
        null,
        (Color)ColorConverter.ConvertFromString("#6750A4"),
        [(Color)ColorConverter.ConvertFromString("#6750A4")],
        "Using Lavender Bloom fallback"
    );

    public void StartMonitoring()
    {
        RefreshNow(raiseEvent: false);

        try
        {
            string themesDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft", "Windows", "Themes");

            if (Directory.Exists(themesDir))
            {
                _transcodedWatcher = new FileSystemWatcher(themesDir)
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime,
                    EnableRaisingEvents = true
                };
                _transcodedWatcher.Changed += OnThemeFolderChanged;
                _transcodedWatcher.Created += OnThemeFolderChanged;
                _transcodedWatcher.Renamed += OnThemeFolderChanged;
            }
        }
        catch
        {
            // Non-fatal: WM_SETTINGCHANGE notifications still trigger refresh.
        }
    }

    public void NotifySystemSettingChanged()
    {
        ScheduleRefresh();
    }

    public WallpaperExtractionResult RefreshNow(bool raiseEvent = true)
    {
        var path = ResolveActiveWallpaperPath();
        var signature = BuildSignature(path);
        var result = ExtractFromPath(path);
        CurrentResult = result;

        if (raiseEvent && signature != _lastSignature)
        {
            _lastSignature = signature;
            WallpaperChanged?.Invoke(this, result);
        }
        else
        {
            _lastSignature = signature;
        }

        return result;
    }

    public static string? ResolveActiveWallpaperPath()
    {
        // 1. Primary documented API: SystemParametersInfoW(SPI_GETDESKWALLPAPER)
        var sb = new StringBuilder(1024);
        if (SystemParametersInfoW(SpiGetDeskWallpaper, (uint)sb.Capacity, sb, 0))
        {
            string apiPath = sb.ToString().TrimEnd('\0');
            if (!string.IsNullOrWhiteSpace(apiPath) && File.Exists(apiPath))
            {
                return apiPath;
            }
        }

        // 2. Fallback: HKCU\Control Panel\Desktop\WallPaper
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            var regPath = key?.GetValue("WallPaper") as string;
            if (!string.IsNullOrWhiteSpace(regPath) && File.Exists(regPath))
            {
                return regPath;
            }
        }
        catch
        {
            // Ignore registry access issues.
        }

        // 3. Fallback: Windows TranscodedWallpaper cache (handles Spotlight / slideshow / synced themes)
        string transcoded = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "Windows", "Themes", "TranscodedWallpaper");

        return File.Exists(transcoded) ? transcoded : null;
    }

    public static WallpaperExtractionResult ExtractFromPath(string? path)
    {
        var defaultFallback = (Color)ColorConverter.ConvertFromString("#6750A4");
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return new WallpaperExtractionResult(
                false,
                path,
                defaultFallback,
                [defaultFallback],
                "Active wallpaper file unavailable; using Lavender Bloom fallback."
            );
        }

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            BitmapSource frame = decoder.Frames[0];

            // Downsample to at most 96px on the longest edge for fast, accurate quantization
            double scale = Math.Min(1.0, 96.0 / Math.Max(frame.PixelWidth, frame.PixelHeight));
            BitmapSource scaled = scale < 1.0
                ? new TransformedBitmap(frame, new ScaleTransform(scale, scale))
                : frame;

            var bgra = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
            int width = bgra.PixelWidth;
            int height = bgra.PixelHeight;
            int stride = width * 4;
            byte[] pixels = new byte[height * stride];
            bgra.CopyPixels(pixels, stride, 0);

            var seeds = ScoreWallpaperPixels(pixels, width, height);
            if (seeds.Count == 0)
            {
                return new WallpaperExtractionResult(
                    true,
                    path,
                    defaultFallback,
                    [defaultFallback],
                    $"Wallpaper is near-neutral ({Path.GetFileName(path)}); blended with Lavender Bloom accent."
                );
            }

            return new WallpaperExtractionResult(
                true,
                path,
                seeds[0],
                seeds,
                $"Extracted from {Path.GetFileName(path)}"
            );
        }
        catch (Exception ex)
        {
            return new WallpaperExtractionResult(
                false,
                path,
                defaultFallback,
                [defaultFallback],
                $"Could not decode wallpaper ({ex.Message}); using Lavender Bloom fallback."
            );
        }
    }

    public static BitmapImage? LoadThumbnail(string? path, int decodeWidth = 280)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = decodeWidth;
            bmp.StreamSource = fs;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Quantizes sampled pixels into 5-bit RGB buckets and scores them using Material You's
    /// HCT hue-population + chroma weighting to pick vibrant, harmonious seed colors.
    /// </summary>
    private static List<Color> ScoreWallpaperPixels(byte[] bgra, int width, int height)
    {
        var buckets = new Dictionary<int, (int Count, long SumR, long SumG, long SumB)>();
        int totalPixels = width * height;

        for (int i = 0; i < bgra.Length; i += 4)
        {
            byte b = bgra[i];
            byte g = bgra[i + 1];
            byte r = bgra[i + 2];
            byte a = bgra[i + 3];
            if (a < 200) continue;

            int key = ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3);
            if (buckets.TryGetValue(key, out var entry))
            {
                buckets[key] = (entry.Count + 1, entry.SumR + r, entry.SumG + g, entry.SumB + b);
            }
            else
            {
                buckets[key] = (1, r, g, b);
            }
        }

        double[] huePopulation = new double[360];
        var candidates = new List<(Color Color, HctColorEngine.HctColor Hct, int Count)>();

        foreach (var (_, entry) in buckets)
        {
            byte r = (byte)(entry.SumR / entry.Count);
            byte g = (byte)(entry.SumG / entry.Count);
            byte b = (byte)(entry.SumB / entry.Count);
            var c = Color.FromRgb(r, g, b);
            var hct = HctColorEngine.FromColor(c);

            int hueIndex = Math.Clamp((int)Math.Floor(hct.Hue), 0, 359);
            huePopulation[hueIndex] += entry.Count;
            candidates.Add((c, hct, entry.Count));
        }

        // Excited hue proportion within +/- 15 degree window (Material Color Utilities Score algorithm)
        double[] excitedProportions = new double[360];
        for (int hue = 0; hue < 360; hue++)
        {
            double sum = 0;
            for (int delta = -14; delta <= 15; delta++)
            {
                int idx = (hue + delta + 360) % 360;
                sum += huePopulation[idx];
            }
            excitedProportions[hue] = totalPixels > 0 ? sum / totalPixels : 0;
        }

        var scored = new List<(Color Color, double Hue, double Score)>();
        foreach (var item in candidates)
        {
            if (item.Hct.Chroma < 5.0) continue;
            if (item.Hct.Tone < 12.0 || item.Hct.Tone > 92.0) continue;

            int hueIdx = Math.Clamp((int)Math.Round(item.Hct.Hue) % 360, 0, 359);
            double proportionScore = excitedProportions[hueIdx] * 100.0 * 0.7;
            double chromaWeight = item.Hct.Chroma < 48.0 ? 0.1 : 0.3;
            double chromaScore = (item.Hct.Chroma - 48.0) * chromaWeight;
            double totalScore = proportionScore + chromaScore;

            // Normalize seed to a vibrant, readable mid-tone for clean preview swatches
            var normalized = HctColorEngine.ToColor(item.Hct.Hue, Math.Max(item.Hct.Chroma, 32.0), 45.0);
            scored.Add((normalized, item.Hct.Hue, totalScore));
        }

        // Fallback if wallpaper is monochrome/grayscale (e.g., B&W photography)
        if (scored.Count == 0 && candidates.Count > 0)
        {
            var dominant = candidates.OrderByDescending(x => x.Count).First();
            return [HctColorEngine.ToColor(dominant.Hct.Hue, Math.Max(dominant.Hct.Chroma, 8.0), 42.0)];
        }

        scored.Sort((a, b) => b.Score.CompareTo(a.Score));

        // Pick up to 4 distinct hue seeds separated by >= 28 degrees
        var chosen = new List<(Color Color, double Hue)>();
        foreach (var item in scored)
        {
            if (chosen.All(c => HueDistance(c.Hue, item.Hue) >= 28.0))
            {
                chosen.Add((item.Color, item.Hue));
                if (chosen.Count >= 4) break;
            }
        }

        return chosen.Select(x => x.Color).ToList();
    }

    private static double HueDistance(double a, double b)
    {
        double diff = Math.Abs(a - b) % 360.0;
        return diff > 180.0 ? 360.0 - diff : diff;
    }

    private void OnThemeFolderChanged(object sender, FileSystemEventArgs e)
    {
        ScheduleRefresh();
    }

    private void ScheduleRefresh()
    {
        _debounceTimer?.Dispose();
        _debounceTimer = new System.Threading.Timer(_ => RefreshNow(raiseEvent: true), null, 450, Timeout.Infinite);
    }

    private static string BuildSignature(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return "none";
        }

        try
        {
            var fi = new FileInfo(path);
            return $"{path}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}";
        }
        catch
        {
            return path;
        }
    }

    public void Dispose()
    {
        _debounceTimer?.Dispose();
        _transcodedWatcher?.Dispose();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, StringBuilder pvParam, uint fWinIni);
}
