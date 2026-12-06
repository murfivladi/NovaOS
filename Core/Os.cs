using System.Windows.Media;
using NovaOS.Apps;

namespace NovaOS.Core;

/// <summary>Описание приложения NovaOS.</summary>
public record AppInfo(string Id, string Name, string Glyph, Color Tint, Func<string, AppBase> Create,
                      bool Hidden = false, bool Single = false, bool Store = false,
                      string Description = "", string Category = "", string Source = "NovaOS");

/// <summary>Атрибут для приложений-модулей (.dll в папке модулей).</summary>
[AttributeUsage(AttributeTargets.Class)]
public class NovaAppAttribute : Attribute
{
    public NovaAppAttribute(string id, string name) { Id = id; Name = name; }
    public string Id { get; }
    public string Name { get; }
    public string Glyph { get; set; } = "\uE74C";
    public string Color { get; set; } = "#38BDF8";
    public string Description { get; set; } = "";
}

/// <summary>Загруженный модуль.</summary>
public record ModuleInfo(string File, string Status, int Apps, bool Ok);

/// <summary>Реестр приложений: встроенные, из Магазина и модули.</summary>
public static class AppRegistry
{
    static Color H(string hex) => Theme.Parse(hex);

    public static readonly List<AppInfo> All = new()
    {
        new("files",    "Файлы",       "", H("#FBBF24"), arg => new FilesApp(arg)),
        new("browser",  "Браузер",     "\uE774", H("#38BDF8"), arg => new BrowserApp(arg)),
        new("notes",    "Заметки",     "", H("#FDE68A"), arg => new NotesApp(arg)),
        new("terminal", "Терминал",    "", H("#4ADE80"), arg => new TerminalApp()),
        new("calc",     "Калькулятор", "", H("#FB923C"), arg => new CalculatorApp()),
        new("monitor",  "Монитор",     "", H("#F472B6"), arg => new MonitorApp(), Single: true),
        new("paint",    "Скетч",       "", H("#A78BFA"), arg => new PaintApp()),
        new("snake",    "Змейка",      "", H("#34D399"), arg => new SnakeApp()),
        new("settings", "Параметры",   "", H("#94A3B8"), arg => new SettingsApp(arg), Single: true),
        new("viewer",   "Фото",        "", H("#60A5FA"), arg => new ViewerApp(arg), Hidden: true),
        new("nova",     "Nova",        "\uE734", H("#C084FC"), arg => new AssistantApp(arg), Single: true),
        new("store",    "Магазин",     "\uE719", H("#2DD4BF"), arg => new StoreApp(), Single: true),

        // ----- Каталог Магазина (ставятся по желанию) -----
        new("weather", "Погода", "\uE706", H("#38BDF8"), arg => new WeatherApp(arg), Store: true, Single: true,
            Description: "Погода сейчас и прогноз на неделю для любого города. Данные Open-Meteo.", Category: "Утилиты"),
        new("clock", "Часы", "\uE916", H("#F59E0B"), arg => new ClockApp(), Store: true, Single: true,
            Description: "Таймер, секундомер с кругами и мировое время.", Category: "Утилиты"),
        new("synth", "Синтезатор", "\uE8D6", H("#E879F9"), arg => new SynthApp(), Store: true, Single: true,
            Description: "Неоновое пианино: играйте мышью или клавиатурой, звук синтезируется в реальном времени.", Category: "Музыка"),
    };

    public static readonly string[] Pinned = { "files", "browser", "nova", "notes", "terminal", "calc", "monitor", "paint", "snake", "store", "settings" };

    public static event Action Changed;

    public static AppInfo Get(string id) => All.FirstOrDefault(a => a.Id == id);

    public static bool IsInstalled(AppInfo a) => !a.Store || Settings.Current.InstalledApps.Contains(a.Id);

    /// <summary>Приложения, которые можно запускать: не скрытые и установленные.</summary>
    public static IEnumerable<AppInfo> Available => All.Where(a => !a.Hidden && IsInstalled(a));

