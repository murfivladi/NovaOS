using System.Management;
using System.Media;
using System.Runtime.InteropServices;

namespace NovaOS.Core;

/// <summary>
/// Системные звуки NovaOS. Ничего не берётся из файлов: каждый звук синтезируется
/// в коде (синус + обертоны + огибающая + лёгкое эхо) и кешируется как WAV.
/// </summary>
public static class Sound
{
    static readonly Dictionary<string, byte[]> Cache = new();
    static SoundPlayer _player; // держим ссылку, чтобы звук не оборвал сборщик мусора

    public static void Play(string name)
    {
        if (!Settings.Current.Sounds) return;
        try
        {
            if (!Cache.TryGetValue(name, out var data)) Cache[name] = data = Build(name);
            if (data == null) return;
            _player?.Stop();
            _player = new SoundPlayer(new MemoryStream(data));
            _player.Play();
        }
        catch { /* нет аудиоустройства — молчим */ }
    }

    /// <summary>Одна нота для синтезатора.</summary>
    public static void PlayNote(double freq)
    {
        try
        {
            var key = "note" + (int)freq;
            if (!Cache.TryGetValue(key, out var data)) Cache[key] = data = Wav(0.9, (0, freq, 0.85, .35));
            _player?.Stop();
            _player = new SoundPlayer(new MemoryStream(data));
            _player.Play();
        }
        catch { }
    }

    // (начало, частота, длительность, громкость)
    static byte[] Build(string name) => name switch
    {
        "startup" => Wav(1.9,
            (0.00, 130.8, 1.8, .25), (0.00, 261.6, 1.6, .18),
            (0.00, 523.3, 1.4, .30), (0.12, 659.3, 1.3, .26), (0.24, 784.0, 1.2, .24), (0.36, 987.8, 1.1, .20), (0.48, 1318.5, 1.0, .12)),
        "notify" => Wav(0.7, (0.00, 880.0, 0.35, .30), (0.09, 1318.5, 0.5, .26)),
        "unlock" => Wav(0.6, (0.00, 523.3, 0.3, .25), (0.07, 784.0, 0.3, .25), (0.14, 1046.5, 0.4, .22)),
        "lock" => Wav(0.6, (0.00, 784.0, 0.3, .25), (0.10, 523.3, 0.45, .25)),
        "shutdown" => Wav(1.5, (0.00, 784.0, 0.6, .24), (0.15, 659.3, 0.6, .24), (0.30, 523.3, 0.7, .24), (0.45, 392.0, 0.9, .24), (0.45, 196.0, 1.0, .18)),
        "error" => Wav(0.45, (0.00, 220.0, 0.35, .30), (0.00, 233.1, 0.35, .22)),
        "tap" => Wav(0.12, (0.00, 1760.0, 0.06, .10)),
        _ => null
    };

    static byte[] Wav(double total, params (double Start, double Freq, double Dur, double Vol)[] notes)
    {
        const int rate = 44100;
        int n = (int)(total * rate);
        var buf = new double[n];
        foreach (var (start, f, dur, vol) in notes)
        {
            int s0 = (int)(start * rate), len = (int)(dur * rate);
            for (int i = 0; i < len && s0 + i < n; i++)
            {
                double t = (double)i / rate;
                double env = Math.Min(1, t / 0.008) * Math.Exp(-t * 4.2 / dur);
                double w = Math.Sin(2 * Math.PI * f * t) + .28 * Math.Sin(4 * Math.PI * f * t) + .12 * Math.Sin(6 * Math.PI * f * t)
                           + .05 * Math.Sin(2 * Math.PI * f * 1.003 * t); // лёгкий «хорус»
                buf[s0 + i] += w * env * vol;
            }
        }
        int delay = (int)(0.13 * rate); // эхо
        for (int i = delay; i < n; i++) buf[i] += buf[i - delay] * .28;

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write("RIFF"u8.ToArray()); bw.Write(36 + n * 2); bw.Write("WAVE"u8.ToArray());
        bw.Write("fmt "u8.ToArray()); bw.Write(16); bw.Write((short)1); bw.Write((short)1);
        bw.Write(rate); bw.Write(rate * 2); bw.Write((short)2); bw.Write((short)16);
        bw.Write("data"u8.ToArray()); bw.Write(n * 2);
        for (int i = 0; i < n; i++) bw.Write((short)(Math.Tanh(buf[i]) * 30000)); // tanh — мягкий лимитер
        bw.Flush();
        return ms.ToArray();
    }
}

/// <summary>Настоящая громкость Windows через Core Audio API.</summary>
public static class AudioControl
{
    static IAudioEndpointVolume _ep;

    static IAudioEndpointVolume Endpoint()
    {
        if (_ep != null) return _ep;
        var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        Marshal.ThrowExceptionForHR(en.GetDefaultAudioEndpoint(0 /*eRender*/, 1 /*eMultimedia*/, out var dev));
        var iid = typeof(IAudioEndpointVolume).GUID;
        Marshal.ThrowExceptionForHR(dev.Activate(ref iid, 23 /*CLSCTX_ALL*/, IntPtr.Zero, out var o));
        return _ep = (IAudioEndpointVolume)o;
    }

    /// <summary>Громкость 0..1 или null, если аудиоустройства нет.</summary>
    public static double? Volume
    {
        get
        {
            try { _ep = null; Endpoint().GetMasterVolumeLevelScalar(out var l); return l; }
            catch { return null; }
        }
        set
        {
            try { var g = Guid.Empty; Endpoint().SetMasterVolumeLevelScalar((float)Math.Clamp(value ?? 0, 0, 1), ref g); }
            catch { _ep = null; }
        }
    }

    public static bool Muted
    {
        get { try { Endpoint().GetMute(out var m); return m; } catch { return false; } }
        set { try { var g = Guid.Empty; Endpoint().SetMute(value, ref g); } catch { _ep = null; } }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
        [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}

/// <summary>Яркость встроенного экрана (ноутбуки) через WMI. На внешних мониторах недоступна.</summary>
public static class Brightness
{
    static bool? _supported;
    static DateTime _lastSet;
    static int _pending = -1;

    public static int? Get()
    {
        if (_supported == false) return null;
        try
        {
            using var s = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            foreach (ManagementObject o in s.Get())
            {
                _supported = true;
                return Convert.ToInt32(o["CurrentBrightness"]);
            }
        }
        catch { /* нет поддержки */ }
        _supported = false;
        return null;
    }

    /// <summary>Установить яркость 0..100 (не чаще раза в 120 мс; последнее значение применится в Flush).</summary>
    public static void Set(int value, bool force = false)
    {
        _pending = Math.Clamp(value, 0, 100);
        if (!force && (DateTime.Now - _lastSet).TotalMilliseconds < 120) return;
        Flush();
    }

    public static void Flush()
    {
        if (_pending < 0) return;
        int v = _pending;
        _pending = -1;
        _lastSet = DateTime.Now;
        try
        {
            using var s = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            foreach (ManagementObject o in s.Get())
            {
                o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)v });
                break;
            }
        }
        catch { /* ignore */ }
    }
}
