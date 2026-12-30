using System.Runtime.InteropServices;

namespace KingPaswel.Services;

public sealed class ThermalPerfMetrics
{
    public double? CpuTempC { get; set; }
    public string CpuTempSource { get; set; } = "";
    public int CpuPerfPercent { get; set; } = 100;
    public bool HasPerfCounter { get; set; }
    public bool HardwareThrottleFlag { get; set; }
}

/// <summary>
/// Zero-dependency native PDH + passive WMI reader for live CPU Performance %, CPU Temperature,
/// and hardware Throttle Reasons — zero external kernel drivers bundled.
/// Sources checked in order:
///   1) Windows PDH Thermal Zone (High Precision 0.1°C &amp; standard Temperature)
///   2) Optional already-running LibreHardwareMonitor / OpenHardwareMonitor WMI sensors
///   3) Elevated WMI MSAcpi_ThermalZoneTemperature (skips BIOS-frozen 25.0°C placeholders)
/// </summary>
public sealed class ThermalAndPerfService : IDisposable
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
    private static extern uint PdhGetFormattedCounterValue(IntPtr hCounter, uint dwFormat, out uint lpdwType, out PDH_FMT_COUNTERVALUE pValue);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArray(IntPtr hCounter, uint dwFormat, ref uint lpdwBufferSize, out uint lpdwItemCount, IntPtr itemBuffer);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr hQuery);

    private IntPtr _query = IntPtr.Zero;
    private IntPtr _perfCounter = IntPtr.Zero;
    private IntPtr _hpTempCounter = IntPtr.Zero;
    private IntPtr _tempCounter = IntPtr.Zero;
    private IntPtr _throttleCounter = IntPtr.Zero;
    private bool _pdhInitAttempted;
    private bool _ready;
    private bool _primed;

    // Background passive WMI fallback (for MSAcpi / LHM / OHM)
    private readonly object _wmiLock = new();
    private double? _wmiTempC;
    private string _wmiTempSource = "";
    private int _wmiBusy;
    private DateTime _lastWmiPoll = DateTime.MinValue;
    private readonly CpuHardwareTempService _lhmCpu = new(AppSettingsService.Current.EnableCpuHardwareSensor);

    public string CpuSensorStatus => _lhmCpu.StatusText;
    public void SetHardwareSensorEnabled(bool enabled) => _lhmCpu.SetEnabled(enabled);

    public ThermalAndPerfService()
    {
        // PDH initialization is deferred to first background Sample() call for instant startup
    }

    private void EnsurePdhInitialized()
    {
        if (_pdhInitAttempted) return;
        _pdhInitAttempted = true;
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) return;
            uint r1 = PdhAddEnglishCounter(_query, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out _perfCounter);
            uint r2 = PdhAddEnglishCounter(_query, @"\Thermal Zone Information(*)\High Precision Temperature", IntPtr.Zero, out _hpTempCounter);
            uint r3 = PdhAddEnglishCounter(_query, @"\Thermal Zone Information(*)\Temperature", IntPtr.Zero, out _tempCounter);
            uint r4 = PdhAddEnglishCounter(_query, @"\Thermal Zone Information(*)\Throttle Reasons", IntPtr.Zero, out _throttleCounter);
            _ready = (r1 == 0 || r2 == 0 || r3 == 0 || r4 == 0);
            if (_ready)
            {
                PdhCollectQueryData(_query);
                _primed = true;
            }
        }
        catch { _ready = false; }
    }

    public ThermalPerfMetrics Sample()
    {
        EnsurePdhInitialized();
        var m = new ThermalPerfMetrics();
        if (_ready && _query != IntPtr.Zero)
        {
            try
            {
                if (PdhCollectQueryData(_query) == 0 && _primed)
                {
                    if (_perfCounter != IntPtr.Zero &&
                        PdhGetFormattedCounterValue(_perfCounter, PDH_FMT_DOUBLE, out _, out var perfVal) == 0 &&
                        perfVal.CStatus == 0 && perfVal.DoubleValue > 0 && !double.IsNaN(perfVal.DoubleValue))
                    {
                        m.HasPerfCounter = true;
                        m.CpuPerfPercent = (int)Math.Clamp(Math.Round(perfVal.DoubleValue), 10, 250);
                    }

                    // 1. Prefer High Precision Temperature (tenths of Kelvin -> 0.1°C resolution)
                    double maxC = 0;
                    if (_hpTempCounter != IntPtr.Zero)
                    {
                        foreach (var val in ReadCounterArray(_hpTempCounter))
                        {
                            if (val < 2000 || val > 4200 || double.IsNaN(val)) continue;
                            double c = (val / 10.0) - 273.15;
                            // Skip placeholder/frozen ACPI 25.0°C (298K / 2982) reported by locked BIOS thermal zones
                            if (c >= 24.5 && c <= 25.5) continue;
                            if (c >= 28 && c <= 125 && c > maxC)
                                maxC = c;
                        }
                    }

                    // 2. Fallback to whole-Kelvin Temperature counter
                    if (maxC < 28 && _tempCounter != IntPtr.Zero)
                    {
                        foreach (var val in ReadCounterArray(_tempCounter))
                        {
                            if (val < 200 || val > 420 || double.IsNaN(val)) continue;
                            double c = val - 273.15;
                            if (c >= 24.5 && c <= 25.5) continue;
                            if (c >= 28 && c <= 125 && c > maxC)
                                maxC = c;
                        }
                    }
                    if (maxC >= 28)
                    {
                        m.CpuTempC = Math.Round(maxC, 1);
                        m.CpuTempSource = "PDH ACPI";
                    }

                    // 3. Hardware Throttle Reasons (> 0 indicates active ACPI thermal throttling)
                    if (_throttleCounter != IntPtr.Zero)
                    {
                        foreach (var val in ReadCounterArray(_throttleCounter))
                        {
                            if (val > 0 && !double.IsNaN(val))
                            {
                                m.HardwareThrottleFlag = true;
                                break;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        // Trigger passive WMI poll every 6 seconds (for LibreHardwareMonitor / OpenHardwareMonitor / elevated MSAcpi)
        if ((DateTime.UtcNow - _lastWmiPoll).TotalSeconds >= 6 &&
            Interlocked.CompareExchange(ref _wmiBusy, 1, 0) == 0)
        {
            _lastWmiPoll = DateTime.UtcNow;
            Task.Run(() =>
            {
                try
                {
                    var (wt, ws) = TryReadWmiCpuTemp();
                    lock (_wmiLock)
                    {
                        _wmiTempC = wt;
                        _wmiTempSource = ws;
                    }
                }
                catch { }
                finally { Interlocked.Exchange(ref _wmiBusy, 0); }
            });
        }

        // 0. Preferred: Embedded LibreHardwareMonitorLib (PawnIO) when user toggle is ON
        if (AppSettingsService.Current.EnableCpuHardwareSensor)
        {
            var (lt, ls) = _lhmCpu.Sample();
            if (lt.HasValue)
            {
                m.CpuTempC = lt;
                m.CpuTempSource = ls;
                return m;
            }
        }

        // Prefer accurate external LHM/OHM CPU Package sensor if available, else PDH ACPI, else WMI MSAcpi
        double? wmiTemp;
        string wmiSrc;
        lock (_wmiLock)
        {
            wmiTemp = _wmiTempC;
            wmiSrc = _wmiTempSource;
        }
        if (wmiTemp.HasValue && (wmiSrc == "LibreHW" || wmiSrc == "OpenHW" || !m.CpuTempC.HasValue))
        {
            m.CpuTempC = wmiTemp;
            m.CpuTempSource = wmiSrc;
        }

        return m;
    }

    private static (double? tempC, string source) TryReadWmiCpuTemp()
    {
        var locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
        if (locatorType == null) return (null, "");

        dynamic? locator = Activator.CreateInstance(locatorType);
        if (locator == null) return (null, "");

        // 1. Check already-running LibreHardwareMonitor / OpenHardwareMonitor (exact Intel/AMD CPU Package MSR temp)
        foreach (var (ns, label) in new[]
                 {
                     (@"root\LibreHardwareMonitor", "LibreHW"),
                     (@"root\OpenHardwareMonitor", "OpenHW")
                 })
        {
            try
            {
                dynamic svc = locator.ConnectServer(".", ns);
                dynamic rows = svc.ExecQuery("SELECT Name, Value FROM Sensor WHERE SensorType='Temperature'");
                double pkgTemp = 0, anyCpuTemp = 0;
                foreach (dynamic row in rows)
                {
                    string name = Convert.ToString(row.Name) ?? "";
                    double val = Convert.ToDouble(row.Value);
                    if (val < 20 || val > 125 || double.IsNaN(val)) continue;
                    if (name.Contains("CPU Package", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Tdie", StringComparison.OrdinalIgnoreCase))
                    {
                        if (val > pkgTemp) pkgTemp = val;
                    }
                    else if (name.Contains("CPU", StringComparison.OrdinalIgnoreCase) ||
                             name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                    {
                        if (val > anyCpuTemp) anyCpuTemp = val;
                    }
                }
                double best = pkgTemp > 0 ? pkgTemp : anyCpuTemp;
                if (best >= 20) return (Math.Round(best, 1), label);
            }
            catch { }
        }

        // 2. Fallback to elevated root\wmi MSAcpi_ThermalZoneTemperature (skips frozen 25.0°C)
        try
        {
            dynamic svc = locator.ConnectServer(".", @"root\wmi");
            dynamic rows = svc.ExecQuery("SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            double maxC = 0;
            foreach (dynamic row in rows)
            {
                double raw = Convert.ToDouble(row.CurrentTemperature);
                if (raw < 2000 || raw > 4200 || double.IsNaN(raw)) continue;
                double c = (raw / 10.0) - 273.15;
                if (c >= 24.5 && c <= 25.5) continue;
                if (c >= 28 && c <= 125 && c > maxC)
                    maxC = c;
            }
            if (maxC >= 28) return (Math.Round(maxC, 1), "WMI ACPI");
        }
        catch { }

        return (null, "");
    }

    private static List<double> ReadCounterArray(IntPtr counter)
    {
        var list = new List<double>();
        uint bufSize = 0;
        if (PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE, ref bufSize, out _, IntPtr.Zero) != PDH_MORE_DATA || bufSize == 0)
            return list;

        IntPtr buffer = Marshal.AllocHGlobal((int)bufSize);
        try
        {
            if (PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE, ref bufSize, out uint count, buffer) != 0)
                return list;
            int itemSize = Marshal.SizeOf<PDH_FMT_COUNTERVALUE_ITEM>();
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<PDH_FMT_COUNTERVALUE_ITEM>(IntPtr.Add(buffer, i * itemSize));
                if (item.FmtValue.CStatus == 0)
                    list.Add(item.FmtValue.DoubleValue);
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
        _lhmCpu.Dispose();
        if (_query != IntPtr.Zero)
        {
            try { PdhCloseQuery(_query); } catch { }
            _query = IntPtr.Zero;
        }
    }
}