    /// <summary>Что показывать в доке: закреплённые + установленные из Магазина + модули.</summary>
    public static IEnumerable<string> DockApps =>
        Pinned.Concat(All.Where(a => (a.Store || a.Source != "NovaOS") && IsInstalled(a) && !a.Hidden).Select(a => a.Id)).Distinct();

    public static void Install(string id)
    {
        if (!Settings.Current.InstalledApps.Contains(id)) Settings.Current.InstalledApps.Add(id);
        Settings.Save();
        Changed?.Invoke();
    }

    public static void Uninstall(string id)
    {
        foreach (var w in Os.Shell.WM.Of(id)) _ = w.CloseAsync(true);
        Settings.Current.InstalledApps.Remove(id);
        Settings.Save();
        Changed?.Invoke();
    }

    // ----- Модули -----
    public static string ModulesDir => System.IO.Path.Combine(Profiles.Root, "Modules");
    public static readonly List<ModuleInfo> Modules = new();
    static readonly HashSet<string> LoadedFiles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Подхватить новые .dll из папки модулей (уже загруженные пропускаются).</summary>
    public static void LoadModules()
    {
        try { Directory.CreateDirectory(ModulesDir); } catch { return; }
        foreach (var file in Directory.GetFiles(ModulesDir, "*.dll"))
        {
            if (LoadedFiles.Contains(file)) continue;
            LoadedFiles.Add(file);
            var name = System.IO.Path.GetFileName(file);
            try
            {
                var asm = System.Reflection.Assembly.LoadFrom(file);
                int count = 0;
                foreach (var t in asm.GetExportedTypes())
                {
                    if (!typeof(AppBase).IsAssignableFrom(t) || t.IsAbstract) continue;
                    if (t.GetCustomAttributes(typeof(NovaAppAttribute), false).FirstOrDefault() is not NovaAppAttribute attr) continue;
                    if (Get(attr.Id) != null) continue;
                    var type = t;
                    Func<string, AppBase> create = arg =>
                        type.GetConstructor(new[] { typeof(string) }) != null
                            ? (AppBase)Activator.CreateInstance(type, arg)
                            : (AppBase)Activator.CreateInstance(type);
                    All.Add(new AppInfo(attr.Id, attr.Name, attr.Glyph, Theme.Parse(attr.Color), create,
                        Description: attr.Description, Category: "Модуль", Source: name));
                    count++;
                }
                Modules.Add(new ModuleInfo(name, count > 0 ? $"Загружен, приложений: {count}" : "Нет приложений с атрибутом [NovaApp]", count, count > 0));
            }
            catch (Exception e)
            {
                Modules.Add(new ModuleInfo(name, "Ошибка: " + (e.InnerException?.Message ?? e.Message), 0, false));
            }
        }
        Changed?.Invoke();
    }
}

/// <summary>«Системные вызовы» NovaOS, доступные любому приложению.</summary>
public static class Os
{
    public static MainWindow Shell { get; set; }

    public static OsWindow Open(string id, string arg = null)
    {
        var info = AppRegistry.Get(id);
        if (info == null) { Notify("Нет такого приложения", id); return null; }
        if (!AppRegistry.IsInstalled(info)) { Notify("«" + info.Name + "» не установлено", "Установите его в Магазине", "\uE719"); Open("store"); return null; }
        if (info.Single && Shell.WM.Of(id).FirstOrDefault() is { } existing)
        {
            Shell.WM.Activate(existing);
            if (!string.IsNullOrEmpty(arg)) existing.App.OnArgument(arg);
            return existing;
        }
        try
        {
            return Shell.WM.Open(info, info.Create(arg));
        }
        catch (Exception e)
        {
            Notify("Не удалось запустить «" + info.Name + "»", e.Message);
            return null;
        }
    }

    public static void OpenFile(string path)
    {
        var n = Vfs.Get(path);
        if (n == null) { Notify("Не найдено", path); return; }
        if (n.Dir) Open("files", path);
        else if (Vfs.IsImage(n)) Open("viewer", path);
        else
        {
            var already = Shell.WM.Of("notes").FirstOrDefault(w => (w.App as NotesApp)?.FilePath == path);
            if (already != null) Shell.WM.Activate(already);
            else Open("notes", path);
        }
    }

