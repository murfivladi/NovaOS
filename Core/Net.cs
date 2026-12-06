using System.Globalization;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace NovaOS.Core;

/// <summary>Общий HTTP-клиент NovaOS.</summary>
public static class Net
{
    public static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("NovaOS/" + AppVersion.Current);
        return c;
    }

    public static async Task<JsonNode> GetJson(string url, CancellationToken ct = default)
    {
        using var r = await Http.GetAsync(url, ct);
        r.EnsureSuccessStatusCode();
        return JsonNode.Parse(await r.Content.ReadAsStringAsync(ct));
    }
}

/// <summary>Шифрование секретов (API-ключей) средствами Windows DPAPI: расшифровать может только этот пользователь Windows.</summary>
public static class Secret
{
    public static string Protect(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return null;
        try
        {
            var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Encoding.UTF8.GetBytes("NovaOS"), DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(data);
        }
        catch { return null; }
    }

    public static string Unprotect(string blob)
    {
        if (string.IsNullOrEmpty(blob)) return null;
        try
        {
            var data = ProtectedData.Unprotect(Convert.FromBase64String(blob), Encoding.UTF8.GetBytes("NovaOS"), DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(data);
        }
        catch { return null; }
    }
}

/// <summary>Погода через Open-Meteo (бесплатно, без ключа).</summary>
public static class Weather
{
    public record Place(string Name, string Country, double Lat, double Lon);
    public record Day(DateTime Date, int Code, double Max, double Min);
    public record Report(Place Place, double Temp, double Feels, int Code, double Wind, int Humidity, bool IsDay, List<Day> Days);

    static string F(double v) => v.ToString(CultureInfo.InvariantCulture);

    public static async Task<Place> Find(string city, CancellationToken ct = default)
    {
        var j = await Net.GetJson($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(city)}&count=1&language=ru&format=json", ct);
        var r = j?["results"]?[0];
        if (r == null) return null;
        return new Place((string)r["name"], (string)r["country"] ?? "", (double)r["latitude"], (double)r["longitude"]);
    }

    public static async Task<Report> Get(Place p, CancellationToken ct = default)
    {
        var url = $"https://api.open-meteo.com/v1/forecast?latitude={F(p.Lat)}&longitude={F(p.Lon)}" +
                  "&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m,is_day" +
                  "&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=7&wind_speed_unit=ms";
        var j = await Net.GetJson(url, ct);
        var c = j["current"];
        var d = j["daily"];
        var days = new List<Day>();
        var times = d["time"].AsArray();
        for (int i = 0; i < times.Count; i++)
            days.Add(new Day(DateTime.Parse((string)times[i], CultureInfo.InvariantCulture), (int)d["weather_code"][i],
                (double)d["temperature_2m_max"][i], (double)d["temperature_2m_min"][i]));
        return new Report(p, (double)c["temperature_2m"], (double)c["apparent_temperature"], (int)c["weather_code"],
            (double)c["wind_speed_10m"], (int)c["relative_humidity_2m"], (int)c["is_day"] == 1, days);
    }

    /// <summary>Описание по коду WMO.</summary>
    public static string Describe(int code) => code switch
    {
        0 => "Ясно",
        1 => "Преимущественно ясно",
        2 => "Переменная облачность",
        3 => "Пасмурно",
        45 or 48 => "Туман",
        51 or 53 or 55 => "Морось",
        56 or 57 => "Ледяная морось",
        61 => "Небольшой дождь",
        63 => "Дождь",
        65 => "Сильный дождь",
        66 or 67 => "Ледяной дождь",
        71 => "Небольшой снег",
        73 => "Снег",
        75 => "Сильный снег",
        77 => "Снежная крупа",
        80 or 81 or 82 => "Ливень",
        85 or 86 => "Снегопад",
        95 => "Гроза",
        96 or 99 => "Гроза с градом",
        _ => "Погода"
    };

    /// <summary>Значок (Segoe Fluent Icons) по коду WMO.</summary>
    public static string Glyph(int code, bool day = true) => code switch
    {
        0 or 1 => day ? "" : "",
        2 => day ? "" : "",
        3 => "",
        45 or 48 => "",
        >= 51 and <= 67 => "",
        >= 71 and <= 77 => "",
        >= 80 and <= 82 => "",
        85 or 86 => "",
        >= 95 => "",
        _ => ""
    };
}

/// <summary>Версия сборки и адрес репозитория обновлений (задаётся при сборке в GitHub Actions).</summary>
public static class AppVersion
{
    public static Version Current { get; } = typeof(AppVersion).Assembly.GetName().Version ?? new Version(1, 0);

    public static string Text => $"{Current.Major}.{Current.Minor}.{Math.Max(0, Current.Build)}";

    /// <summary>owner/repo на GitHub, из метаданных сборки (-p:NovaUpdateRepo=...) или из настроек.</summary>
    public static string BuiltInRepo =>
        typeof(AppVersion).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .OfType<System.Reflection.AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "UpdateRepo")?.Value ?? "";
}
