using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NovaOS.Core;

/// <summary>Манифест пакета обновления.</summary>
public class NovaPkgManifest
{
    public int Format { get; set; } = 1;
    public string App { get; set; } = "NovaOS";
    public string Version { get; set; } = "0.0.0";
    public DateTime Created { get; set; } = DateTime.UtcNow;
    public string Notes { get; set; } = "";
    public int Files { get; set; }
    public long PayloadSize { get; set; }
    public string PayloadSha256 { get; set; } = "";
}

/// <summary>
/// Формат пакета обновления NovaOS (.novapkg):
///   [8 байт]  сигнатура "NOVAPKG" + 0x01
///   [4 байта] длина манифеста (int32, little-endian)
///   [N байт]  манифест JSON (UTF-8): версия, заметки, размер и SHA-256 полезной нагрузки
///   [...]     полезная нагрузка — ZIP с файлами приложения
/// Используется и в NovaOS (Обновление), и в утилите сборки NovaPack.
/// </summary>
public static class NovaPkg
{
    static readonly byte[] Magic = { (byte)'N', (byte)'O', (byte)'V', (byte)'A', (byte)'P', (byte)'K', (byte)'G', 1 };

    /// <summary>Упаковать папку в .novapkg.</summary>
    public static NovaPkgManifest Pack(string sourceDir, string outFile, string version, string notes)
    {
        var tmpZip = outFile + ".payload.tmp";
        if (File.Exists(tmpZip)) File.Delete(tmpZip);
        ZipFile.CreateFromDirectory(sourceDir, tmpZip, CompressionLevel.Optimal, false);
        var m = new NovaPkgManifest
        {
            Version = version, Notes = notes ?? "",
            Files = Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories).Length,
            PayloadSize = new FileInfo(tmpZip).Length,
        };
        using (var fs = File.OpenRead(tmpZip)) m.PayloadSha256 = Convert.ToHexString(SHA256.HashData(fs));
        var json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(m));
        using (var o = File.Create(outFile))
        {
            o.Write(Magic);
            o.Write(BitConverter.GetBytes(json.Length));
            o.Write(json);
            using var p = File.OpenRead(tmpZip);
            p.CopyTo(o);
        }
        File.Delete(tmpZip);
        return m;
    }

    /// <summary>Прочитать манифест и смещение нагрузки. Бросает InvalidDataException, если это не .novapkg.</summary>
    public static (NovaPkgManifest Manifest, long PayloadOffset) ReadHeader(string file)
    {
        using var fs = File.OpenRead(file);
        var head = new byte[12];
        if (fs.Read(head, 0, 12) != 12 || !head.AsSpan(0, 8).SequenceEqual(Magic))
            throw new InvalidDataException("Файл не является пакетом обновления NovaOS");
        int len = BitConverter.ToInt32(head, 8);
        if (len <= 0 || len > 1_000_000) throw new InvalidDataException("Повреждённый манифест пакета");
        var json = new byte[len];
        if (fs.Read(json, 0, len) != len) throw new InvalidDataException("Пакет обрезан");
        var m = JsonSerializer.Deserialize<NovaPkgManifest>(json) ?? throw new InvalidDataException("Пустой манифест");
        if (m.App != "NovaOS") throw new InvalidDataException("Пакет предназначен не для NovaOS");
        return (m, 12 + len);
    }

    /// <summary>Проверить контрольную сумму и распаковать нагрузку в папку.</summary>
    public static NovaPkgManifest VerifyAndExtract(string file, string targetDir)
    {
        var (m, offset) = ReadHeader(file);
        var tmpZip = file + ".payload.tmp";
        using (var fs = File.OpenRead(file))
        {
            fs.Position = offset;
            if (fs.Length - offset != m.PayloadSize) throw new InvalidDataException("Размер пакета не совпадает с манифестом");
            using var o = File.Create(tmpZip);
            fs.CopyTo(o);
        }
        string hash;
        using (var z = File.OpenRead(tmpZip)) hash = Convert.ToHexString(SHA256.HashData(z));
        if (!hash.Equals(m.PayloadSha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(tmpZip);
            throw new InvalidDataException("Контрольная сумма SHA-256 не совпадает — пакет повреждён");
        }
        if (Directory.Exists(targetDir)) Directory.Delete(targetDir, true);
        ZipFile.ExtractToDirectory(tmpZip, targetDir);
        File.Delete(tmpZip);
        return m;
    }
}
