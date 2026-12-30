using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace KingPaswel.Services;

public sealed class GpuMetrics
{
    public int UtilizationPercent { get; set; }
    public double DedicatedUsedGb { get; set; }
    public int? TemperatureC { get; set; }
    public string TempSource { get; set; } = "";
}

/// <summary>
/// Lightweight real-time GPU utilization, VRAM, and TEMPERATURE reader with ZERO external software:
/// - Utilization &amp; VRAM: native Windows PDH GPU Engine counters (AMD, Intel, NVIDIA)
/// - AMD GPU Temp: built-in AMD driver library atiadlxx.dll (Overdrive5 / Overdrive6 / PMLog)
/// - NVIDIA GPU Temp: built-in NVIDIA driver library nvapi64.dll (NvAPI) + nvidia-smi.exe fallback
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
    private readonly object _stateLock = new();
    private bool _disposed;
    private int _sampling;
    private readonly string? _nvidiaSmiPath;
    private AmdAdlTempReader? _amdAdl;
    private NvidiaNvApiTempReader? _nvApi;
    private bool _driversInitialized;
    private volatile GpuMetrics _latest = new();

    public GpuMetrics Latest => _latest;

    public GpuTelemetryService()
    {
        string smi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        if (File.Exists(smi)) _nvidiaSmiPath = smi;
        // Initialize PDH & first native driver temp off the UI thread for instant startup
        TriggerRefreshAsync();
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
        if (_disposed || Interlocked.CompareExchange(ref _sampling, 1, 0) != 0) return;
        Task.Run(() =>
        {
            try
            {
                lock (_stateLock)
                {
                    if (_disposed) return;
                    if (!_pdhReady && _query == IntPtr.Zero)
                        InitPdh();
                    if (!_driversInitialized)
                    {
                        _driversInitialized = true;
                        _amdAdl = new AmdAdlTempReader();
                        _nvApi = new NvidiaNvApiTempReader();
                    }
                    var metrics = ReadMetricsInternal();
                    _latest = metrics;
                }
            }
            catch { }
            finally { Interlocked.Exchange(ref _sampling, 0); }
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

        // 2. Native driver GPU temperature (ZERO external apps, WHQL-signed driver DLLs only)
        TryReadNativeGpuTemp(m);

        // 3. Optional nvidia-smi fallback for NVIDIA utilization / temp
        if (!m.TemperatureC.HasValue && _nvidiaSmiPath != null)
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
                        {
                            m.TemperatureC = temp;
                            m.TempSource = "nvidia-smi";
                        }
                    }
                }
            }
            catch { }
        }

        return m;
    }

    private void TryReadNativeGpuTemp(GpuMetrics m)
    {
        if (_amdAdl != null && _amdAdl.IsAvailable)
        {
            int? amdTemp = _amdAdl.ReadTemperatureC();
            if (amdTemp.HasValue)
            {
                m.TemperatureC = amdTemp.Value;
                m.TempSource = "AMD ADL";
                return;
            }
        }

        if (_nvApi != null && _nvApi.IsAvailable)
        {
            int? nvTemp = _nvApi.ReadTemperatureC();
            if (nvTemp.HasValue)
            {
                m.TemperatureC = nvTemp.Value;
                m.TempSource = "NVIDIA NvAPI";
            }
        }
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
        lock (_stateLock)
        {
            _disposed = true;
            if (_query != IntPtr.Zero)
            {
                try { PdhCloseQuery(_query); } catch { }
                _query = IntPtr.Zero;
            }
            _amdAdl?.Dispose();
            _amdAdl = null;
        }
    }
}

