using System.Diagnostics;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace NovaOS.Core;

public record UpdateInfo(Version Version, string Tag, string Notes, string PackageUrl, long Size, DateTime Published, string PageUrl);

/// <summary>
/// Обновления NovaOS через GitHub Releases — по образцу Windows Update:
/// проверка → загрузка .novapkg с прогрессом → проверка SHA-256 → подготовка →
/// установка при перезагрузке (замена файлов с откатом при ошибке) → запуск новой версии.
/// </summary>
public static class Updater
{
    public enum State { Idle, Checking, UpToDate, Available, Downloading, Ready, Installing, Error }

    public static State Status { get; private set; } = State.Idle;
    public static UpdateInfo Latest { get; private set; }
    public static double Progress { get; private set; }
    public static string Message { get; private set; } = "";
    public static event Action Changed;

    static string _stagedDir;
    static CancellationTokenSource _cts;

    public static string Repo => !string.IsNullOrWhiteSpace(Settings.Current.UpdateRepo) ? Settings.Current.UpdateRepo.Trim() : AppVersion.BuiltInRepo;
    public static string InstallDir => AppContext.BaseDirectory.TrimEnd('\\', '/');
    /// <summary>Запущена установленная копия (а не dotnet run из исходников).</summary>
    public static bool IsInstalled => File.Exists(System.IO.Path.Combine(InstallDir, InstallInfo.Marker));
    static string UpdatesDir => System.IO.Path.Combine(Profiles.Root, "updates");

