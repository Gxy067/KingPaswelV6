using System.Diagnostics;
using System.Runtime.InteropServices;

namespace KingPaswel.Services;

public class MemoryPerfSnapshot
{
    public long PhysicalAvailableMb { get; set; }
    public long SystemCacheMb { get; set; }
    public long PhysicalTotalMb { get; set; }
}

/// <summary>
/// ISLC-style Standby Memory List cleaner using native Windows NtSetSystemInformation
/// (SystemMemoryListInformation = 80, MemoryPurgeStandbyList = 4).
/// Safely enables SeProfileSingleProcessPrivilege when running as Administrator.
/// </summary>
public sealed class StandbyMemoryService
{
    private const int SystemMemoryListInformation = 80;
    private const int MemoryPurgeLowPriorityStandbyList = 5;
    private const int MemoryPurgeStandbyList = 4;

    private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
    private const uint TOKEN_QUERY = 0x0008;
    private const uint SE_PRIVILEGE_ENABLED = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID { public uint LowPart; public int HighPart; }

    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public LUID Luid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PERFORMANCE_INFORMATION
    {
        public uint cb;
        public UIntPtr CommitTotal;
        public UIntPtr CommitLimit;
        public UIntPtr CommitPeak;
        public UIntPtr PhysicalTotal;
        public UIntPtr PhysicalAvailable;
        public UIntPtr SystemCache;
        public UIntPtr KernelTotal;
        public UIntPtr KernelPaged;
        public UIntPtr KernelNonpaged;
        public UIntPtr PageSize;
        public uint HandleCount;
        public uint ProcessCount;
        public uint ThreadCount;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtSetSystemInformation(int SystemInformationClass, IntPtr SystemInfo, int SystemInfoLength);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string? lpSystemName, string lpName, out LUID lpLuid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(IntPtr TokenHandle, bool DisableAllPrivileges,
        ref TOKEN_PRIVILEGES NewState, uint BufferLength, IntPtr PreviousState, IntPtr ReturnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION pPerformanceInformation, uint cb);

    public DateTime LastPurgeTime { get; private set; } = DateTime.MinValue;
    public long TotalPurgedMb { get; private set; }

    public MemoryPerfSnapshot QueryMemory()
    {
        var snap = new MemoryPerfSnapshot();
        try
        {
            var pi = new PERFORMANCE_INFORMATION { cb = (uint)Marshal.SizeOf<PERFORMANCE_INFORMATION>() };
            if (GetPerformanceInfo(out pi, pi.cb))
            {
                double pageBytes = pi.PageSize.ToUInt64();
                snap.PhysicalTotalMb = (long)(pi.PhysicalTotal.ToUInt64() * pageBytes / 1048576.0);
                snap.PhysicalAvailableMb = (long)(pi.PhysicalAvailable.ToUInt64() * pageBytes / 1048576.0);
                snap.SystemCacheMb = (long)(pi.SystemCache.ToUInt64() * pageBytes / 1048576.0);
            }
        }
        catch { }
        return snap;
    }

    public (bool ok, long freedMb, string msg) PurgeStandbyList(bool lowPriorityOnly = false)
    {
        var before = QueryMemory();
        if (!TweakEngine.IsAdministrator())
        {
            return (false, 0, AppSettingsService.T(
                "ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่อล้าง Standby Memory List",
                "Run as Administrator is required to purge Windows Standby Memory List"));
        }

        if (!EnablePrivilege("SeProfileSingleProcessPrivilege"))
        {
            return (false, 0, AppSettingsService.T(
                "ไม่สามารถเปิดสิทธิ์ SeProfileSingleProcessPrivilege ได้",
                "Failed to acquire SeProfileSingleProcessPrivilege"));
        }

        int command = lowPriorityOnly ? MemoryPurgeLowPriorityStandbyList : MemoryPurgeStandbyList;
        IntPtr ptr = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            Marshal.WriteInt32(ptr, command);
            int status = NtSetSystemInformation(SystemMemoryListInformation, ptr, sizeof(int));
            if (status != 0)
                return (false, 0, $"NtSetSystemInformation status=0x{status:X}");

            var after = QueryMemory();
            long freed = Math.Max(0, after.PhysicalAvailableMb - before.PhysicalAvailableMb);
            LastPurgeTime = DateTime.Now;
            TotalPurgedMb += freed;
            return (true, freed, AppSettingsService.T(
                $"ล้าง Standby List สำเร็จ (คืน RAM ว่าง +{freed:N0} MB · Cache {after.SystemCacheMb:N0} MB)",
                $"Purged Standby List (+{freed:N0} MB free · Cache {after.SystemCacheMb:N0} MB)"));
        }
        catch (Exception ex)
        {
            return (false, 0, ex.Message);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private static bool EnablePrivilege(string privilegeName)
    {
        IntPtr token = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out token))
                return false;
            if (!LookupPrivilegeValue(null, privilegeName, out var luid))
                return false;

            var tp = new TOKEN_PRIVILEGES
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = SE_PRIVILEGE_ENABLED
            };
            return AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastWin32Error() == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (token != IntPtr.Zero) CloseHandle(token);
        }
    }
}