/// <summary>
/// Built-in AMD Display Library (atiadlxx.dll) temperature reader.
/// Zero external software or kernel drivers required; works on GCN/Polaris/Vega/RDNA GPUs.
/// </summary>
internal sealed class AmdAdlTempReader : IDisposable
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr AdlMallocDelegate(int size);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdlCreateFn(AdlMallocDelegate callback, int enumConnectedAdapters);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Adl2CreateFn(AdlMallocDelegate callback, int enumConnectedAdapters, out IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdlDestroyFn();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Adl2DestroyFn(IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdlNumAdaptersFn(ref int numAdapters);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdlAdapterInfoFn(IntPtr info, int inputSize);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdlOd5TempFn(int adapterIndex, int thermalControllerIndex, ref ADLTemperature temp);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Adl2Od5TempFn(IntPtr context, int adapterIndex, int thermalControllerIndex, ref ADLTemperature temp);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Adl2PMLogFn(IntPtr context, int adapterIndex, out ADLPMLogDataOutput dataOutput);

    [StructLayout(LayoutKind.Sequential)]
    private struct ADLTemperature
    {
        public int iSize;
        public int iTemperature; // millidegrees C
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct AdapterInfo
    {
        public int iSize;
        public int iAdapterIndex;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strUDID;
        public int iBusNumber;
        public int iDeviceNumber;
        public int iFunctionNumber;
        public int iVendorID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strAdapterName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strDisplayName;
        public int iPresent;
        public int iExist;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strDriverPath;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strDriverPathExt;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strPNPString;
        public int iOSDisplayIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ADLSingleSensorData
    {
        public int supported;
        public int value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ADLPMLogDataOutput
    {
        public int size;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
        public ADLSingleSensorData[] sensors;
    }

    private const int PMLOG_TEMPERATURE_EDGE = 2;
    private const int PMLOG_TEMPERATURE_MEM = 3;
    private const int PMLOG_TEMPERATURE_HOTSPOT = 27;

    private readonly object _lock = new();
    private IntPtr _lib = IntPtr.Zero;
    private IntPtr _adl2Ctx = IntPtr.Zero;
    private bool _adl1Ready;
    private readonly AdlMallocDelegate _allocCallback; // kept rooted for GC safety
    private readonly List<int> _amdAdapterIndices = new();

    private AdlDestroyFn? _destroy1;
    private Adl2DestroyFn? _destroy2;
    private AdlOd5TempFn? _od5Temp;
    private Adl2Od5TempFn? _adl2Od5Temp;
    private Adl2PMLogFn? _pmLog;

    public bool IsAvailable { get; private set; }

    public AmdAdlTempReader()
    {
        _allocCallback = size => Marshal.AllocCoTaskMem(size);
        try
        {
            if (!NativeLibrary.TryLoad("atiadlxx.dll", out _lib)) return;

            var numFn = GetFn<AdlNumAdaptersFn>("ADL_Adapter_NumberOfAdapters_Get");
            var infoFn = GetFn<AdlAdapterInfoFn>("ADL_Adapter_AdapterInfo_Get");
            _destroy1 = GetFn<AdlDestroyFn>("ADL_Main_Control_Destroy");
            _destroy2 = GetFn<Adl2DestroyFn>("ADL2_Main_Control_Destroy");
            _od5Temp = GetFn<AdlOd5TempFn>("ADL_Overdrive5_Temperature_Get");
            _adl2Od5Temp = GetFn<Adl2Od5TempFn>("ADL2_Overdrive5_Temperature_Get");
            _pmLog = GetFn<Adl2PMLogFn>("ADL2_New_QueryPMLogData_Get");

            var create2 = GetFn<Adl2CreateFn>("ADL2_Main_Control_Create");
            if (create2 != null && create2(_allocCallback, 0, out _adl2Ctx) != 0)
                _adl2Ctx = IntPtr.Zero;

            var create1 = GetFn<AdlCreateFn>("ADL_Main_Control_Create");
            if (create1 != null && create1(_allocCallback, 0) == 0)
                _adl1Ready = true;

            if ((_adl1Ready || _adl2Ctx != IntPtr.Zero) && numFn != null && infoFn != null)
            {
                int count = 0;
                if (numFn(ref count) == 0 && count > 0 && count <= 64)
                {
                    int sz = Marshal.SizeOf<AdapterInfo>();
                    IntPtr ptr = Marshal.AllocHGlobal(sz * count);
                    try
                    {
                        if (infoFn(ptr, sz * count) == 0)
                        {
                            var seen = new HashSet<int>();
                            for (int i = 0; i < count; i++)
                            {
                                var info = Marshal.PtrToStructure<AdapterInfo>(IntPtr.Add(ptr, i * sz));
                                bool isAmd = info.strAdapterName != null &&
                                    (info.strAdapterName.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
                                     info.strAdapterName.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ||
                                     info.strAdapterName.Contains("ATI", StringComparison.OrdinalIgnoreCase));
                                if (isAmd && seen.Add(info.iAdapterIndex))
                                    _amdAdapterIndices.Add(info.iAdapterIndex);
                            }
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(ptr);
                    }
                }
            }

            IsAvailable = _amdAdapterIndices.Count > 0 && (_pmLog != null || _od5Temp != null || _adl2Od5Temp != null);
        }
        catch
        {
            IsAvailable = false;
        }
    }

    private T? GetFn<T>(string exportName) where T : Delegate
    {
        if (_lib == IntPtr.Zero) return null;
        if (!NativeLibrary.TryGetExport(_lib, exportName, out IntPtr addr)) return null;
        return Marshal.GetDelegateForFunctionPointer<T>(addr);
    }

    public int? ReadTemperatureC()
    {
        if (!IsAvailable) return null;
        lock (_lock)
        {
            int best = 0;
            foreach (int idx in _amdAdapterIndices)
            {
                // 1. Modern RDNA / RX 5000-9000 via ADL2 PMLog
                if (_pmLog != null && _adl2Ctx != IntPtr.Zero)
                {
                    try
                    {
                        if (_pmLog(_adl2Ctx, idx, out var outData) == 0 && outData.sensors != null)
                        {
                            int t = 0;
                            if (outData.sensors.Length > PMLOG_TEMPERATURE_EDGE && outData.sensors[PMLOG_TEMPERATURE_EDGE].supported != 0)
                                t = outData.sensors[PMLOG_TEMPERATURE_EDGE].value;
                            else if (outData.sensors.Length > PMLOG_TEMPERATURE_HOTSPOT && outData.sensors[PMLOG_TEMPERATURE_HOTSPOT].supported != 0)
                                t = outData.sensors[PMLOG_TEMPERATURE_HOTSPOT].value;
                            if (t >= 15 && t <= 125 && t > best) best = t;
                        }
                    }
                    catch { }
                }

                // 2. Classic GCN / R7 / R9 / RX 400-500 / Vega via Overdrive5
                if (best == 0 && _od5Temp != null && _adl1Ready)
                {
                    try
                    {
                        var temp = new ADLTemperature { iSize = Marshal.SizeOf<ADLTemperature>() };
                        if (_od5Temp(idx, 0, ref temp) == 0)
                        {
                            int c = (int)Math.Round(temp.iTemperature / 1000.0);
                            if (c >= 15 && c <= 125 && c > best) best = c;
                        }
                    }
                    catch { }
                }

                if (best == 0 && _adl2Od5Temp != null && _adl2Ctx != IntPtr.Zero)
                {
                    try
                    {
                        var temp = new ADLTemperature { iSize = Marshal.SizeOf<ADLTemperature>() };
                        if (_adl2Od5Temp(_adl2Ctx, idx, 0, ref temp) == 0)
                        {
                            int c = (int)Math.Round(temp.iTemperature / 1000.0);
                            if (c >= 15 && c <= 125 && c > best) best = c;
                        }
                    }
                    catch { }
                }
            }
            return best >= 15 ? best : null;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            IsAvailable = false;
            try { if (_adl1Ready && _destroy1 != null) _destroy1(); } catch { }
            _adl1Ready = false;
            try { if (_adl2Ctx != IntPtr.Zero && _destroy2 != null) _destroy2(_adl2Ctx); } catch { }
            _adl2Ctx = IntPtr.Zero;
            if (_lib != IntPtr.Zero)
            {
                try { NativeLibrary.Free(_lib); } catch { }
                _lib = IntPtr.Zero;
            }
        }
    }
}

/// <summary>
/// Built-in NVIDIA nvapi64.dll temperature reader (ZERO external apps required).
/// </summary>
internal sealed class NvidiaNvApiTempReader
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr QueryInterfaceFn(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvApiInitFn();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvApiEnumGpusFn([Out] IntPtr[] gpuHandles, out int count);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvApiGetThermalFn(IntPtr gpuHandle, int sensorIndex, ref NvGpuThermalSettings settings);

    [StructLayout(LayoutKind.Sequential)]
    private struct NvSensor
    {
        public int controller;
        public int defaultMinTemp;
        public int defaultMaxTemp;
        public int currentTemp;
        public int target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvGpuThermalSettings
    {
        public uint version;
        public uint count;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public NvSensor[] sensors;
    }

    private const uint ID_INITIALIZE = 0x0150E828;
    private const uint ID_ENUM_PHYSICAL_GPUS = 0xE5AC921F;
    private const uint ID_GPU_GET_THERMAL_SETTINGS = 0xE3640A56;

    private readonly IntPtr[] _gpus = new IntPtr[64];
    private readonly int _gpuCount;
    private readonly NvApiGetThermalFn? _getThermal;

    public bool IsAvailable => _gpuCount > 0 && _getThermal != null;

    public NvidiaNvApiTempReader()
    {
        try
        {
            if (!NativeLibrary.TryLoad("nvapi64.dll", out IntPtr lib)) return;
            if (!NativeLibrary.TryGetExport(lib, "nvapi_QueryInterface", out IntPtr qiPtr)) return;
            var qi = Marshal.GetDelegateForFunctionPointer<QueryInterfaceFn>(qiPtr);

            IntPtr initPtr = qi(ID_INITIALIZE);
            IntPtr enumPtr = qi(ID_ENUM_PHYSICAL_GPUS);
            IntPtr thermPtr = qi(ID_GPU_GET_THERMAL_SETTINGS);
            if (initPtr == IntPtr.Zero || enumPtr == IntPtr.Zero || thermPtr == IntPtr.Zero) return;

            var init = Marshal.GetDelegateForFunctionPointer<NvApiInitFn>(initPtr);
            if (init() != 0) return;

            var enumFn = Marshal.GetDelegateForFunctionPointer<NvApiEnumGpusFn>(enumPtr);
            if (enumFn(_gpus, out _gpuCount) != 0) { _gpuCount = 0; return; }

            _getThermal = Marshal.GetDelegateForFunctionPointer<NvApiGetThermalFn>(thermPtr);
        }
        catch
        {
            _gpuCount = 0;
        }
    }

    public int? ReadTemperatureC()
    {
        if (!IsAvailable || _getThermal == null) return null;
        int best = 0;
        for (int i = 0; i < _gpuCount; i++)
        {
            try
            {
                var st = new NvGpuThermalSettings
                {
                    sensors = new NvSensor[3]
                };
                st.version = (uint)(Marshal.SizeOf<NvGpuThermalSettings>() | (2 << 16));
                if (_getThermal(_gpus[i], 15, ref st) == 0 && st.sensors != null)
                {
                    for (int s = 0; s < Math.Min(st.count, 3); s++)
                    {
                        int t = st.sensors[s].currentTemp;
                        if (t >= 15 && t <= 125 && t > best) best = t;
                    }
                }
            }
            catch { }
        }
        return best >= 15 ? best : null;
    }
}
