using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace KingPaswel.Services;

public sealed class GpuMetrics
{
    public int UtilizationPercent { get; set; }
    public double DedicatedUsedGb { get; set; }
    public int? TemperatureC { get; set; }
}

/// <summary>
/// Lightweight real-time GPU utilization &amp; VRAM reader using native Windows PDH counters
/// (zero extra NuGet packages), with optional nvidia-smi temperature/metrics support.
/// </summary>
public sealed class GpuTelemetryService : IDisposable
{
    private const uint PDH_FMT_DOUBLE = 0x00000200;
    private const uint PDH_MORE_DATA = 0x800007D2;

    [StructLayout(LayoutKind.Sequential)]
    private struct PDH_FMT_COUNTERVALUE
    {
        public uint CStatus;
        public double DoubleValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PDH_FMT_COUNTERVALUE_ITEM
    {
        public IntPtr szName;
        public PDH_FMT_COUNTERVALUE FmtValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? szDataSource, IntPtr dwUserData, out IntPtr phQuery);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr hQuery);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArray(IntPtr hCounter, uint dwFormat, ref uint lpdwBufferSize, out uint lpdwItemCount, IntPtr itemBuffer);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr hQuery);

    private IntPtr _query = IntPtr.Zero;
    private IntPtr _utilCounter = IntPtr.Zero;
    private IntPtr _memCounter = IntPtr.Zero;
    private bool _pdhReady;
    private bool _primed;
    private bool _sampling;
    private readonly string? _nvidiaSmiPath;
    private GpuMetrics _latest = new();

    public GpuMetrics Latest => _latest;

    public GpuTelemetryService()
    {
        string smi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        if (File.Exists(smi)) _nvidiaSmiPath = smi;
        InitPdh();
    }

    private void InitPdh()
    {
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) return;
            uint r1 = PdhAddEnglishCounter(_query, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out _utilCounter);
            uint r2 = PdhAddEnglishCounter(_query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out _memCounter);
            _pdhReady = (r1 == 0 || r2 == 0);
            if (_pdhReady)
            {
                PdhCollectQueryData(_query);
                _primed = true;
            }
        }
        catch { _pdhReady = false; }
    }

    /// <summary>
    /// Refreshes GPU telemetry asynchronously on a background thread so the UI never stutters.
    /// </summary>
    public void TriggerRefreshAsync()
    {
        if (_sampling) return;
        _sampling = true;
        Task.Run(() =>
        {
            try
            {
                var metrics = ReadMetricsInternal();
                _latest = metrics;
            }
            catch { }
            finally { _sampling = false; }
        });
    }

    private GpuMetrics ReadMetricsInternal()
    {
        var m = new GpuMetrics();

        // 1. Native PDH GPU Engine + Adapter Memory (works on AMD, Intel & NVIDIA!)
        if (_pdhReady && _query != IntPtr.Zero)
        {
            if (PdhCollectQueryData(_query) == 0 && _primed)
            {
                if (_utilCounter != IntPtr.Zero)
                {
                    var items = ReadCounterArray(_utilCounter);
                    var perAdapter = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                    foreach (var (name, val) in items)
                    {
                        if (val < 0 || double.IsNaN(val)) continue;
                        // Group by adapter LUID so multi-GPU laptops don't double-sum unrelated GPUs
                        string luid = ExtractLuid(name);
                        perAdapter[luid] = perAdapter.TryGetValue(luid, out var prev) ? prev + val : val;
                    }
                    if (perAdapter.Count > 0)
                        m.UtilizationPercent = (int)Math.Clamp(Math.Round(perAdapter.Values.Max()), 0, 100);
                }

                if (_memCounter != IntPtr.Zero)
                {
                    var items = ReadCounterArray(_memCounter);
                    double maxBytes = 0;
                    foreach (var (_, val) in items)
                    {
                        if (val > maxBytes && !double.IsNaN(val))
                            maxBytes = val;
                    }
                    m.DedicatedUsedGb = Math.Round(maxBytes / 1073741824.0, 2);
                }
            }
        }

        // 2. Optional nvidia-smi for real GPU temperature & utilization fallback
        if (_nvidiaSmiPath != null)
        {
            try
            {
                var psi = new ProcessStartInfo(_nvidiaSmiPath, "--query-gpu=utilization.gpu,memory.used,temperature.gpu --format=csv,noheader,nounits")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };
                using var p = Process.Start(psi);
                if (p != null)
                {
                    string line = p.StandardOutput.ReadLine() ?? "";
                    p.WaitForExit(1500);
                    var parts = line.Split(',');
                    if (parts.Length >= 3)
                    {
                        if (int.TryParse(parts[0].Trim(), out int u) && u > m.UtilizationPercent)
                            m.UtilizationPercent = Math.Clamp(u, 0, 100);
                        if (double.TryParse(parts[1].Trim(), out double mb) && mb > 0)
                            m.DedicatedUsedGb = Math.Round(mb / 1024.0, 2);
                        if (int.TryParse(parts[2].Trim(), out int temp) && temp > 0 && temp < 150)
                            m.TemperatureC = temp;
                    }
                }
            }
            catch { }
        }

        return m;
    }

    private static string ExtractLuid(string instanceName)
    {
        int idx = instanceName.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return "gpu0";
        int end = instanceName.IndexOf("_phys_", idx, StringComparison.OrdinalIgnoreCase);
        return end > idx ? instanceName[idx..end] : instanceName[idx..];
    }

    private static List<(string name, double value)> ReadCounterArray(IntPtr counter)
    {
        var list = new List<(string, double)>();
        uint bufSize = 0;
        uint status = PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE, ref bufSize, out uint count, IntPtr.Zero);
        if (status != PDH_MORE_DATA || bufSize == 0) return list;

        IntPtr buffer = Marshal.AllocHGlobal((int)bufSize);
        try
        {
            status = PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE, ref bufSize, out count, buffer);
            if (status != 0) return list;

            int itemSize = Marshal.SizeOf<PDH_FMT_COUNTERVALUE_ITEM>();
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<PDH_FMT_COUNTERVALUE_ITEM>(IntPtr.Add(buffer, i * itemSize));
                string name = item.szName != IntPtr.Zero ? (Marshal.PtrToStringUni(item.szName) ?? "") : "";
                if (item.FmtValue.CStatus == 0)
                    list.Add((name, item.FmtValue.DoubleValue));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        return list;
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero)
        {
            try { PdhCloseQuery(_query); } catch { }
            _query = IntPtr.Zero;
        }
    }
}
