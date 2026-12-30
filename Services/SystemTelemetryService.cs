using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace KingPaswel.Services;

public class TopTaskInfo
{
    public string Name { get; set; } = "";
    public double CpuPercent { get; set; }
    public string CpuText => $"{CpuPercent:0.0}%";
}

public class TelemetrySnapshot
{
    public int TotalSystemPercent { get; set; }
    public int CpuPercent { get; set; }
    public string CpuName { get; set; } = "Unknown CPU";
    public int Threads { get; set; }
    public double ClockGhz { get; set; }
    public int? CpuTempC { get; set; }
    public string CpuTempSource { get; set; } = "";
    public int CpuPerfPercent { get; set; } = 100;
    public string ThrottleState { get; set; } = "OK"; // OK | WARM | HOT | THROTTLE
    public string ThrottleReason { get; set; } = "";

    public int RamPercent { get; set; }
    public double RamUsedGb { get; set; }
    public double RamTotalGb { get; set; }
    public string RamSpec { get; set; } = "DDR4";
    public long RamFreeMb { get; set; }

    public int GpuPercent { get; set; }
    public string GpuName { get; set; } = "Unknown GPU";
    public double GpuUsedGb { get; set; }
    public double GpuTotalGb { get; set; }
    public int? GpuTempC { get; set; }
    public string GpuTempSource { get; set; } = "";

    public int DiskPercent { get; set; }
    public string DiskName { get; set; } = "System Drive";
    public string SystemDriveLetter { get; set; } = "C:";
    public double DiskFreeGb { get; set; }
    public string ActivePowerPlanName => PowerPlanName;

    public int NetPercent { get; set; }
    public string NetName { get; set; } = "Network Adapter";
    public double NetDownKbps { get; set; }
    public double NetUpKbps { get; set; }

    public string UptimeText { get; set; } = "0d 0h 0m";
    public double TimerMs { get; set; } = 1.0;
    public string PowerPlanName { get; set; } = "Balanced";
    public List<TopTaskInfo> TopTasks { get; set; } = new();
}

