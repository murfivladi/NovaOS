using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace NovaOS.Core;

/// <summary>Реальные показатели компьютера (ЦП, память, батарея) через Win32 API, раз в секунду.</summary>
public static class SysInfo
{
    public static double Cpu { get; private set; }
    public static double Ram { get; private set; }
    public static ulong TotalRam { get; private set; }
    public static ulong AvailRam { get; private set; }
    public static int? Battery { get; private set; }
    public static bool Charging { get; private set; }
    public static readonly List<double> CpuHistory = new();
    public static readonly List<double> RamHistory = new();
    public const int HistoryLength = 60;
    public static event Action Updated;

    public static TimeSpan Uptime => TimeSpan.FromMilliseconds(Environment.TickCount64);

    static long _idle, _kernel, _user;
    static DispatcherTimer _timer;

    public static void Start()
    {
        if (_timer != null) return;
        Sample();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (s, e) => Sample();
        _timer.Start();
    }

    static void Sample()
    {
        try
        {
            if (GetSystemTimes(out var idle, out var kernel, out var user))
            {
                long di = idle - _idle, total = (kernel - _kernel) + (user - _user);
                if (_idle != 0 && total > 0) Cpu = Math.Clamp((total - di) * 100.0 / total, 0, 100);
                _idle = idle; _kernel = kernel; _user = user;
            }
            var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref m))
            {
                TotalRam = m.ullTotalPhys;
                AvailRam = m.ullAvailPhys;
                Ram = m.dwMemoryLoad;
            }
            if (GetSystemPowerStatus(out var p))
            {
                Battery = (p.BatteryFlag & 128) != 0 || p.BatteryLifePercent == 255 ? null : p.BatteryLifePercent;
                Charging = p.ACLineStatus == 1;
            }
        }
        catch { /* не Windows или нет доступа — оставляем нули */ }

        Push(CpuHistory, Cpu);
        Push(RamHistory, Ram);
        Updated?.Invoke();
    }

    static void Push(List<double> l, double v)
    {
        l.Add(v);
        if (l.Count > HistoryLength) l.RemoveAt(0);
    }

    public static string UptimeText
    {
        get
        {
            var t = Uptime;
            return t.TotalDays >= 1 ? $"{(int)t.TotalDays} д {t.Hours} ч {t.Minutes} мин" : $"{t.Hours} ч {t.Minutes} мин";
        }
    }

    // ---------- Win32 ----------
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [StructLayout(LayoutKind.Sequential)]
    struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile,
                     ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
}
