// NovaPack — сборка пакетов NovaOS.
//   pack   <папка> <файл.novapkg> --version 3.0.0 [--notes "текст" | --notes-file notes.txt]
//   info   <файл.novapkg>
//   verify <файл.novapkg>
//   zip    <папка> <файл.zip>        — полезная нагрузка для установщика NovaSetup
using System.IO.Compression;
using NovaOS.Core;

string Opt(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

if (args.Length < 2) { Console.WriteLine("Использование: NovaPack pack|info|verify|zip ..."); return 1; }
try
{
    switch (args[0])
    {
        case "pack":
        {
            var version = Opt("--version") ?? throw new ArgumentException("нужен --version");
            var notes = Opt("--notes") ?? (Opt("--notes-file") is string nf && File.Exists(nf) ? File.ReadAllText(nf) : "");
            var m = NovaPkg.Pack(args[1], args[2], version, notes);
            Console.WriteLine($"✓ {args[2]}: NovaOS {m.Version}, файлов {m.Files}, нагрузка {m.PayloadSize / 1024 / 1024.0:0.0} МБ, SHA-256 {m.PayloadSha256[..16]}…");
            return 0;
        }
        case "info":
        {
            var (m, _) = NovaPkg.ReadHeader(args[1]);
            Console.WriteLine($"NovaOS {m.Version} · {m.Created:u} · файлов {m.Files} · SHA-256 {m.PayloadSha256}\n{m.Notes}");
            return 0;
        }
        case "verify":
        {
            var tmp = Path.Combine(Path.GetTempPath(), "novapack-verify-" + Guid.NewGuid().ToString("N"));
            var m = NovaPkg.VerifyAndExtract(args[1], tmp);
            Directory.Delete(tmp, true);
            Console.WriteLine($"✓ Пакет цел: NovaOS {m.Version}");
            return 0;
        }
        case "zip":
        {
            if (File.Exists(args[2])) File.Delete(args[2]);
            ZipFile.CreateFromDirectory(args[1], args[2], CompressionLevel.Optimal, false);
            Console.WriteLine($"✓ {args[2]}: {new FileInfo(args[2]).Length / 1024 / 1024.0:0.0} МБ");
            return 0;
        }
    }
    Console.WriteLine("Неизвестная команда: " + args[0]);
    return 1;
}
catch (Exception e)
{
    Console.Error.WriteLine("✗ " + e.Message);
    return 2;
}