    public static void Notify(string title, string text, string glyph = null) => Shell?.Notify(title, text, glyph);
    public static Task<string> Ask(string title, string label, string def = "") => Shell.Ask(title, label, def);
    public static Task<bool> Confirm(string title, string text, string ok = "OK", bool danger = false) => Shell.Confirm(title, text, ok, danger);
    public static Task<string> AskPassword(string title, string label, bool confirm = false) => Shell.AskPassword(title, label, confirm);
    public static Task<int> Choose(string title, string text, params string[] options) => Shell.Choose(title, text, options);

    // ----- Общие действия с файлами -----
    public static async void Rename(string path)
    {
        var n = Vfs.Get(path);
        if (n == null) return;
        var name = await Ask("Переименовать", "Новое имя:", n.Name);
        if (name == null || name == n.Name) return;
        try { Vfs.Rename(path, name); }
        catch (Exception e) { Notify("Не удалось переименовать", e.Message); }
    }

    public static async void Delete(string path)
    {
        var n = Vfs.Get(path);
        if (n == null) return;
        string what = n.Dir ? $"папку «{n.Name}» со всем содержимым" : $"файл «{n.Name}»";
        if (await Confirm("Удаление", $"Удалить {what}? Это действие нельзя отменить.", "Удалить", true))
            Vfs.Delete(path);
    }

    public static void ExportToWindows(string path)
    {
        var n = Vfs.Get(path);
        if (n == null || n.Dir) return;
        var dlg = new Microsoft.Win32.SaveFileDialog { FileName = n.Name, Title = "Экспорт из NovaOS" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            if (Vfs.IsImage(n)) File.WriteAllBytes(dlg.FileName, Vfs.ImageBytes(n));
            else File.WriteAllText(dlg.FileName, n.Content);
            Notify("Экспорт завершён", dlg.FileName, "");
        }
        catch (Exception e) { Notify("Ошибка экспорта", e.Message); }
    }

    public static void ImportFromWindows(string dir)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Multiselect = true, Title = "Импорт в NovaOS",
            Filter = "Текст и изображения|*.txt;*.md;*.json;*.csv;*.log;*.ini;*.xml;*.html;*.css;*.js;*.ts;*.py;*.cs;*.png;*.jpg;*.jpeg;*.gif;*.bmp|Все файлы|*.*"
        };
        if (dlg.ShowDialog() != true) return;
        int ok = 0;
        foreach (var f in dlg.FileNames)
        {
            try
            {
                var fi = new FileInfo(f);
                if (fi.Length > 8 * 1024 * 1024) { Notify("Слишком большой файл", fi.Name + " больше 8 МБ"); continue; }
                var ext = fi.Extension.ToLowerInvariant();
                string content;
                if (ext is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp")
                {
                    string mime = ext switch { ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".bmp" => "image/bmp", _ => "image/png" };
                    content = $"data:{mime};base64," + Convert.ToBase64String(File.ReadAllBytes(f));
                }
                else content = File.ReadAllText(f);
                var name = Vfs.Unique(dir, System.IO.Path.GetFileNameWithoutExtension(f), fi.Extension);
                Vfs.Write(Vfs.Join(dir, name), content);
                ok++;
            }
            catch (Exception e) { Notify("Ошибка импорта", e.Message); }
        }
        if (ok > 0) Notify("Импорт завершён", $"Файлов: {ok} → {dir}", "");
    }

    /// <summary>Контекстное меню файла или папки.</summary>
    public static List<MenuEntry> FileMenu(string path)
    {
        var n = Vfs.Get(path);
        var items = new List<MenuEntry> { new("", "Открыть", () => OpenFile(path)) };
        if (n is { Dir: false } && !Vfs.IsImage(n)) items.Add(new("", "Открыть в Заметках", () => Open("notes", path)));
        items.Add(new("", "Переименовать", () => Rename(path)));
        items.Add(new("", "Копировать путь", () => { try { System.Windows.Clipboard.SetText(path); } catch { } }));
        if (n is { Dir: false }) items.Add(new("", "Экспорт в Windows…", () => ExportToWindows(path)));
        items.Add(null);
        items.Add(new("", "Удалить", () => Delete(path), true));
        return items;
    }
}
