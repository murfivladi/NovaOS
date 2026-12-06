using System.Text.Json;
using System.Windows.Media;

namespace NovaOS.Core;

/// <summary>Узел виртуальной файловой системы: папка или файл.</summary>
public class VNode
{
    public string Name { get; set; } = "";
    public bool Dir { get; set; }
    public string Content { get; set; } = "";
    public DateTime Modified { get; set; } = DateTime.Now;
    public List<VNode> Children { get; set; }
}

/// <summary>
/// NovaFS — собственная файловая система NovaOS.
/// Хранится одним JSON-файлом в %LOCALAPPDATA%\NovaOS\fs.json.
/// Изображения лежат в файлах как data:image/...;base64,...
/// </summary>
public static class Vfs
{
    public const string Desktop = "/Рабочий стол";
    public const string Docs = "/Документы";
    public const string Pics = "/Изображения";
    public const string Downloads = "/Загрузки";

    public static VNode Root { get; private set; }
    public static event Action Changed;

    /// <summary>Папка данных текущего пользователя.</summary>
    public static string DataDir => Profiles.CurrentDir;
    static string FsFile => System.IO.Path.Combine(DataDir, "fs.json");

    public static void Load()
    {
        try
        {
            if (File.Exists(FsFile)) Root = JsonSerializer.Deserialize<VNode>(File.ReadAllText(FsFile));
        }
        catch { Root = null; }
        if (Root == null || !Root.Dir) Root = CreateDefault();
        Root.Children ??= new List<VNode>();
        foreach (var d in new[] { Desktop, Docs, Pics, Downloads })
            if (Get(d) == null) Root.Children.Add(NewDir(Split(d)[0]));
    }

