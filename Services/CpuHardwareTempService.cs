using System.IO;
using LibreHardwareMonitor.Hardware;

namespace KingPaswel.Services;

/// <summary>
/// Embedded CPU package/core temperature reader powered by LibreHardwareMonitorLib 0.9.6 (PawnIO backend).
/// Safely gated behind an on/off user setting so users can turn it off anytime for strict kernel anti-cheat games.
/// </summary>
public sealed class CpuHardwareTempService : IDisposable
{
    private readonly object _lock = new();
    private Computer? _computer;
    private bool _enabled;
    private bool _failedToOpen;
    private DateTime _lastPoll = DateTime.MinValue;
    private double? _lastTempC;
    private string _lastSource = "";
    private string _status = "";

    public bool IsEnabled => _enabled;
    public string StatusText => _status;
    public double? LastTempC => _lastTempC;
    public string LastSource => _lastSource;

    public static bool IsPawnIoInstalled()
    {
        try
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return File.Exists(Path.Combine(pf, "PawnIO", "PawnIOLib.dll")) ||
                   File.Exists(Path.Combine(Environment.SystemDirectory, "drivers", "PawnIO.sys"));
        }
        catch { return false; }
    }

    public CpuHardwareTempService(bool initialEnabled)
    {
        _enabled = initialEnabled;
        UpdateIdleStatus();
    }

    public void SetEnabled(bool enabled)
    {
        lock (_lock)
        {
            if (_enabled == enabled && (enabled ? _computer != null || _failedToOpen : _computer == null))
                return;

            _enabled = enabled;
            _failedToOpen = false;
            _lastTempC = null;
            _lastSource = "";
            _lastPoll = DateTime.MinValue;

            if (!enabled)
            {
                CloseInternal();
                _status = AppSettingsService.T("ปิดใช้งานอยู่ (ปลอดภัยสูงสุดสำหรับ Anti-Cheat)", "Disabled (safest for kernel anti-cheat)");
            }
            else
            {
                UpdateIdleStatus();
            }
        }
    }

    public (double? tempC, string source) Sample()
    {
        lock (_lock)
        {
            if (!_enabled) return (null, "");

            // Avoid retrying aggressively if driver failed to open (missing Admin/PawnIO/blocked)
            if (_failedToOpen) return (null, "");

            // Throttle sensor reads to ~1.5s to stay ultra-lightweight
            if (_computer != null && (DateTime.UtcNow - _lastPoll).TotalMilliseconds < 1400)
                return (_lastTempC, _lastSource);

            if (!TweakEngine.IsAdministrator())
            {
                _failedToOpen = true;
                _status = AppSettingsService.T(
                    "ต้องเปิดแบบ Run as Administrator เพื่ออ่านอุณหภูมิ CPU",
                    "Run as Administrator required for CPU sensor");
                return (null, "");
            }

            if (_computer == null)
            {
                if (!TryOpenInternal())
                    return (null, "");
            }

            try
            {
                _lastPoll = DateTime.UtcNow;
                double pkgTemp = 0;
                double coreAvg = 0;
                double maxCore = 0;
                int coreCnt = 0;

                foreach (var hw in _computer!.Hardware)
                {
                    if (hw.HardwareType != HardwareType.Cpu) continue;
                    hw.Update();

                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType != SensorType.Temperature || !s.Value.HasValue) continue;
                        double v = s.Value.Value;
                        if (v < 15 || v > 125 || double.IsNaN(v)) continue;

                        string name = s.Name ?? "";
                        if (name.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                            name.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ||
                            name.Contains("Tdie", StringComparison.OrdinalIgnoreCase) ||
                            name.Contains("Core (Tctl", StringComparison.OrdinalIgnoreCase))
                        {
                            if (v > pkgTemp) pkgTemp = v;
                        }
                        else if (name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                        {
                            if (name.Contains("Average", StringComparison.OrdinalIgnoreCase))
                                coreAvg = v;
                            else
                            {
                                if (v > maxCore) maxCore = v;
                                coreCnt++;
                            }
                        }
                    }
                }

                if (pkgTemp > 0)
                {
                    _lastTempC = Math.Round(pkgTemp, 1);
                    _lastSource = "LHM Package";
                }
                else if (coreAvg > 0)
                {
                    _lastTempC = Math.Round(coreAvg, 1);
                    _lastSource = "LHM Core Avg";
                }
                else if (maxCore > 0)
                {
                    _lastTempC = Math.Round(maxCore, 1);
                    _lastSource = $"LHM Core Max ({coreCnt})";
                }
                else
                {
                    _lastTempC = null;
                    _lastSource = "";
                }

                _status = _lastTempC.HasValue
                    ? AppSettingsService.T(
                        $"กำลังอ่านค่าสด: {_lastTempC:0.#}°C ({_lastSource})",
                        $"Active: {_lastTempC:0.#}°C ({_lastSource})")
                    : AppSettingsService.T(
                        "เปิดไดรเวอร์แล้ว แต่ไม่พบเซ็นเซอร์อุณหภูมิ CPU",
                        "Driver active, no CPU temperature sensor reported");

                return (_lastTempC, _lastSource);
            }
            catch (Exception ex)
            {
                _failedToOpen = true;
                CloseInternal();
                _status = AppSettingsService.T(
                    $"อ่านเซ็นเซอร์ไม่ได้: {ex.Message}",
                    $"Sensor error: {ex.Message}");
                return (null, "");
            }
        }
    }

    private bool TryOpenInternal()
    {
        try
        {
            var comp = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = false,
                IsMemoryEnabled = false,
                IsMotherboardEnabled = false,
                IsControllerEnabled = false,
                IsNetworkEnabled = false,
                IsStorageEnabled = false,
                IsBatteryEnabled = false
            };
            comp.Open();
            _computer = comp;
            return true;
        }
        catch (Exception ex)
        {
            _failedToOpen = true;
            _status = !IsPawnIoInstalled()
                ? AppSettingsService.T(
                    "ยังไม่พบไดรเวอร์ PawnIO บนเครื่อง (กดปุ่มติดตั้งด้านขวา)",
                    "PawnIO driver not installed (click install button)")
                : AppSettingsService.T(
                    $"เปิดไดรเวอร์ CPU ไม่สำเร็จ: {ex.Message}",
                    $"Failed to open CPU driver: {ex.Message}");
            return false;
        }
    }

    private void UpdateIdleStatus()
    {
        if (!_enabled)
            _status = AppSettingsService.T("ปิดใช้งานอยู่ (ปลอดภัยสูงสุดสำหรับ Anti-Cheat)", "Disabled (safest for kernel anti-cheat)");
        else if (!TweakEngine.IsAdministrator())
            _status = AppSettingsService.T("พร้อมใช้งาน (ต้องเปิดแบบ Run as Administrator)", "Ready (requires Run as Administrator)");
        else if (!IsPawnIoInstalled())
            _status = AppSettingsService.T("ยังไม่พบไดรเวอร์ PawnIO บนเครื่อง", "PawnIO driver not installed");
        else
            _status = AppSettingsService.T("เปิดใช้งานอยู่ · กำลังรออ่านค่า...", "Enabled · initializing sensor...");
    }

    private void CloseInternal()
    {
        if (_computer != null)
        {
            try { _computer.Close(); } catch { }
            _computer = null;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            CloseInternal();
        }
    }
}
