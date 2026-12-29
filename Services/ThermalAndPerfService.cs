using System.Runtime.InteropServices;

namespace KingPaswel.Services;

public sealed class ThermalPerfMetrics
{
    public int? CpuTempC { get; set; }
    public int CpuPerfPercent { get; set; } = 100;
    public bool HasPerfCounter { get; set; }
}

/// <summary>
/// Zero-dependency native PDH reader for live CPU Performance % (effective clock &amp; throttle detection)
/// and Thermal Zone Temperature (ACPI Kelvin -> Celsius), works even without Admin on most PCs/laptops.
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

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr hCounter, uint dwFormat, out uint lpdwType, out PDH_FMT_COUNTERVALUE pValue);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArray(IntPtr hCounter, uint dwFormat, ref uint lpdwBufferSize, out uint lpdwItemCount, IntPtr itemBuffer);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr hQuery);

    private IntPtr _query = IntPtr.Zero;
    private IntPtr _perfCounter = IntPtr.Zero;
    private IntPtr _tempCounter = IntPtr.Zero;
    private bool _ready;
    private bool _primed;

    public ThermalAndPerfService()
    {
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) return;
            uint r1 = PdhAddEnglishCounter(_query, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out _perfCounter);
            uint r2 = PdhAddEnglishCounter(_query, @"\Thermal Zone Information(*)\Temperature", IntPtr.Zero, out _tempCounter);
            _ready = (r1 == 0 || r2 == 0);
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
        var m = new ThermalPerfMetrics();
        if (!_ready || _query == IntPtr.Zero) return m;

        try
        {
            if (PdhCollectQueryData(_query) != 0 || !_primed) return m;

            if (_perfCounter != IntPtr.Zero &&
                PdhGetFormattedCounterValue(_perfCounter, PDH_FMT_DOUBLE, out _, out var perfVal) == 0 &&
                perfVal.CStatus == 0 && perfVal.DoubleValue > 0 && !double.IsNaN(perfVal.DoubleValue))
            {
                m.HasPerfCounter = true;
                m.CpuPerfPercent = (int)Math.Clamp(Math.Round(perfVal.DoubleValue), 10, 250);
            }

            if (_tempCounter != IntPtr.Zero)
            {
                var temps = ReadCounterArray(_tempCounter);
                double maxC = 0;
                foreach (var val in temps)
                {
                    if (val < 200 || val > 420 || double.IsNaN(val)) continue; // Ignore bogus ACPI values
                    double c = val - 273.15;
                    if (c >= 15 && c <= 125 && c > maxC)
                        maxC = c;
                }
                if (maxC >= 15) m.CpuTempC = (int)Math.Round(maxC);
            }
        }
        catch { }
        return m;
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
        if (_query != IntPtr.Zero)
        {
            try { PdhCloseQuery(_query); } catch { }
            _query = IntPtr.Zero;
        }
    }
}