    public static void Reset()
    {
        Root = CreateDefault();
        Save();
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(FsFile, JsonSerializer.Serialize(Root));
        }
        catch { /* диск недоступен — работаем в памяти */ }
        Changed?.Invoke();
    }

    // ---------- Пути ----------
    public static string[] Split(string p) => (p ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
    public static string Join(string a, string b) => "/" + string.Join("/", Split(a).Concat(Split(b)));
    public static string Parent(string p) { var s = Split(p); return "/" + string.Join("/", s.Take(Math.Max(0, s.Length - 1))); }
    public static string NameOf(string p) => Split(p).LastOrDefault() ?? "";
    public static string Normalize(string p) => Resolve("/", p);

    /// <summary>Абсолютный путь из относительного (поддерживает . и ..).</summary>
    public static string Resolve(string cwd, string p)
    {
        if (string.IsNullOrWhiteSpace(p)) return Normalize2(cwd);
        p = p.Trim().Replace('\\', '/');
        if (p == "~") return "/";
        var parts = p.StartsWith("/") ? new List<string>() : Split(cwd).ToList();
        foreach (var s in Split(p))
        {
            if (s == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else if (s != ".") parts.Add(s);
        }
        return "/" + string.Join("/", parts);
    }

    static string Normalize2(string p) => "/" + string.Join("/", Split(p));

    // ---------- Чтение ----------
    public static VNode Get(string p)
    {
        var n = Root;
        foreach (var s in Split(p))
        {
            if (n == null || !n.Dir) return null;
            n = n.Children.FirstOrDefault(c => c.Name == s);
        }
        return n;
    }

    public static IEnumerable<VNode> List(string p) =>
        Get(p) is { Dir: true } d
            ? d.Children.OrderBy(c => !c.Dir).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList()
            : Enumerable.Empty<VNode>();

    public static string Read(string p) => Get(p) is { Dir: false } n ? n.Content : null;

    public static IEnumerable<(string Path, VNode Node)> Walk(string p = "/")
    {
        var n = Get(p);
        if (n is not { Dir: true }) yield break;
        foreach (var c in n.Children.ToList())
        {
            var cp = Join(p, c.Name);
            yield return (cp, c);
            if (c.Dir) foreach (var x in Walk(cp)) yield return x;
        }
    }

    // ---------- Запись ----------
    static void CheckName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new IOException("Пустое имя");
        if (name.Contains('/') || name.Contains('\\')) throw new IOException("Имя не может содержать / или \\");
    }

    public static void Write(string p, string content)
    {
        var name = NameOf(p);
        CheckName(name);
        if (Get(Parent(p)) is not { Dir: true } d) throw new IOException("Папка не найдена: " + Parent(p));
        var n = d.Children.FirstOrDefault(c => c.Name == name);
        if (n is { Dir: true }) throw new IOException("Это папка: " + name);
        if (n == null) { n = new VNode { Name = name }; d.Children.Add(n); }
        n.Content = content ?? "";
        n.Modified = DateTime.Now;
        Save();
    }

    public static void Mkdir(string p)
    {
        var name = NameOf(p);
        CheckName(name);
        if (Get(Parent(p)) is not { Dir: true } d) throw new IOException("Папка не найдена: " + Parent(p));
        if (d.Children.Any(c => c.Name == name)) throw new IOException("Уже существует: " + name);
        d.Children.Add(NewDir(name));
        Save();
    }

    public static bool Delete(string p)
    {
        if (Split(p).Length == 0) return false;
        var d = Get(Parent(p));
        var n = d?.Children.FirstOrDefault(c => c.Name == NameOf(p));
        if (n == null) return false;
        d.Children.Remove(n);
        Save();
        return true;
    }

    public static void Rename(string p, string newName)
    {
        CheckName(newName);
        var d = Get(Parent(p)) ?? throw new IOException("Не найдено");
        var n = d.Children.FirstOrDefault(c => c.Name == NameOf(p)) ?? throw new IOException("Не найдено");
        if (d.Children.Any(c => c.Name == newName)) throw new IOException("Такое имя уже есть");
        n.Name = newName;
        n.Modified = DateTime.Now;
        Save();
    }

    /// <summary>Перемещение: если dst — существующая папка, кладём внутрь, иначе это новый путь.</summary>
    public static void Move(string src, string dst)
    {
        var n = Get(src) ?? throw new IOException("Не найдено: " + src);
        if (Split(src).Length == 0) throw new IOException("Нельзя переместить корень");
        string target = Get(dst) is { Dir: true } ? Join(dst, n.Name) : dst;
        if ((target + "/").StartsWith(src + "/")) throw new IOException("Нельзя переместить папку внутрь себя");
        if (Get(target) != null) throw new IOException("Уже существует: " + target);
        if (Get(Parent(target)) is not { Dir: true } nd) throw new IOException("Папка не найдена: " + Parent(target));
        CheckName(NameOf(target));
        Get(Parent(src)).Children.Remove(n);
        n.Name = NameOf(target);
        nd.Children.Add(n);
        Save();
    }

    public static string Unique(string dir, string baseName, string ext = "")
    {
        var d = Get(dir);
        string name = baseName + ext;
        int i = 2;
        while (d?.Children.Any(c => c.Name == name) == true) name = $"{baseName} ({i++}){ext}";
        return name;
    }

    // ---------- Типы файлов ----------
    public static bool IsImage(VNode n) => n is { Dir: false } && n.Content?.StartsWith("data:image", StringComparison.Ordinal) == true;

    static bool IsCode(string name) =>
        new[] { ".cs", ".js", ".ts", ".py", ".json", ".html", ".css", ".xml", ".sh", ".bat", ".ps1" }
            .Contains(System.IO.Path.GetExtension(name).ToLowerInvariant());

    public static string GlyphFor(VNode n) =>
        n.Dir ? "" : IsImage(n) ? "" : IsCode(n.Name) ? "" : "";

    public static Color TintFor(VNode n) =>
        n.Dir ? Color.FromRgb(0xFB, 0xBF, 0x24) : IsImage(n) ? Color.FromRgb(0x60, 0xA5, 0xFA)
        : IsCode(n.Name) ? Color.FromRgb(0xA7, 0x8B, 0xFA) : Color.FromRgb(0xCB, 0xD5, 0xE1);

    public static long SizeOf(VNode n)
    {
        if (n.Dir) return n.Children.Sum(SizeOf);
        if (IsImage(n)) { int i = n.Content.IndexOf(','); return (n.Content.Length - i - 1) * 3L / 4; }
        return System.Text.Encoding.UTF8.GetByteCount(n.Content ?? "");
    }

    public static string SizeText(VNode n) => FormatBytes(SizeOf(n));

    public static string FormatBytes(long b) =>
        b < 1024 ? $"{b} Б" : b < 1024 * 1024 ? $"{b / 1024.0:0.#} КБ" : $"{b / 1024.0 / 1024:0.#} МБ";

    public static byte[] ImageBytes(VNode n)
    {
        int i = n.Content.IndexOf("base64,", StringComparison.Ordinal);
        return Convert.FromBase64String(n.Content[(i + 7)..]);
    }

    // ---------- Содержимое «из коробки» ----------
    static VNode NewDir(string name) => new() { Name = name, Dir = true, Children = new List<VNode>() };
    static VNode NewFile(string name, string content) => new() { Name = name, Content = content };

    static VNode CreateDefault()
    {
        var root = NewDir("");
        var desk = NewDir("Рабочий стол");
        desk.Children.Add(NewFile("Добро пожаловать.txt", Welcome));
        var docs = NewDir("Документы");
        docs.Children.Add(NewFile("Идеи.txt",
            "Идеи для NovaOS\n\n" +
            "[ ] Голосовой ассистент\n[ ] Магазин приложений\n[ ] Синхронизация файлов\n" +
            "[ ] Многопользовательский режим\n[x] Неоновые окна\n[x] Лаунчер с калькулятором\n"));
        docs.Children.Add(NewFile("hello.py", "# Код можно хранить, но не запускать :)\nprint(\"Привет из NovaOS\")\n"));
        root.Children.Add(desk);
        root.Children.Add(docs);
        root.Children.Add(NewDir("Изображения"));
        root.Children.Add(NewDir("Загрузки"));
        var sys = NewDir("Система");
        sys.Children.Add(NewFile("версия.txt", "NovaOS\nОболочка: WPF / .NET\n"));
        root.Children.Add(sys);
        return root;
    }

    const string Welcome =
@"Добро пожаловать в NovaOS ✦

Это операционная система внутри приложения: свои окна, док,
лаунчер, файловая система и программы.

ГОРЯЧИЕ КЛАВИШИ
  Ctrl+Space    лаунчер: приложения, файлы, калькулятор
  F3            обзор окон и рабочих столов
  Ctrl+Alt+← →  переключить рабочий стол
  Ctrl+Alt+A    центр управления
  Ctrl+Alt+T    терминал
  Ctrl+Alt+L    заблокировать
  F11           полноэкранный / оконный режим
  Alt+F4        закрыть активное окно

ОКНА
  • тащите за заголовок к верхнему краю — развернуть
  • к левому или правому краю — на половину экрана
  • двойной щелчок по заголовку — развернуть / восстановить

ФАЙЛЫ
  Всё хранится в %LOCALAPPDATA%\NovaOS\fs.json.
  В «Файлах» можно импортировать файлы из Windows и экспортировать обратно.

Попробуйте в терминале: help, neofetch, tree, calc sqrt(2)*10
";
}
