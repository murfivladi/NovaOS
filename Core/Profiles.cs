using System.Security.Cryptography;
using System.Text.Json;

namespace NovaOS.Core;

/// <summary>Учётная запись NovaOS.</summary>
public class UserRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "Пользователь";
    public string Color { get; set; } = "#5BE7FF";
    public string Salt { get; set; }
    public string Hash { get; set; }
    public DateTime Created { get; set; } = DateTime.Now;

    public bool HasPassword => !string.IsNullOrEmpty(Hash);
    public string Initial => Name.Trim().Length > 0 ? Name.Trim()[..1].ToUpper() : "?";
}

/// <summary>
/// Пользователи NovaOS. У каждого своя папка: %LOCALAPPDATA%\NovaOS\users\&lt;id&gt;\
/// (fs.json, settings.json, данные браузера). Пароли хранятся только как PBKDF2-хеш с солью.
/// </summary>
public static class Profiles
{
    class Store
    {
        public List<UserRecord> Users { get; set; } = new();
        public string LastUserId { get; set; }
    }

    public static string Root => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NovaOS");
    static string StoreFile => System.IO.Path.Combine(Root, "users.json");

    static Store _store = new();
    public static IReadOnlyList<UserRecord> Users => _store.Users;
    public static UserRecord Current { get; private set; }

    public static string DirOf(UserRecord u) => System.IO.Path.Combine(Root, "users", u.Id);
    public static string CurrentDir => Current == null ? Root : DirOf(Current);

    static readonly string[] Colors = { "#5BE7FF", "#A78BFA", "#F472B6", "#FB923C", "#4ADE80", "#FACC15", "#60A5FA" };

    public static void Load()
    {
        try
        {
            if (File.Exists(StoreFile)) _store = JsonSerializer.Deserialize<Store>(File.ReadAllText(StoreFile)) ?? new Store();
        }
        catch { _store = new Store(); }

        if (_store.Users.Count == 0) MigrateLegacy();
        Current = _store.Users.FirstOrDefault(u => u.Id == _store.LastUserId) ?? _store.Users[0];
        Directory.CreateDirectory(CurrentDir);
    }

    /// <summary>Переезд данных версии 1–2 (общая папка) в папку первого пользователя.</summary>
    static void MigrateLegacy()
    {
        string name = "Пользователь";
        string legacySettings = System.IO.Path.Combine(Root, "settings.json");
        try
        {
            if (File.Exists(legacySettings))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(legacySettings));
                if (doc.RootElement.TryGetProperty("User", out var u) && !string.IsNullOrWhiteSpace(u.GetString())) name = u.GetString();
            }
        }
        catch { /* ignore */ }

        var user = new UserRecord { Name = name };
        _store.Users.Add(user);
        var dir = DirOf(user);
        Directory.CreateDirectory(dir);
        foreach (var f in new[] { "fs.json", "settings.json" })
        {
            var src = System.IO.Path.Combine(Root, f);
            try { if (File.Exists(src)) File.Move(src, System.IO.Path.Combine(dir, f)); } catch { /* ignore */ }
        }
        try
        {
            var oldBrowser = System.IO.Path.Combine(Root, "Browser");
            if (Directory.Exists(oldBrowser)) Directory.Move(oldBrowser, System.IO.Path.Combine(dir, "Browser"));
        }
        catch { /* ignore */ }
        _store.LastUserId = user.Id;
        Save();
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(StoreFile, JsonSerializer.Serialize(_store, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* ignore */ }
    }

    public static void SetCurrent(UserRecord u)
    {
        Current = u;
        _store.LastUserId = u.Id;
        Directory.CreateDirectory(CurrentDir);
        Save();
    }

    public static UserRecord Add(string name, string password)
    {
        var u = new UserRecord { Name = name.Trim(), Color = Colors[_store.Users.Count % Colors.Length] };
        if (!string.IsNullOrEmpty(password)) ApplyPassword(u, password);
        _store.Users.Add(u);
        Directory.CreateDirectory(DirOf(u));
        // Начальные настройки нового пользователя: его имя
        try
        {
            File.WriteAllText(System.IO.Path.Combine(DirOf(u), "settings.json"),
                JsonSerializer.Serialize(new Settings { User = u.Name, Accent = u.Color }));
        }
        catch { /* ignore */ }
        Save();
        return u;
    }

    /// <summary>Удалить пользователя вместе со всеми его файлами (не текущего).</summary>
    public static bool Remove(UserRecord u)
    {
        if (u == Current || _store.Users.Count <= 1) return false;
        _store.Users.Remove(u);
        try { Directory.Delete(DirOf(u), true); } catch { /* файлы заняты — останутся */ }
        Save();
        return true;
    }

    public static void Rename(UserRecord u, string name)
    {
        u.Name = name.Trim();
        Save();
    }

    public static void SetColor(UserRecord u, string color)
    {
        u.Color = color;
        Save();
    }

    /// <summary>Задать пароль (пустой — убрать пароль).</summary>
    public static void SetPassword(UserRecord u, string password)
    {
        if (string.IsNullOrEmpty(password)) { u.Salt = null; u.Hash = null; }
        else ApplyPassword(u, password);
        Save();
    }

    public static bool Verify(UserRecord u, string password)
    {
        if (!u.HasPassword) return true;
        try
        {
            var hash = Derive(password ?? "", Convert.FromBase64String(u.Salt));
            return CryptographicOperations.FixedTimeEquals(hash, Convert.FromBase64String(u.Hash));
        }
        catch { return false; }
    }

    static void ApplyPassword(UserRecord u, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        u.Salt = Convert.ToBase64String(salt);
        u.Hash = Convert.ToBase64String(Derive(password, salt));
    }

    static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, 120_000, HashAlgorithmName.SHA256, 32);
}
