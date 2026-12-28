using System.Diagnostics;
using Microsoft.Win32;

namespace KingPaswel.Services;

public class FiveMProcessInfo
{
    public int Pid { get; set; }
    public string ProcessName { get; set; } = "";
    public string Role { get; set; } = "Game";
    public bool IsMainGame { get; set; }
    public double MemoryMb { get; set; }
    public string PriorityText { get; set; } = "Normal";
    public long AffinityMask { get; set; }
    public string AffinityText { get; set; } = "All";
}

/// <summary>
/// Dedicated Affinity Manager &amp; CPU/IO Priority controller for FiveM processes,
/// supporting both live runtime tuning and persistent Windows IFEO PerfOptions registry values.
/// </summary>
public sealed class FiveMManagerService
{
    private const string IfeoRoot = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options";

    // Common FiveM executables (main GTA game process across builds + launcher)
    public static readonly string[] PersistentGameExes =
    {
        "FiveM_GTAProcess.exe",
        "FiveM_b2372_GTAProcess.exe",
        "FiveM_b2545_GTAProcess.exe",
        "FiveM_b2612_GTAProcess.exe",
        "FiveM_b2699_GTAProcess.exe",
        "FiveM_b2802_GTAProcess.exe",
        "FiveM_b2944_GTAProcess.exe",
        "FiveM_b3095_GTAProcess.exe",
        "FiveM_b3258_GTAProcess.exe",
        "FiveM_b3323_GTAProcess.exe",
        "FiveM_b3407_GTAProcess.exe",
        "FiveM_b3570_GTAProcess.exe",
        "FiveM_b3889_GTAProcess.exe",
        "FiveM.exe"
    };

    public static readonly (string Key, string Label, ProcessPriorityClass Class, int RegCpuPriority, int RegIoPriority)[] PriorityOptions =
    {
        ("Idle", "Idle", ProcessPriorityClass.Idle, 1, 0),
        ("BelowNormal", "Below Normal", ProcessPriorityClass.BelowNormal, 5, 1),
        ("Normal", "Normal", ProcessPriorityClass.Normal, 2, 2),
        ("AboveNormal", "Above Normal", ProcessPriorityClass.AboveNormal, 6, 2),
        ("High", "High ★", ProcessPriorityClass.High, 3, 3),
        ("RealTime", "RealTime ⚠", ProcessPriorityClass.RealTime, 4, 3)
    };

    public int CoreCount => Math.Clamp(Environment.ProcessorCount, 1, 62);
    public long AllCoresMask => (1L << CoreCount) - 1L;

    public long NormalizeMask(long mask)
    {
        long valid = mask & AllCoresMask;
        return valid == 0 ? AllCoresMask : valid;
    }

    public long PresetMask(string preset)
    {
        int n = CoreCount;
        return preset switch
        {
            "all" => AllCoresMask,
            "nocore0" => n > 1 ? AllCoresMask & ~1L : AllCoresMask,
            "even" => BuildStrideMask(n, start: 0, step: 2),
            "odd" => n > 1 ? BuildStrideMask(n, start: 1, step: 2) : AllCoresMask,
            "firsthalf" => (1L << Math.Max(1, n / 2)) - 1L,
            "lasthalf" => AllCoresMask & ~((1L << Math.Max(1, n / 2)) - 1L),
            _ => AllCoresMask
        };
    }

    private static long BuildStrideMask(int coreCount, int start, int step)
    {
        long mask = 0;
        for (int i = start; i < coreCount; i += step)
            mask |= (1L << i);
        return mask == 0 ? 1L : mask;
    }

    public string FormatMaskSummary(long mask)
    {
        long m = NormalizeMask(mask);
        int selected = 0;
        for (int i = 0; i < CoreCount; i++)
            if ((m & (1L << i)) != 0) selected++;
        if (m == AllCoresMask) return $"All ({selected}/{CoreCount}) · 0x{m:X}";
        return $"{selected}/{CoreCount} cores · 0x{m:X}";
    }

    public static ProcessPriorityClass ParsePriority(string key)
    {
        var opt = PriorityOptions.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrEmpty(opt.Key) ? ProcessPriorityClass.High : opt.Class;
    }

    public static (int cpuPrio, int ioPrio) GetRegistryPriorityValues(string key)
    {
        var opt = PriorityOptions.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrEmpty(opt.Key) ? (3, 3) : (opt.RegCpuPriority, opt.RegIoPriority);
    }

    public static bool IsFiveMProcess(string processName, out string role, out bool isMainGame)
    {
        role = "";
        isMainGame = false;
        if (!processName.StartsWith("FiveM", StringComparison.OrdinalIgnoreCase))
            return false;

        if (processName.Contains("GTAProcess", StringComparison.OrdinalIgnoreCase))
        {
            role = "Main Game";
            isMainGame = true;
            return true;
        }
        if (processName.Equals("FiveM", StringComparison.OrdinalIgnoreCase))
        {
            role = "Launcher";
            isMainGame = false;
            return true;
        }
        if (processName.Contains("ChromeBrowser", StringComparison.OrdinalIgnoreCase))
        {
            role = "Browser / NUI";
            return true;
        }
        if (processName.Contains("ROS", StringComparison.OrdinalIgnoreCase))
        {
            role = "Rockstar Service";
            return true;
        }
        role = "SubProcess";
        return true;
    }

