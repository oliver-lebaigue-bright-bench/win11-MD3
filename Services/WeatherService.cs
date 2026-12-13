using System.Net.Http;
using System.Text.Json;

namespace Win11Md3.Services;

public sealed record WeatherSnapshot(
    bool IsLive,
    string TemperatureText,
    string ConditionText,
    string LocationText,
    string IconKind, // "Sun", "Cloud", "Rain", "Snow", "Offline"
    DateTime UpdatedAt
);

/// <summary>
/// Fetches live weather via keyless Open-Meteo (using approximate IP geolocation)
/// with honest offline fallback so we never show fake hardcoded mockup weather.
/// </summary>
public sealed class WeatherService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(5)
    };

    public WeatherSnapshot Current { get; private set; } = new(
        IsLive: false,
        TemperatureText: "--°",
        ConditionText: "Weather",
        LocationText: "Checking...",
        IconKind: "Offline",
        UpdatedAt: DateTime.Now
    );

    public event EventHandler<WeatherSnapshot>? WeatherUpdated;

    public async Task RefreshAsync()
    {
        try
        {
            using var geoResp = await Http.GetAsync("https://ipwho.is/?fields=success,city,latitude,longitude");
            if (!geoResp.IsSuccessStatusCode)
            {
                SetOffline("Offline");
                return;
            }

            using var geoDoc = JsonDocument.Parse(await geoResp.Content.ReadAsStringAsync());
            if (!geoDoc.RootElement.TryGetProperty("latitude", out var latEl) ||
                !geoDoc.RootElement.TryGetProperty("longitude", out var lonEl))
            {
                SetOffline("Offline");
                return;
            }

            double lat = latEl.GetDouble();
            double lon = lonEl.GetDouble();
            string city = geoDoc.RootElement.TryGetProperty("city", out var cityEl)
                ? cityEl.GetString() ?? "Local"
                : "Local";

            string url = FormattableString.Invariant(
                $"https://api.open-meteo.com/v1/forecast?latitude={lat:F4}&longitude={lon:F4}&current=temperature_2m,weather_code");

            using var wResp = await Http.GetAsync(url);
            if (!wResp.IsSuccessStatusCode)
            {
                SetOffline("Offline");
                return;
            }

            using var wDoc = JsonDocument.Parse(await wResp.Content.ReadAsStringAsync());
            var cur = wDoc.RootElement.GetProperty("current");
            double tempC = cur.GetProperty("temperature_2m").GetDouble();
            int code = cur.GetProperty("weather_code").GetInt32();

            var (condition, kind) = DecodeWmoCode(code);
            Current = new WeatherSnapshot(
                IsLive: true,
                TemperatureText: $"{Math.Round(tempC)}°C",
                ConditionText: condition,
                LocationText: city,
                IconKind: kind,
                UpdatedAt: DateTime.Now
            );
            WeatherUpdated?.Invoke(this, Current);
        }
        catch
        {
            SetOffline("Offline");
        }
    }

    private void SetOffline(string label)
    {
        Current = new WeatherSnapshot(
            IsLive: false,
            TemperatureText: "--°",
            ConditionText: label,
            LocationText: "No weather feed",
            IconKind: "Offline",
            UpdatedAt: DateTime.Now
        );
        WeatherUpdated?.Invoke(this, Current);
    }

    private static (string Condition, string Kind) DecodeWmoCode(int code) => code switch
    {
        0 => ("Clear", "Sun"),
        1 or 2 => ("Partly cloudy", "Cloud"),
        3 => ("Overcast", "Cloud"),
        45 or 48 => ("Fog", "Cloud"),
        51 or 53 or 55 or 61 or 63 or 65 or 80 or 81 or 82 => ("Rain", "Rain"),
        71 or 73 or 75 or 77 or 85 or 86 => ("Snow", "Snow"),
        95 or 96 or 99 => ("Storm", "Rain"),
        _ => ("Cloudy", "Cloud")
    };
}
