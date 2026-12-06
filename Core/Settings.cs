using System.Text.Json;

namespace NovaOS.Core;

/// <summary>Настройки NovaOS, хранятся в %LOCALAPPDATA%\NovaOS\settings.json.</summary>
public class Settings
{
    public string User { get; set; } = "Пользователь";
    public string Accent { get; set; } = "#5BE7FF";
    public int Wallpaper { get; set; }
    public bool AnimatedBg { get; set; } = true;
    public bool LauncherBlur { get; set; } = true;
    public int SnakeBest { get; set; }
    public bool Sounds { get; set; } = true;
    public bool DoNotDisturb { get; set; }
    public bool NightLight { get; set; }
    public string SearchEngine { get; set; } = "Google";
    public List<string> BrowserHistory { get; set; } = new();

    // Nova (ИИ-ассистент, polza.ai). Ключ хранится зашифрованным через Windows DPAPI.
    public string AiKeyProtected { get; set; }
    public string AiModel { get; set; } = "openai/gpt-4o";
    public bool AiTools { get; set; } = true;

    // Магазин приложений: установленные приложения из каталога
    public List<string> InstalledApps { get; set; } = new();

    // Обновления
    public string UpdateRepo { get; set; } = "";
    public string WeatherCity { get; set; } = "Москва";
    public bool AutoUpdateCheck { get; set; } = true;
    public DateTime LastUpdateCheck { get; set; }

    public static Settings Current { get; set; } = new();
    static string FilePath => System.IO.Path.Combine(Vfs.DataDir, "settings.json");

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                Current = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { Current = new Settings(); }
        Current.Wallpaper = Math.Clamp(Current.Wallpaper, 0, Theme.Palettes.Length - 1);
        if (string.IsNullOrWhiteSpace(Current.User)) Current.User = "Пользователь";
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Vfs.DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* ignore */ }
    }
}
