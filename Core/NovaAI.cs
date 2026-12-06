using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows.Media;

namespace NovaOS.Core;

public class NovaAIException : Exception
{
    public NovaAIException(string message) : base(message) { }
}

/// <summary>Клиент polza.ai (OpenAI-совместимый API) для ассистента Nova.</summary>
public static class NovaAI
{
    public const string BaseUrl = "https://polza.ai/api/v1";

    public static string Key
    {
        get => Secret.Unprotect(Settings.Current.AiKeyProtected);
        set
        {
            Settings.Current.AiKeyProtected = Secret.Protect(value?.Trim());
            Settings.Save();
        }
    }

    public static bool HasKey => !string.IsNullOrWhiteSpace(Key);

    public static string MaskedKey
    {
        get
        {
            var k = Key;
            return string.IsNullOrEmpty(k) ? "не задан" : (k.Length > 8 ? k[..4] + "••••••" + k[^4..] : "••••••");
        }
    }

    public static async Task<JsonObject> Complete(JsonArray messages, bool withTools, CancellationToken ct)
    {
        var key = Key;
        if (string.IsNullOrWhiteSpace(key)) throw new NovaAIException("Не задан API-ключ polza.ai. Откройте Параметры → Nova.");
        var body = new JsonObject
        {
            ["model"] = string.IsNullOrWhiteSpace(Settings.Current.AiModel) ? "openai/gpt-4o" : Settings.Current.AiModel,
            ["messages"] = messages,
            ["max_tokens"] = 1800,
        };
        if (withTools)
        {
            body["tools"] = NovaTools.Schema();
            body["tool_choice"] = "auto";
        }
        using var req = new HttpRequestMessage(HttpMethod.Post, BaseUrl + "/chat/completions")
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
        HttpResponseMessage resp;
        try { resp = await Net.Http.SendAsync(req, ct); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new NovaAIException("polza.ai не ответил вовремя. Попробуйте ещё раз."); }
        catch (HttpRequestException e) { throw new NovaAIException("Нет связи с polza.ai: " + e.Message); }

        var text = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) throw new NovaAIException(DescribeError((int)resp.StatusCode, text));
        try { return JsonNode.Parse(text).AsObject(); }
        catch { throw new NovaAIException("Непонятный ответ сервера."); }
    }

    static string DescribeError(int status, string body)
    {
        string code = null, msg = null;
        try
        {
            var j = JsonNode.Parse(body);
            code = (string)j?["error"]?["code"];
            msg = (string)j?["error"]?["message"];
        }
        catch { /* не JSON */ }
        return (status, code) switch
        {
            (401, _) or (_, "UNAUTHORIZED") => "Неверный API-ключ polza.ai. Проверьте его в Параметрах → Nova.",
            (402, _) or (_, "INSUFFICIENT_BALANCE") => "На балансе polza.ai недостаточно средств.",
            (429, _) or (_, "TOO_MANY_REQUESTS") => "Слишком много запросов. Подождите немного.",
            (404, _) => "Модель не найдена: " + Settings.Current.AiModel + ". Выберите другую в Параметрах → Nova.",
            _ => $"Ошибка polza.ai ({status}): {msg ?? body}"
        };
    }

    /// <summary>Список моделей, доступных по ключу.</summary>
    public static async Task<List<string>> Models(CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, BaseUrl + "/models");
        var key = Key;
        if (!string.IsNullOrEmpty(key)) req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
        using var resp = await Net.Http.SendAsync(req, ct);
        var j = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct));
        var list = new List<string>();
        foreach (var m in j?["data"]?.AsArray() ?? new JsonArray())
        {
            var type = (string)m?["type"];
            if (type != null && type != "chat") continue;
            if (m?["id"] is JsonValue id) list.Add(id.GetValue<string>());
        }
        return list;
    }

    /// <summary>Текст из content (строка или массив частей).</summary>
    public static string TextOf(JsonNode n)
    {
        if (n is JsonValue v && v.TryGetValue<string>(out var s)) return s;
        if (n is JsonArray a) return string.Concat(a.Select(p => (string)p?["text"] ?? ""));
        return "";
    }

    public static string SystemPrompt()
    {
        var ru = new CultureInfo("ru-RU");
        var apps = string.Join(", ", AppRegistry.Available.Select(a => $"{a.Id} ({a.Name})"));
        return
$@"Ты — Nova, встроенный ИИ-ассистент операционной системы NovaOS (футуристичная оболочка, работающая поверх Windows).
Пользователь: {Settings.Current.User}. Сейчас {DateTime.Now.ToString("dddd, d MMMM yyyy, HH:mm", ru)}.
Отвечай по-русски, коротко, дружелюбно и по делу. Обычный текст без Markdown-таблиц и заголовков; для списков используй «• », для выделения **жирный**.
{(Settings.Current.AiTools ? $@"Ты управляешь системой через инструменты. Если пользователь просит что-то сделать — сделай это инструментом, а не объясняй, как сделать самому. Не выдумывай результаты: опирайся на ответы инструментов.
Файловая система NovaFS: пути вида /Документы/имя.txt; папки /Рабочий стол, /Документы, /Изображения, /Загрузки.
Приложения: {apps}.
Удаление файлов система подтверждает у пользователя сама." : "Управление системой отключено в настройках — только отвечай на вопросы.")}";
    }
}

/// <summary>Инструменты (function calling), через которые Nova управляет NovaOS.</summary>
public static class NovaTools
{
    static JsonObject Fn(string name, string description, JsonObject props = null, params string[] required) => new()
    {
        ["type"] = "function",
        ["function"] = new JsonObject
        {
            ["name"] = name,
            ["description"] = description,
            ["parameters"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = props ?? new JsonObject(),
                ["required"] = new JsonArray(required.Select(r => (JsonNode)r).ToArray())
            }
        }
    };

    static JsonObject Str(string description, params string[] enumValues)
    {
        var o = new JsonObject { ["type"] = "string", ["description"] = description };
        if (enumValues.Length > 0) o["enum"] = new JsonArray(enumValues.Select(v => (JsonNode)v).ToArray());
        return o;
    }

    public static JsonArray Schema() => new()
    {
        Fn("open_app", "Открыть приложение NovaOS.", new JsonObject
        {
            ["app"] = Str("id приложения", AppRegistry.Available.Select(a => a.Id).ToArray()),
            ["argument"] = Str("Необязательно: путь к файлу/папке или адрес для браузера")
        }, "app"),
        Fn("open_url", "Открыть сайт или поиск в интернете во встроенном браузере.", new JsonObject
        {
            ["query_or_url"] = Str("Адрес сайта или поисковый запрос")
        }, "query_or_url"),
        Fn("create_file", "Создать или перезаписать текстовый файл в NovaFS (например заметку, список, текст).", new JsonObject
        {
            ["path"] = Str("Путь, например /Документы/Покупки.txt. Если указано только имя — файл попадёт в /Документы"),
            ["content"] = Str("Содержимое файла"),
            ["open"] = new JsonObject { ["type"] = "boolean", ["description"] = "Открыть файл после создания" }
        }, "path", "content"),
        Fn("read_file", "Прочитать текстовый файл из NovaFS.", new JsonObject { ["path"] = Str("Путь к файлу") }, "path"),
        Fn("list_folder", "Показать содержимое папки NovaFS.", new JsonObject { ["path"] = Str("Путь к папке, например /Документы") }, "path"),
        Fn("find_files", "Найти файлы и папки NovaFS по части имени.", new JsonObject { ["query"] = Str("Часть имени") }, "query"),
        Fn("delete_path", "Удалить файл или папку NovaFS (пользователь подтвердит).", new JsonObject { ["path"] = Str("Путь") }, "path"),
        Fn("system_info", "Текущее состояние компьютера: загрузка ЦП, память, батарея, время работы, окна NovaOS."),
        Fn("get_weather", "Текущая погода и прогноз на неделю для города.", new JsonObject { ["city"] = Str("Город, например Рим") }, "city"),
        Fn("set_setting", "Изменить настройку системы.", new JsonObject
        {
            ["name"] = Str("Настройка", "accent_color", "wallpaper", "night_light", "do_not_disturb", "sounds", "animated_background", "volume", "search_engine"),
            ["value"] = Str("Значение: цвет #RRGGBB; номер обоев 1-6 или название (Аврора, Туманность, Марс, Глубина, Биолюм, Графит); on/off; громкость 0-100; поисковик Google/Яндекс/Bing/DuckDuckGo")
        }, "name", "value"),
        Fn("windows", "Управление окнами и рабочими столами.", new JsonObject
        {
            ["action"] = Str("Действие", "list", "close", "minimize", "maximize", "overview", "switch_desktop", "new_desktop"),
            ["target"] = Str("Часть заголовка окна (для close/minimize/maximize) или номер стола (для switch_desktop)")
        }, "action"),
        Fn("calculate", "Точно вычислить математическое выражение.", new JsonObject { ["expression"] = Str("Например (2+3)*sqrt(16)") }, "expression"),
        Fn("notify", "Показать системное уведомление.", new JsonObject { ["title"] = Str("Заголовок"), ["text"] = Str("Текст") }, "title", "text"),
        Fn("lock_screen", "Заблокировать экран."),
    };

    /// <summary>Короткая подпись для ленты чата: что сделала Nova.</summary>
    public static string Describe(string name, JsonObject a) => name switch
    {
        "open_app" => "Открываю «" + (AppRegistry.Get((string)a?["app"])?.Name ?? (string)a?["app"]) + "»",
        "open_url" => "Открываю в браузере: " + (string)a?["query_or_url"],
        "create_file" => "Создаю файл " + (string)a?["path"],
        "read_file" => "Читаю " + (string)a?["path"],
        "list_folder" => "Смотрю папку " + (string)a?["path"],
        "find_files" => "Ищу файлы: " + (string)a?["query"],
        "delete_path" => "Удаление " + (string)a?["path"],
        "system_info" => "Проверяю состояние системы",
        "get_weather" => "Узнаю погоду: " + (string)a?["city"],
        "set_setting" => $"Меняю настройку: {(string)a?["name"]} → {(string)a?["value"]}",
        "windows" => "Окна: " + (string)a?["action"],
        "calculate" => "Считаю " + (string)a?["expression"],
        "notify" => "Уведомление",
        "lock_screen" => "Блокирую экран",
        _ => name
    };

    public static string Glyph(string name) => name switch
    {
        "open_app" => "", "open_url" => "", "create_file" => "", "read_file" => "",
        "list_folder" or "find_files" => "", "delete_path" => "", "system_info" => "",
        "get_weather" => "", "set_setting" => "", "windows" => "", "calculate" => "",
        "notify" => "", "lock_screen" => "", _ => ""
    };

    static string Path(JsonObject a, string key = "path")
    {
        var p = ((string)a?[key] ?? "").Trim();
        if (p.Length == 0) return "/";
        return p.StartsWith("/") ? Vfs.Normalize(p) : Vfs.Join(Vfs.Docs, p);
    }

    static bool On(string v) => v?.Trim().ToLowerInvariant() is "on" or "true" or "1" or "вкл" or "включить" or "да" or "yes";

    public static async Task<string> Run(string name, JsonObject a)
    {
        switch (name)
        {
            case "open_app":
            {
                var id = (string)a?["app"];
                if (AppRegistry.Get(id) == null) return "Нет такого приложения: " + id;
                var w = Os.Open(id, (string)a?["argument"]);
                return w != null ? "Открыто: " + w.Title : "Не удалось открыть";
            }
            case "open_url":
                Os.Open("browser", (string)a?["query_or_url"]);
                return "Открыто в браузере";
            case "create_file":
            {
                var p = Path(a);
                if (!System.IO.Path.HasExtension(p)) p += ".txt";
                Vfs.Write(p, (string)a?["content"] ?? "");
                if (a?["open"] is JsonValue o && o.TryGetValue<bool>(out var open) && open) Os.OpenFile(p);
                return "Файл сохранён: " + p;
            }
            case "read_file":
            {
                var n = Vfs.Get(Path(a));
                if (n == null || n.Dir) return "Файл не найден";
                if (Vfs.IsImage(n)) return "Это изображение, " + Vfs.SizeText(n);
                var c = n.Content ?? "";
                return c.Length > 6000 ? c[..6000] + "\n…(обрезано)" : c;
            }
            case "list_folder":
            {
                var p = Path(a);
                if (Vfs.Get(p) is not { Dir: true }) return "Папка не найдена: " + p;
                var items = Vfs.List(p).Select(n => n.Dir ? n.Name + "/" : $"{n.Name} ({Vfs.SizeText(n)})").ToList();
                return items.Count == 0 ? "Папка пуста" : string.Join("\n", items);
            }
            case "find_files":
            {
                var q = (string)a?["query"] ?? "";
                var found = Vfs.Walk().Where(x => x.Node.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)).Take(30).Select(x => x.Path).ToList();
                return found.Count == 0 ? "Ничего не найдено" : string.Join("\n", found);
            }
            case "delete_path":
            {
                var p = Path(a);
                var n = Vfs.Get(p);
                if (n == null) return "Не найдено: " + p;
                bool ok = await Os.Confirm("Nova хочет удалить", $"Удалить {(n.Dir ? "папку" : "файл")} «{p}»? Это нельзя отменить.", "Удалить", true);
                if (!ok) return "Пользователь отменил удаление";
                Vfs.Delete(p);
                return "Удалено: " + p;
            }
            case "system_info":
            {
                double used = (SysInfo.TotalRam - SysInfo.AvailRam) / 1024.0 / 1024 / 1024, total = SysInfo.TotalRam / 1024.0 / 1024 / 1024;
                return $"ЦП: {SysInfo.Cpu:0}% ({Environment.ProcessorCount} лог. ядер)\nПамять: {used:0.0} из {total:0.0} ГБ ({SysInfo.Ram:0}%)\n" +
                       $"Батарея: {(SysInfo.Battery is int b ? b + "%" + (SysInfo.Charging ? ", заряжается" : "") : "нет")}\n" +
                       $"Время работы ПК: {SysInfo.UptimeText}\nОткрытые окна NovaOS: {string.Join(", ", Os.Shell.WM.Windows.Select(w => w.Title))}\n" +
                       $"Рабочий стол {Os.Shell.WM.CurrentDesktop + 1} из {Os.Shell.WM.DesktopCount}. NovaOS {AppVersion.Text}";
            }
            case "get_weather":
            {
                var place = await Weather.Find((string)a?["city"] ?? "");
                if (place == null) return "Город не найден";
                var r = await Weather.Get(place);
                var sb = new StringBuilder($"{place.Name}, {place.Country}: {r.Temp:0}°C (ощущается {r.Feels:0}°), {Weather.Describe(r.Code)}, ветер {r.Wind:0} м/с, влажность {r.Humidity}%.\nПрогноз:\n");
                var ru = new CultureInfo("ru-RU");
                foreach (var d in r.Days) sb.AppendLine($"{d.Date.ToString("ddd d MMM", ru)}: {d.Min:0}…{d.Max:0}°, {Weather.Describe(d.Code)}");
                return sb.ToString();
            }
            case "set_setting":
                return SetSetting((string)a?["name"], (string)a?["value"]);
            case "windows":
                return Windows((string)a?["action"], (string)a?["target"]);
            case "calculate":
                return MathEval.TryEval((string)a?["expression"], out var v) ? MathEval.Format(v) : "Не удалось вычислить";
            case "notify":
                Os.Notify((string)a?["title"] ?? "Nova", (string)a?["text"] ?? "", "");
                return "Показано";
            case "lock_screen":
                Os.Shell.ShowLock();
                return "Экран заблокирован";
            default:
                return "Неизвестный инструмент: " + name;
        }
    }

    static string SetSetting(string name, string value)
    {
        var s = Settings.Current;
        switch (name)
        {
            case "accent_color":
                if (!Theme.TryParse(value, out _)) return "Неверный цвет, нужен формат #RRGGBB";
                s.Accent = value.Trim();
                break;
            case "wallpaper":
            {
                int idx = int.TryParse(value, out var n) ? n - 1
                    : Array.FindIndex(Theme.Palettes, p => p.Name.Contains(value ?? "", StringComparison.CurrentCultureIgnoreCase));
                if (idx < 0 || idx >= Theme.Palettes.Length) return "Нет таких обоев";
                s.Wallpaper = idx;
                break;
            }
            case "night_light": s.NightLight = On(value); break;
            case "do_not_disturb": s.DoNotDisturb = On(value); break;
            case "sounds": s.Sounds = On(value); break;
            case "animated_background": s.AnimatedBg = On(value); break;
            case "search_engine":
                var e = new[] { "Google", "Яндекс", "Bing", "DuckDuckGo" }.FirstOrDefault(x => x.Equals(value?.Trim(), StringComparison.CurrentCultureIgnoreCase));
                if (e == null) return "Поисковик: Google, Яндекс, Bing или DuckDuckGo";
                s.SearchEngine = e;
                break;
            case "volume":
                if (!double.TryParse(value?.Trim('%', ' '), NumberStyles.Any, CultureInfo.InvariantCulture, out var vol)) return "Нужно число 0-100";
                if (AudioControl.Volume == null) return "Аудиоустройство не найдено";
                AudioControl.Muted = vol <= 0;
                AudioControl.Volume = Math.Clamp(vol, 0, 100) / 100;
                return $"Громкость {Math.Clamp(vol, 0, 100):0}%";
            default:
                return "Неизвестная настройка";
        }
        Os.Shell.ApplySettings();
        return "Готово";
    }

    static string Windows(string action, string target)
    {
        var wm = Os.Shell.WM;
        OsWindow Find() => string.IsNullOrWhiteSpace(target) ? wm.Active
            : wm.Windows.FirstOrDefault(w => w.Title.Contains(target, StringComparison.CurrentCultureIgnoreCase) || w.Info.Name.Contains(target, StringComparison.CurrentCultureIgnoreCase));
        switch (action)
        {
            case "list":
                return wm.Windows.Count == 0 ? "Окон нет" : string.Join("\n", wm.Windows.Select(w => $"{w.Title} (стол {w.Desktop + 1}{(w.IsMinimized ? ", свёрнуто" : "")})"));
            case "close":
            {
                var w = Find();
                if (w == null || w.Info.Id == "nova") return "Окно не найдено";
                _ = w.CloseAsync();
                return "Закрыто: " + w.Title;
            }
            case "minimize":
            {
                var w = Find();
                if (w == null) return "Окно не найдено";
                wm.Minimize(w);
                return "Свёрнуто: " + w.Title;
            }
            case "maximize":
            {
                var w = Find();
                if (w == null) return "Окно не найдено";
                wm.Activate(w);
                w.Maximize();
                return "Развёрнуто: " + w.Title;
            }
            case "overview":
                Os.Shell.ToggleOverview();
                return "Открыт обзор окон";
            case "switch_desktop":
                if (!int.TryParse(target, out var d) || d < 1) return "Нужен номер стола";
                while (wm.DesktopCount < d && wm.DesktopCount < WindowManager.MaxDesktops) wm.AddDesktop();
                wm.SwitchDesktop(d - 1);
                return "Рабочий стол " + Math.Min(d, wm.DesktopCount);
            case "new_desktop":
                wm.AddDesktop();
                wm.SwitchDesktop(wm.DesktopCount - 1);
                return "Создан рабочий стол " + wm.DesktopCount;
            default:
                return "Неизвестное действие";
        }
    }
}