public class SystemTelemetryService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
        public ulong ToUInt64() => ((ulong)dwHighDateTime << 32) | dwLowDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryTimerResolution(out uint minRes, out uint maxRes, out uint curRes);

    [DllImport("ntdll.dll")]
    public static extern int NtSetTimerResolution(uint desiredResolution, bool setResolution, out uint currentResolution);

    private ulong _prevIdle, _prevKernel, _prevUser;
    private long _prevBytesRx, _prevBytesTx;
    private DateTime _prevSampleTime = DateTime.UtcNow;
    private readonly Dictionary<int, (TimeSpan cpu, string name)> _prevProcTimes = new();
    private DateTime _prevProcSample = DateTime.UtcNow;

    private readonly object _sampleLock = new();
    private int _sampling;
    private int _powerPlanBusy;
    private TelemetrySnapshot _latest;
    private DateTime _lastDiskRefresh = DateTime.MinValue;
    private DateTime _lastProcSample = DateTime.MinValue;
    private string _cachedDriveLetter = "C:";
    private double _cachedDiskFreeGb;
    private int _cachedDiskPercent;
    private List<TopTaskInfo> _cachedTopTasks = new();

    private string _cpuName = "CPU";
    private double _baseGhz = 2.5;
    private string _gpuName = "GPU";
    private double _gpuVramGb = 0;
    private string _diskName = "System SSD";
    private string _netName = "Network Adapter";
    private string _ramSpec = "DDR4";
    private volatile string _powerPlan = "Balanced";
    private DateTime _lastSlowRefresh = DateTime.MinValue;
    private bool _timerForced;
    private readonly GpuTelemetryService _gpu = new();
    private readonly ThermalAndPerfService _thermal = new();

    public string CurrentPowerPlanName => _powerPlan;
    public string CpuSensorStatus => _thermal.CpuSensorStatus;
    public void SetCpuHardwareSensorEnabled(bool enabled) => _thermal.SetHardwareSensorEnabled(enabled);
    public TelemetrySnapshot Latest => _latest;

    public bool IsTimerForced => _timerForced;

    public SystemTelemetryService()
    {
        ReadStaticHardwareInfo();
        _latest = BuildFastSnapshot();
        PrimeCountersFast();
        TriggerRefreshAsync();
    }

    private void PrimeCountersFast()
    {
        try
        {
            if (GetSystemTimes(out var i, out var k, out var u))
            {
                _prevIdle = i.ToUInt64();
                _prevKernel = k.ToUInt64();
                _prevUser = u.ToUInt64();
            }
            _prevSampleTime = DateTime.UtcNow;
        }
        catch { }
    }

    private TelemetrySnapshot BuildFastSnapshot()
    {
        var snap = new TelemetrySnapshot
        {
            CpuName = _cpuName,
            Threads = Environment.ProcessorCount,
            ClockGhz = _baseGhz,
            GpuName = _gpuName,
            GpuTotalGb = _gpuVramGb,
            DiskName = _diskName,
            NetName = _netName,
            RamSpec = _ramSpec,
            PowerPlanName = _powerPlan,
            TimerMs = GetCurrentTimerMs()
        };

        try
        {
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref mem))
            {
                snap.RamTotalGb = Math.Round(mem.ullTotalPhys / 1073741824.0, 1);
                double availGb = mem.ullAvailPhys / 1073741824.0;
                snap.RamUsedGb = Math.Round(snap.RamTotalGb - availGb, 1);
                snap.RamFreeMb = (long)(mem.ullAvailPhys / 1048576);
                snap.RamPercent = (int)mem.dwMemoryLoad;
            }
        }
        catch { }

        return snap;
    }

    private void ReadStaticHardwareInfo()
    {
        try
        {
            using var cpuKey = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            if (cpuKey != null)
            {
                _cpuName = (cpuKey.GetValue("ProcessorNameString")?.ToString() ?? "CPU").Trim();
                // Clean up extra spaces and (R)/(TM) for compact card display
                _cpuName = Regex.Replace(_cpuName, @"\(R\)|\(TM\)|CPU\s*@.*", " ").Trim();
                _cpuName = Regex.Replace(_cpuName, @"\s{2,}", " ").Trim();
                if (cpuKey.GetValue("~MHz") is int mhz && mhz > 0)
                    _baseGhz = Math.Round(mhz / 1000.0, 2);
            }
        }
        catch { }

        try
        {
            // Read GPU name & VRAM from display adapter class registry
            using var dispKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (dispKey != null)
            {
                foreach (var sub in dispKey.GetSubKeyNames())
                {
                    if (!Regex.IsMatch(sub, @"^\d{4}$")) continue;
                    using var ad = dispKey.OpenSubKey(sub);
                    var desc = ad?.GetValue("DriverDesc")?.ToString();
                    if (string.IsNullOrWhiteSpace(desc)) continue;
                    if (_gpuName == "GPU" || desc.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || desc.Contains("Radeon", StringComparison.OrdinalIgnoreCase))
                    {
                        _gpuName = desc.Trim();
                        var qw = ad?.GetValue("HardwareInformation.qwMemorySize");
                        if (qw is byte[] bytes && bytes.Length >= 8)
                            _gpuVramGb = Math.Round(BitConverter.ToUInt64(bytes, 0) / 1073741824.0, 1);
                        else if (qw is long l && l > 0)
                            _gpuVramGb = Math.Round(l / 1073741824.0, 1);
                        else if (ad?.GetValue("HardwareInformation.MemorySize") is byte[] mb && mb.Length >= 4)
                            _gpuVramGb = Math.Round(BitConverter.ToUInt32(mb, 0) / 1073741824.0, 1);
                        else if (ad?.GetValue("HardwareInformation.MemorySize") is int mi && mi > 0)
                            _gpuVramGb = Math.Round((uint)mi / 1073741824.0, 1);
                    }
                }
            }
        }
        catch { }

        try
        {
            // Disk friendly name from Disk Enum registry
            using var diskEnum = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Disk\Enum");
            var firstDisk = diskEnum?.GetValue("0")?.ToString();
            if (!string.IsNullOrWhiteSpace(firstDisk))
            {
                using var dKey = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\{firstDisk}");
                var fn = dKey?.GetValue("FriendlyName")?.ToString();
                if (!string.IsNullOrWhiteSpace(fn))
                    _diskName = fn.Trim();
            }
        }
        catch { }

        // Slow items (powercfg, network adapters) are loaded asynchronously off the UI thread
        RefreshPowerPlan();
    }

    private void RefreshNetworkAdapterName()
    {
        try
        {
            var ni = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .OrderByDescending(n => n.GetIPStatistics().BytesReceived)
                .FirstOrDefault();
            if (ni != null)
                _netName = ni.Description;
        }
        catch { }
    }

    public void RefreshPowerPlan()
    {
        if (Interlocked.CompareExchange(ref _powerPlanBusy, 1, 0) != 0) return;
        Task.Run(() =>
        {
            try
            {
                RefreshPowerPlanInternal();
            }
            finally
            {
                Interlocked.Exchange(ref _powerPlanBusy, 0);
            }
        });
    }

    private void RefreshPowerPlanInternal()
    {
        try
        {
            var psi = new ProcessStartInfo("powercfg", "/getactivescheme")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p != null)
            {
                var outStr = p.StandardOutput.ReadToEnd();
                p.WaitForExit(1500);
                var m = Regex.Match(outStr, @"\((.+?)\)");
                if (m.Success) _powerPlan = m.Groups[1].Value.Trim();
            }
        }
        catch { }
    }

    public double GetCurrentTimerMs()
    {
        try
        {
            if (NtQueryTimerResolution(out _, out _, out uint cur) == 0 && cur > 0)
                return Math.Round(cur / 10000.0, 2);
        }
        catch { }
        return 1.0;
    }

    public bool SetTimerResolution(bool enableFinest)
    {
        try
        {
            if (enableFinest)
            {
                int res = NtSetTimerResolution(5000, true, out _); // 0.5 ms
                _timerForced = res == 0;
                return _timerForced;
            }
            else
            {
                int res = NtSetTimerResolution(5000, false, out _);
                _timerForced = false;
                return res == 0;
            }
        }
        catch { return false; }
    }

    private static (long rx, long tx, int upCount) GetNetworkTotals()
    {
        long rx = 0, tx = 0;
        int up = 0;
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    continue;
                var st = ni.GetIPStatistics();
                rx += st.BytesReceived;
                tx += st.BytesSent;
                up++;
            }
        }
        catch { }
        return (rx, tx, up);
    }

    private List<TopTaskInfo> SampleProcesses()
    {
        var now = DateTime.UtcNow;
        var elapsedMs = (now - _prevProcSample).TotalMilliseconds;
        if (elapsedMs < 150) elapsedMs = 150;
        int cores = Math.Max(1, Environment.ProcessorCount);

        var results = new List<TopTaskInfo>();
        var current = new Dictionary<int, (TimeSpan, string)>();

        try
        {
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    int pid = proc.Id;
                    if (pid == 0) continue; // skip Idle
                    var name = proc.ProcessName;
                    var total = proc.TotalProcessorTime;
                    current[pid] = (total, name);

                    if (_prevProcTimes.TryGetValue(pid, out var prev))
                    {
                        double deltaMs = (total - prev.cpu).TotalMilliseconds;
                        double pct = (deltaMs / (elapsedMs * cores)) * 100.0;
                        if (pct >= 0.05 && pct <= 100.0)
                        {
                            string display = name.Equals("System", StringComparison.OrdinalIgnoreCase) ? "System" : $"{name}.exe";
                            results.Add(new TopTaskInfo { Name = display, CpuPercent = pct });
                        }
                    }
                }
                catch { }
                finally { proc.Dispose(); }
            }
        }
        catch { }

        _prevProcTimes.Clear();
        foreach (var kv in current) _prevProcTimes[kv.Key] = kv.Value;
        _prevProcSample = now;

        return results
            .GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new TopTaskInfo { Name = g.First().Name, CpuPercent = Math.Min(100.0, g.Sum(x => x.CpuPercent)) })
            .OrderByDescending(r => r.CpuPercent)
            .Take(3)
            .ToList();
    }

    private bool _netPrimed;
    private volatile bool _sampleProcessesNext = true;

    public void SetSampleProcesses(bool enabled) => _sampleProcessesNext = enabled;

    /// <summary>
    /// Runs full hardware/process/network/thermal polling on a background thread so the UI thread never freezes.
    /// </summary>
    public void TriggerRefreshAsync(bool includeProcesses = true, Action<TelemetrySnapshot>? onCompleted = null)
    {
        _sampleProcessesNext = includeProcesses;
        if (Interlocked.CompareExchange(ref _sampling, 1, 0) != 0) return;

        Task.Run(() =>
        {
            try
            {
                var snap = SampleInternal(_sampleProcessesNext);
                _latest = snap;
                onCompleted?.Invoke(snap);
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _sampling, 0);
            }
        });
    }

    public TelemetrySnapshot Sample()
    {
        var snap = SampleInternal(includeProcesses: true);
        _latest = snap;
        return snap;
    }

    private TelemetrySnapshot SampleInternal(bool includeProcesses)
    {
        lock (_sampleLock)
        {
            var snap = new TelemetrySnapshot
            {
                CpuName = _cpuName,
                Threads = Environment.ProcessorCount,
                ClockGhz = _baseGhz,
                GpuName = _gpuName,
                GpuTotalGb = _gpuVramGb,
                DiskName = _diskName,
                NetName = _netName,
                RamSpec = _ramSpec,
                PowerPlanName = _powerPlan,
                TimerMs = GetCurrentTimerMs()
            };

            // CPU %
            if (GetSystemTimes(out var i, out var k, out var u))
            {
                ulong idle = i.ToUInt64(), kernel = k.ToUInt64(), user = u.ToUInt64();
                ulong dIdle = idle - _prevIdle;
                ulong dKernel = kernel - _prevKernel;
                ulong dUser = user - _prevUser;
                ulong total = dKernel + dUser;
                if (total > 0)
                {
                    double busy = 1.0 - ((double)dIdle / total);
                    snap.CpuPercent = (int)Math.Clamp(Math.Round(busy * 100.0), 0, 100);
                }
                _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
            }

            // Memory
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref mem))
            {
                snap.RamTotalGb = Math.Round(mem.ullTotalPhys / 1073741824.0, 1);
                double availGb = mem.ullAvailPhys / 1073741824.0;
                snap.RamUsedGb = Math.Round(snap.RamTotalGb - availGb, 1);
                snap.RamFreeMb = (long)(mem.ullAvailPhys / 1048576);
                snap.RamPercent = (int)mem.dwMemoryLoad;
            }

            var now = DateTime.UtcNow;

            // Drive free space (cached every 10s to avoid unnecessary disk metadata queries)
            if ((now - _lastDiskRefresh).TotalSeconds >= 10)
            {
                _lastDiskRefresh = now;
                try
                {
                    var sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
                    var di = new DriveInfo(sysRoot);
                    _cachedDriveLetter = sysRoot.TrimEnd('\\');
                    _cachedDiskFreeGb = Math.Round(di.AvailableFreeSpace / 1073741824.0, 1);
                    double usedRatio = di.TotalSize > 0 ? 1.0 - (double)di.AvailableFreeSpace / di.TotalSize : 0;
                    _cachedDiskPercent = (int)Math.Clamp(Math.Round(usedRatio * 100), 0, 100);
                }
                catch { }
            }
            snap.SystemDriveLetter = _cachedDriveLetter;
            snap.DiskFreeGb = _cachedDiskFreeGb;
            snap.DiskPercent = _cachedDiskPercent;

            // Network Kbps
            var dt = Math.Max(0.2, (now - _prevSampleTime).TotalSeconds);
            var (rx, tx, _) = GetNetworkTotals();
            if (_netPrimed)
            {
                double dRx = Math.Max(0, rx - _prevBytesRx);
                double dTx = Math.Max(0, tx - _prevBytesTx);
                snap.NetDownKbps = Math.Round((dRx * 8.0 / 1000.0) / dt, 0);
                snap.NetUpKbps = Math.Round((dTx * 8.0 / 1000.0) / dt, 0);
                snap.NetPercent = (int)Math.Clamp(Math.Round((snap.NetDownKbps + snap.NetUpKbps) / 1000.0), 0, 100);
            }
            _netPrimed = true;
            _prevBytesRx = rx; _prevBytesTx = tx; _prevSampleTime = now;

            // Real-time GPU % / VRAM / Temp via native PDH + built-in AMD ADL / NVIDIA NvAPI
            _gpu.TriggerRefreshAsync();
            var gm = _gpu.Latest;
            snap.GpuPercent = gm.UtilizationPercent;
            snap.GpuUsedGb = gm.DedicatedUsedGb;
            snap.GpuTempC = gm.TemperatureC;
            snap.GpuTempSource = gm.TempSource;

            // Live CPU Temperature & Performance % / Effective Clock / Throttle detection (runs off UI thread)
            var tp = _thermal.Sample();
            snap.CpuTempC = tp.CpuTempC.HasValue ? (int)Math.Round(tp.CpuTempC.Value) : null;
            snap.CpuTempSource = tp.CpuTempSource;
            snap.CpuPerfPercent = tp.CpuPerfPercent;
            if (tp.HasPerfCounter)
                snap.ClockGhz = Math.Round(_baseGhz * (tp.CpuPerfPercent / 100.0), 2);

            int maxTemp = Math.Max(snap.CpuTempC ?? 0, snap.GpuTempC ?? 0);
            if (tp.HardwareThrottleFlag || maxTemp >= 92 || (snap.CpuPercent >= 80 && tp.HasPerfCounter && tp.CpuPerfPercent < 72))
            {
                snap.ThrottleState = "THROTTLE";
                snap.ThrottleReason = tp.HardwareThrottleFlag
                    ? "ACPI แจ้งเตือนฮาร์ดแวร์กำลังลดความเร็ว (Thermal Throttling)"
                    : maxTemp >= 92
                        ? $"ความร้อนสูงมาก ({maxTemp}°C) — อาจเกิด Thermal Throttle"
                        : $"CPU ทำงาน {snap.CpuPercent}% แต่คล็อกลดเหลือ {tp.CpuPerfPercent}% — Power/Thermal Throttle";
            }
            else if (maxTemp >= 82)
            {
                snap.ThrottleState = "HOT";
                snap.ThrottleReason = $"อุณหภูมิค่อนข้างสูง ({maxTemp}°C) — แนะนำเช็กพัดลม/ซิลิโคน";
            }
            else if (maxTemp >= 70)
            {
                snap.ThrottleState = "WARM";
                snap.ThrottleReason = $"อุ่นปกติ ({maxTemp}°C)";
            }
            else
            {
                snap.ThrottleState = "OK";
                snap.ThrottleReason = maxTemp > 0 ? $"เย็นปกติ ({maxTemp}°C)" : "ทำงานปกติ (Perf " + tp.CpuPerfPercent + "%)";
            }

            // Overall utilization includes real GPU load
            snap.TotalSystemPercent = (int)Math.Clamp(Math.Round((snap.CpuPercent * 0.42 + snap.RamPercent * 0.36 + snap.GpuPercent * 0.12 + snap.DiskPercent * 0.10) * 0.72), 0, 100);

            // Uptime
            var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
            snap.UptimeText = $"{up.Days}d {up.Hours}h {up.Minutes}m";

            // Top Tasks: only enumerate all OS processes when Home view needs it and at most every 2s
            if (includeProcesses && (now - _lastProcSample).TotalSeconds >= 2.0)
            {
                _lastProcSample = now;
                _cachedTopTasks = SampleProcesses();
            }
            snap.TopTasks = _cachedTopTasks;

            // Periodically refresh slower items (already on background thread)
            if ((now - _lastSlowRefresh).TotalSeconds > 20)
            {
                _lastSlowRefresh = now;
                RefreshPowerPlanInternal();
                RefreshNetworkAdapterName();
            }

            return snap;
        }
    }

    public void DisposeGpu()
    {
        _gpu.Dispose();
        _thermal.Dispose();
    }

    public static (string ramSpec, string gpuName) ReadRamSpeedHint()
    {
        return ("DDR4", "");
    }
}
