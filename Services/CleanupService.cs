using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using KingPaswel.Models;

namespace KingPaswel.Services;

public class CleanupService
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);

    [DllImport("psapi.dll")]
    private static extern int EmptyWorkingSet(IntPtr hwProc);

    private const uint SHERB_NOCONFIRMATION = 0x00000001;
    private const uint SHERB_NOPROGRESSUI = 0x00000002;
    private const uint SHERB_NOSOUND = 0x00000004;

    public List<CleanupItem> CreateItems()
    {
        return new List<CleanupItem>
        {
            new() { Id = "temp", Title = "ไฟล์ชั่วคราว (Temp)", Description = "ไฟล์ชั่วคราวของ Windows และทุกโปรแกรม · ไฟล์ที่กำลังใช้อยู่จะข้ามไป", IsEnabled = true },
            new() { Id = "crash", Title = "ไฟล์แครช (Crash dumps)", Description = "ไฟล์ที่ Windows และโปรแกรมสร้างไว้ตอนแครช / จอฟ้า", IsEnabled = true },
            new() { Id = "logs", Title = "Log ของ Windows", Description = "บันทึกการติดตั้งอัปเดตและการซ่อมระบบ", IsEnabled = true },
            new() { Id = "thumb", Title = "แคชรูปตัวอย่าง (Thumbnail)", Description = "Windows สร้างใหม่ให้เองตอนเปิดโฟลเดอร์", IsEnabled = true },
            new() { Id = "recycle", Title = "ถังขยะ (Recycle Bin)", Description = "ไฟล์ที่ลบไว้ในถังขยะทุกไดรฟ์", IsEnabled = true },
            new() { Id = "shader", Title = "แคช Shader ของเกม", Description = "ล้างเมื่อเกมกระตุกแปลก ๆ หลังอัปเดตไดรเวอร์ · หลังล้าง เปิดเกมครั้งแรกอาจกระตุกช่วงแรก", IsEnabled = false },
            new() { Id = "browser", Title = "แคชเบราว์เซอร์", Description = "Chrome / Edge / Brave / Thorium / Firefox / LibreWolf · ไม่ลบรหัสผ่านและประวัติ · ปิดเบราว์เซอร์ก่อนล้าง", IsEnabled = false },
        };
    }

    private IEnumerable<string> GetPathsForItem(string id)
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        return id switch
        {
            "temp" => new[] { Path.GetTempPath(), Path.Combine(win, "Temp") },
            "crash" => new[] { Path.Combine(local, "CrashDumps"), Path.Combine(win, "Minidump") },
            "logs" => new[] { Path.Combine(win, "Logs") },
            "thumb" => new[] { Path.Combine(local, "Microsoft", "Windows", "Explorer") },
            "shader" => new[]
            {
                Path.Combine(local, "D3DSCache"),
                Path.Combine(local, "NVIDIA", "DXCache"),
                Path.Combine(local, "NVIDIA", "GLCache"),
                Path.Combine(local, "AMD", "DxCache"),
                Path.Combine(local, "AMD", "GLCache"),
                Path.Combine(local, "AMD", "OglCache"),
                Path.Combine(local, "AMD", "VkCache"),
                Path.Combine(local, "AMD", "Dx9Cache")
            },
            "browser" => GetBrowserCacheDirs(local, appData),
            _ => Array.Empty<string>()
        };
    }

    private static IEnumerable<string> GetBrowserCacheDirs(string local, string appData)
    {
        var dirs = new List<string>
        {
            Path.Combine(local, "Google", "Chrome", "User Data", "Default", "Cache"),
            Path.Combine(local, "Google", "Chrome", "User Data", "Default", "Code Cache"),
            Path.Combine(local, "Microsoft", "Edge", "User Data", "Default", "Cache"),
            Path.Combine(local, "Microsoft", "Edge", "User Data", "Default", "Code Cache"),
            Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data", "Default", "Cache"),
            Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data", "Default", "Code Cache"),
            Path.Combine(local, "Thorium", "User Data", "Default", "Cache"),
        };

        foreach (var ff in new[] { Path.Combine(local, "Mozilla", "Firefox", "Profiles"), Path.Combine(local, "LibreWolf", "Profiles") })
        {
            if (Directory.Exists(ff))
            {
                try
                {
                    foreach (var prof in Directory.GetDirectories(ff))
                        dirs.Add(Path.Combine(prof, "cache2"));
                }
                catch { }
            }
        }
        return dirs;
    }

    public async Task ScanAllAsync(IEnumerable<CleanupItem> items)
    {
        await Task.Run(() =>
        {
            foreach (var item in items)
            {
                long size = 0;
                if (item.Id == "recycle")
                {
                    var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
                    if (SHQueryRecycleBin(null, ref info) == 0)
                        size = info.i64Size;
                }
                else if (item.Id == "thumb")
                {
                    var dir = GetPathsForItem("thumb").FirstOrDefault();
                    if (dir != null && Directory.Exists(dir))
                    {
                        try
                        {
                            foreach (var f in Directory.EnumerateFiles(dir, "thumbcache_*.db"))
                                try { size += new FileInfo(f).Length; } catch { }
                        }
                        catch { }
                    }
                }
                else
                {
                    foreach (var p in GetPathsForItem(item.Id))
                        size += ComputeDirSize(p);
                }
                item.SizeBytes = size;
            }
        });
    }

    public async Task<long> CleanSelectedAsync(IEnumerable<CleanupItem> items)
    {
        return await Task.Run(() =>
        {
            long freed = 0;
            foreach (var item in items.Where(i => i.IsEnabled))
            {
                if (item.Id == "recycle")
                {
                    long before = item.SizeBytes;
                    try { SHEmptyRecycleBin(IntPtr.Zero, null, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND); } catch { }
                    freed += before;
                    item.SizeBytes = 0;
                }
                else if (item.Id == "thumb")
                {
                    var dir = GetPathsForItem("thumb").FirstOrDefault();
                    if (dir != null && Directory.Exists(dir))
                    {
                        foreach (var f in Directory.EnumerateFiles(dir, "thumbcache_*.db"))
                            freed += TryDeleteFile(f);
                    }
                }
                else
                {
                    foreach (var p in GetPathsForItem(item.Id))
                        freed += CleanDirectory(p);
                }
            }
            return freed;
        });
    }

    public (long freedMb, int trimmed) ReduceMemory()
    {
        long before = GC.GetTotalMemory(false);
        var memBefore = GetAvailMb();
        int trimmed = 0;

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id > 4 && EmptyWorkingSet(proc.Handle) != 0)
                    trimmed++;
            }
            catch { }
            finally { proc.Dispose(); }
        }

        GC.Collect();
        var memAfter = GetAvailMb();
        return (Math.Max(0, memAfter - memBefore), trimmed);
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

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    private static long GetAvailMb()
    {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        GlobalMemoryStatusEx(ref m);
        return (long)(m.ullAvailPhys / 1048576);
    }

    private static long ComputeDirSize(string path)
    {
        if (!Directory.Exists(path)) return 0;
        long total = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                try { total += new FileInfo(f).Length; } catch { }
            }
        }
        catch { }
        return total;
    }

    private static long CleanDirectory(string path)
    {
        if (!Directory.Exists(path)) return 0;
        long freed = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                freed += TryDeleteFile(f);
            foreach (var d in Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories).OrderByDescending(s => s.Length))
            {
                try { Directory.Delete(d, false); } catch { }
            }
        }
        catch { }
        return freed;
    }

    private static long TryDeleteFile(string file)
    {
        try
        {
            long len = new FileInfo(file).Length;
            File.Delete(file);
            return len;
        }
        catch { return 0; }
    }
}