    static void Set(State s, string msg = null, double? progress = null)
    {
        Status = s;
        if (msg != null) Message = msg;
        if (progress.HasValue) Progress = progress.Value;
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => Changed?.Invoke()));
    }

    static Version ParseVersion(string tag)
    {
        var t = (tag ?? "").TrimStart('v', 'V').Split('-', '+')[0];
        return Version.TryParse(t, out var v) ? v : new Version(0, 0);
    }

    static Version Norm(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    public static async Task Check(bool silent = false)
    {
        if (Status is State.Checking or State.Downloading or State.Installing) return;
        if (string.IsNullOrWhiteSpace(Repo) || !Repo.Contains('/'))
        {
            Set(State.Error, "Не указан репозиторий обновлений (owner/repo). Укажите его ниже.");
            return;
        }
        Set(State.Checking, "Проверка обновлений…");
        try
        {
            var j = await Net.GetJson($"https://api.github.com/repos/{Repo}/releases/latest");
            var tag = (string)j["tag_name"];
            var ver = ParseVersion(tag);
            var asset = j["assets"]?.AsArray().FirstOrDefault(a => ((string)a?["name"] ?? "").EndsWith(".novapkg", StringComparison.OrdinalIgnoreCase));
            Settings.Current.LastUpdateCheck = DateTime.Now;
            Settings.Save();
            if (asset == null || Norm(ver) <= Norm(AppVersion.Current))
            {
                Latest = null;
                Set(State.UpToDate, "У вас установлена последняя версия");
                return;
            }
            Latest = new UpdateInfo(ver, tag, (string)j["body"] ?? "", (string)asset["browser_download_url"], (long?)asset["size"] ?? 0,
                DateTime.TryParse((string)j["published_at"], out var d) ? d : DateTime.Now, (string)j["html_url"]);
            Set(State.Available, $"Доступно обновление NovaOS {Norm(ver)}");
            if (silent) Os.Notify("Доступно обновление", $"NovaOS {Norm(ver)} — Параметры → Обновление", "");
        }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            Set(State.Error, "В репозитории " + Repo + " пока нет релизов");
        }
        catch (Exception e)
        {
            Set(State.Error, "Не удалось проверить обновления: " + e.Message);
        }
    }

    public static async Task Download()
    {
        var info = Latest;
        if (info == null || Status == State.Downloading) return;
        _cts = new CancellationTokenSource();
        try
        {
            Directory.CreateDirectory(UpdatesDir);
            var file = System.IO.Path.Combine(UpdatesDir, $"NovaOS-{Norm(info.Version)}.novapkg");
            Set(State.Downloading, "Загрузка…", 0);
            using (var resp = await Net.Http.GetAsync(info.PackageUrl, HttpCompletionOption.ResponseHeadersRead, _cts.Token))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? info.Size;
                await using var src = await resp.Content.ReadAsStreamAsync(_cts.Token);
                await using var dst = File.Create(file);
                var buf = new byte[1 << 16];
                long done = 0;
                int n;
                var last = DateTime.MinValue;
                while ((n = await src.ReadAsync(buf, _cts.Token)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), _cts.Token);
                    done += n;
                    if ((DateTime.Now - last).TotalMilliseconds > 100)
                    {
                        last = DateTime.Now;
                        Set(State.Downloading, $"Загрузка: {Vfs.FormatBytes(done)} из {Vfs.FormatBytes(total)}", total > 0 ? (double)done / total : 0);
                    }
                }
            }
            Set(State.Downloading, "Проверка целостности и подготовка…", 1);
            var staged = System.IO.Path.Combine(UpdatesDir, "staged");
            var m = await Task.Run(() => NovaPkg.VerifyAndExtract(file, staged));
            if (!File.Exists(System.IO.Path.Combine(staged, InstallInfo.ExeName))) throw new InvalidDataException("В пакете нет NovaOS.exe");
            try { File.Delete(file); } catch { }
            _stagedDir = staged;
            Set(State.Ready, $"NovaOS {m.Version} готова к установке. Требуется перезагрузка.");
        }
        catch (OperationCanceledException) { Set(State.Available, "Загрузка отменена"); }
        catch (Exception e) { Set(State.Error, "Ошибка загрузки: " + e.Message); }
    }

    public static void CancelDownload() => _cts?.Cancel();

    /// <summary>Заменить файлы установленной версии подготовленными. При ошибке — откат.</summary>
    public static void ApplyStaged()
    {
        if (_stagedDir == null || !Directory.Exists(_stagedDir)) throw new InvalidOperationException("Обновление не подготовлено");
        if (!IsInstalled) throw new InvalidOperationException("Обновлять можно только установленную NovaOS (не запуск из исходников)");
        var done = new List<(string Target, bool HadOld)>();
        try
        {
            foreach (var f in Directory.GetFiles(_stagedDir, "*", SearchOption.AllDirectories))
            {
                var rel = System.IO.Path.GetRelativePath(_stagedDir, f);
                var target = System.IO.Path.Combine(InstallDir, rel);
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
                bool had = File.Exists(target);
                // Запущенные .exe/.dll нельзя удалить, но можно переименовать
                if (had) File.Move(target, target + ".novaold", true);
                File.Move(f, target);
                done.Add((target, had));
            }
        }
        catch
        {
            foreach (var (target, had) in Enumerable.Reverse(done))
            {
                try
                {
                    if (File.Exists(target)) File.Delete(target);
                    if (had) File.Move(target + ".novaold", target, true);
                }
                catch { /* ignore */ }
            }
            throw;
        }
        File.WriteAllText(System.IO.Path.Combine(InstallDir, InstallInfo.Marker), "installed");
        InstallInfo.SetRegistryVersion(Latest != null ? Norm(Latest.Version).ToString() : AppVersion.Text);
        try { Directory.Delete(_stagedDir, true); } catch { }
    }

    public static void LaunchNewVersion(string version) =>
        Process.Start(new ProcessStartInfo(System.IO.Path.Combine(InstallDir, InstallInfo.ExeName), "--updated " + version) { UseShellExecute = false });

    /// <summary>Убрать старые файлы, оставшиеся после прошлого обновления.</summary>
    public static void CleanupOld()
    {
        try
        {
            foreach (var f in Directory.GetFiles(InstallDir, "*.novaold", SearchOption.AllDirectories))
                try { File.Delete(f); } catch { /* ещё занят — удалим в следующий раз */ }
        }
        catch { /* ignore */ }
    }

    /// <summary>Тихая автопроверка (не чаще раза в 6 часов).</summary>
    public static async void AutoCheck()
    {
        if (!IsInstalled || !Settings.Current.AutoUpdateCheck || string.IsNullOrWhiteSpace(Repo)) return;
        if ((DateTime.Now - Settings.Current.LastUpdateCheck).TotalHours < 6) return;
        await Check(silent: true);
    }
}
