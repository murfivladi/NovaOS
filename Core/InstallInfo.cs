using System.IO;
using Microsoft.Win32;

namespace NovaOS.Core;

/// <summary>
/// Общие сведения об установке NovaOS: папка, ярлыки, запись в «Приложения и возможности».
/// Используется и установщиком NovaSetup, и самой NovaOS (обновление, удаление).
/// Установка — для текущего пользователя, без прав администратора.
/// </summary>
public static class InstallInfo
{
    public const string AppName = "NovaOS";
    public const string Publisher = "NovaOS Project";
    public const string ExeName = "NovaOS.exe";
    public const string Marker = "nova.installed";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\NovaOS";

    public static string DefaultDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "NovaOS");

    public static string DesktopShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "NovaOS.lnk");
    public static string StartMenuShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "NovaOS.lnk");

    /// <summary>Папка установленной версии (из реестра) или null.</summary>
    public static string InstalledDir()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(UninstallKey);
            var dir = k?.GetValue("InstallLocation") as string;
            return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, ExeName)) ? dir : null;
        }
        catch { return null; }
    }

    public static string InstalledVersion()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(UninstallKey);
            return k?.GetValue("DisplayVersion") as string;
        }
        catch { return null; }
    }

    public static void WriteRegistry(string dir, string version, long sizeBytes)
    {
        using var k = Registry.CurrentUser.CreateSubKey(UninstallKey);
        var exe = Path.Combine(dir, ExeName);
        k.SetValue("DisplayName", AppName);
        k.SetValue("DisplayVersion", version);
        k.SetValue("Publisher", Publisher);
        k.SetValue("DisplayIcon", exe);
        k.SetValue("InstallLocation", dir);
        k.SetValue("UninstallString", $"\"{exe}\" --uninstall");
        k.SetValue("EstimatedSize", (int)(sizeBytes / 1024), RegistryValueKind.DWord);
        k.SetValue("NoModify", 1, RegistryValueKind.DWord);
        k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
    }

    public static void SetRegistryVersion(string version)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(UninstallKey, true);
            k?.SetValue("DisplayVersion", version);
        }
        catch { /* ignore */ }
    }

    public static void RemoveRegistry()
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { /* ignore */ }
    }

    /// <summary>Ярлык .lnk через WScript.Shell (есть в любой Windows).</summary>
    public static void CreateShortcut(string lnkPath, string target, string description)
    {
        var t = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell недоступен");
        dynamic shell = Activator.CreateInstance(t);
        dynamic lnk = shell.CreateShortcut(lnkPath);
        lnk.TargetPath = target;
        lnk.WorkingDirectory = Path.GetDirectoryName(target);
        lnk.Description = description;
        lnk.IconLocation = target + ",0";
        lnk.Save();
    }

    public static void RemoveShortcuts()
    {
        foreach (var p in new[] { DesktopShortcut, StartMenuShortcut })
            try { if (File.Exists(p)) File.Delete(p); } catch { /* ignore */ }
    }

    public static long DirSize(string dir)
    {
        try { return Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length); }
        catch { return 0; }
    }
}