    public List<FiveMProcessInfo> ScanProcesses()
    {
        var list = new List<FiveMProcessInfo>();
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (!IsFiveMProcess(proc.ProcessName, out string role, out bool isMain))
                    continue;

                string prio = "—";
                long mask = AllCoresMask;
                try { prio = proc.PriorityClass.ToString(); } catch { }
                try { mask = proc.ProcessorAffinity.ToInt64(); } catch { }

                list.Add(new FiveMProcessInfo
                {
                    Pid = proc.Id,
                    ProcessName = proc.ProcessName,
                    Role = role,
                    IsMainGame = isMain,
                    MemoryMb = Math.Round(proc.WorkingSet64 / 1048576.0, 0),
                    PriorityText = prio,
                    AffinityMask = mask,
                    AffinityText = FormatMaskSummary(mask)
                });
            }
            catch { }
            finally { proc.Dispose(); }
        }
        return list.OrderByDescending(p => p.IsMainGame).ThenByDescending(p => p.MemoryMb).ToList();
    }

    public (int applied, int failed, List<string> messages) ApplyLive(string priorityKey, long affinityMask, bool includeSubProcesses)
    {
        var msgs = new List<string>();
        int applied = 0, failed = 0;
        var procs = ScanProcesses();
        var targets = includeSubProcesses
            ? procs
            : procs.Where(p => p.IsMainGame || p.Role == "Launcher").ToList();

        if (targets.Count == 0)
        {
            msgs.Add(AppSettingsService.T(
                "ไม่พบโปรเซส FiveM ที่กำลังทำงานอยู่ (เปิดเกมก่อนหรือกด Save Registry เพื่อใช้ทุกครั้ง)",
                "No running FiveM process found (launch FiveM or use Save Registry for persistent priority)"));
            return (0, 0, msgs);
        }

        var prioClass = ParsePriority(priorityKey);
        long mask = NormalizeMask(affinityMask);

        foreach (var t in targets)
        {
            try
            {
                using var proc = Process.GetProcessById(t.Pid);
                proc.PriorityClass = prioClass;
                proc.ProcessorAffinity = (IntPtr)mask;
                applied++;
                msgs.Add($"FiveM [{t.ProcessName}] PID {t.Pid} -> Priority={prioClass}, Affinity=0x{mask:X}");
            }
            catch (Exception ex)
            {
                failed++;
                msgs.Add($"FiveM [{t.ProcessName}] PID {t.Pid} failed: {ex.Message}");
            }
        }
        return (applied, failed, msgs);
    }

    public string? ReadPersistentPriority()
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            using var key = root.OpenSubKey($@"{IfeoRoot}\FiveM_GTAProcess.exe\PerfOptions", false);
            if (key?.GetValue("CpuPriorityClass") is int v)
            {
                var opt = PriorityOptions.FirstOrDefault(p => p.RegCpuPriority == v);
                return string.IsNullOrEmpty(opt.Key) ? $"Custom ({v})" : opt.Key;
            }
        }
        catch { }
        return null;
    }

    public (bool ok, string msg) SavePersistentRegistry(string priorityKey)
    {
        var (cpuPrio, ioPrio) = GetRegistryPriorityValues(priorityKey);
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            int written = 0;
            foreach (var exe in PersistentGameExes)
            {
                using var perfKey = root.CreateSubKey($@"{IfeoRoot}\{exe}\PerfOptions", true);
                if (perfKey == null) continue;
                perfKey.SetValue("CpuPriorityClass", cpuPrio, RegistryValueKind.DWord);
                perfKey.SetValue("IoPriority", ioPrio, RegistryValueKind.DWord);
                written++;
            }
            return (true, AppSettingsService.T(
                $"บันทึก IFEO Priority={priorityKey} (IO={ioPrio}) ให้ FiveM {written} ไฟล์แล้ว (มีผลถาวรทุกครั้งที่เปิดเกม)",
                $"Saved persistent IFEO Priority={priorityKey} (IO={ioPrio}) for {written} FiveM executables"));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
        {
            return (false, AppSettingsService.T(
                "ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่อบันทึกค่า Registry ถาวร",
                "Please run KingPaswel as Administrator to save persistent registry priority"));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public (bool ok, string msg) ClearPersistentRegistry()
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            int removed = 0;
            foreach (var exe in PersistentGameExes)
            {
                using var perfKey = root.OpenSubKey($@"{IfeoRoot}\{exe}\PerfOptions", true);
                if (perfKey == null) continue;
                perfKey.DeleteValue("CpuPriorityClass", false);
                perfKey.DeleteValue("IoPriority", false);
                removed++;
            }
            return (true, AppSettingsService.T(
                $"คืนค่า Priority เริ่มต้นให้ FiveM แล้ว ({removed} รายการ)",
                $"Cleared persistent FiveM priority ({removed} entries restored to default)"));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
        {
            return (false, AppSettingsService.T(
                "ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่อล้างค่า Registry ถาวร",
                "Please run KingPaswel as Administrator to clear persistent registry priority"));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
