using System.Diagnostics;
using System.IO;
using KingPaswel.Models;
using Microsoft.VisualBasic.FileIO;

namespace KingPaswel.Services;

public class DriveSummaryInfo
{
    public string Root { get; set; } = "C:\\";
    public string Label { get; set; } = "System";
    public long TotalBytes { get; set; }
    public long FreeBytes { get; set; }
    public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);
    public int UsedPercent => TotalBytes > 0 ? (int)Math.Clamp(Math.Round((double)UsedBytes / TotalBytes * 100.0), 0, 100) : 0;
    public string DisplayName => $"{Root.TrimEnd('\\')} ({CleanupItem.FormatBytes(FreeBytes)} free / {CleanupItem.FormatBytes(TotalBytes)})";
    public override string ToString() => DisplayName;
}

public class DiskEntryItem
{
    public string Name { get; set; } = "";
    public string FullPath { get; set; } = "";
    public long SizeBytes { get; set; }
    public bool IsDirectory { get; set; }
    public double SharePercent { get; set; } // 0-100 relative to max item in list
    public bool IsProtected { get; set; }

    public string KindBadge => IsDirectory ? "FOLDER" : "FILE";
    public string SizeText => CleanupItem.FormatBytes(SizeBytes);
    public string ParentHint => IsDirectory ? FullPath : (Path.GetDirectoryName(FullPath) ?? FullPath);
    public bool CanDelete => !IsProtected;
}

public class DiskScanResult
{
    public string DriveRoot { get; set; } = "C:\\";
    public long TotalBytes { get; set; }
    public long FreeBytes { get; set; }
    public int ScannedFiles { get; set; }
    public int SkippedDirs { get; set; }
    public List<DiskEntryItem> TopFolders { get; set; } = new();
    public List<DiskEntryItem> TopFiles { get; set; } = new();
    public TimeSpan Elapsed { get; set; }
}

/// <summary>
/// Fast, safe, cancellable Disk Space Analyzer that identifies large folders and files
/// on drive C: (or any fixed drive), opens them in Explorer, and safely deletes to Recycle Bin.
/// </summary>
public sealed class DiskSpaceAnalyzerService
{
    private const long MinLargeFileBytes = 50L * 1024 * 1024; // 50 MB

    public List<DriveSummaryInfo> GetFixedDrives()
    {
        var list = new List<DriveSummaryInfo>();
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                list.Add(new DriveSummaryInfo
                {
                    Root = d.Name,
                    Label = string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Local Disk" : d.VolumeLabel,
                    TotalBytes = d.TotalSize,
                    FreeBytes = d.AvailableFreeSpace
                });
            }
        }
        catch { }
        return list;
    }

    public Task<DiskScanResult> ScanDriveAsync(string driveRoot, IProgress<string>? progress, CancellationToken ct)
    {
        return Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            var res = new DiskScanResult { DriveRoot = driveRoot };
            try
            {
                var di = new DriveInfo(driveRoot);
                if (di.IsReady)
                {
                    res.TotalBytes = di.TotalSize;
                    res.FreeBytes = di.AvailableFreeSpace;
                }
            }
            catch { }

            var folderSizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var largeFiles = new List<(string path, string name, long size)>();
            int scannedFiles = 0;
            int skippedDirs = 0;

            // Enumerate top-level entries on the drive and roll up sizes into key display buckets
            string[] topDirs;
            try
            {
                topDirs = Directory.GetDirectories(driveRoot);
            }
            catch
            {
                topDirs = Array.Empty<string>();
            }

            // Root-level large files
            try
            {
                foreach (var f in Directory.GetFiles(driveRoot))
                {
                    if (ct.IsCancellationRequested) break;
                    try
                    {
                        var fi = new FileInfo(f);
                        scannedFiles++;
                        if (fi.Length >= MinLargeFileBytes)
                            largeFiles.Add((fi.FullName, fi.Name, fi.Length));
                    }
                    catch { }
                }
            }
            catch { }

            foreach (var top in topDirs)
            {
                if (ct.IsCancellationRequested) break;
                string topName = Path.GetFileName(top);
                progress?.Report($"กำลังสแกน {topName}...");

                long totalForTop = 0;
                // Sub-bucket 1 level inside Users\<name>, Windows, ProgramData, AppData for actionable visibility
                bool expandChildren = topName.Equals("Users", StringComparison.OrdinalIgnoreCase) ||
                                      topName.Equals("ProgramData", StringComparison.OrdinalIgnoreCase);

                var stack = new Stack<(string dir, string bucket)>();
                stack.Push((top, top));

                while (stack.Count > 0)
                {
                    if (ct.IsCancellationRequested) break;
                    var (cur, bucket) = stack.Pop();

                    try
                    {
                        var attr = File.GetAttributes(cur);
                        if ((attr & FileAttributes.ReparsePoint) != 0)
                        {
                            skippedDirs++;
                            continue;
                        }
                    }
                    catch
                    {
                        skippedDirs++;
                        continue;
                    }

                    try
                    {
                        foreach (var file in Directory.EnumerateFiles(cur))
                        {
                            try
                            {
                                var fi = new FileInfo(file);
                                long len = fi.Length;
                                totalForTop += len;
                                scannedFiles++;
                                folderSizes[bucket] = folderSizes.TryGetValue(bucket, out var prev) ? prev + len : len;
                                if (len >= MinLargeFileBytes)
                                    largeFiles.Add((fi.FullName, fi.Name, len));
                            }
                            catch { }
                        }
                    }
                    catch { skippedDirs++; }

                    try
                    {
                        foreach (var sub in Directory.EnumerateDirectories(cur))
                        {
                            if (expandChildren && cur.Equals(top, StringComparison.OrdinalIgnoreCase))
                            {
                                stack.Push((sub, sub));
                            }
                            else if (cur.StartsWith(Path.Combine(driveRoot, "Users"), StringComparison.OrdinalIgnoreCase) &&
                                     Path.GetDirectoryName(cur)?.Equals(Path.Combine(driveRoot, "Users"), StringComparison.OrdinalIgnoreCase) == true)
                            {
                                // Inside Users\<username>, split Downloads / Desktop / Videos / AppData / Documents etc.
                                stack.Push((sub, sub));
                            }
                            else
                            {
                                stack.Push((sub, bucket));
                            }
                        }
                    }
                    catch { skippedDirs++; }

                    if (scannedFiles % 4000 == 0)
                        progress?.Report($"สแกนแล้ว {scannedFiles:N0} ไฟล์ · กำลังตรวจ {topName}...");
                }
            }

            res.ScannedFiles = scannedFiles;
            res.SkippedDirs = skippedDirs;

            var topFlds = folderSizes
                .Where(kv => kv.Value > 0)
                .OrderByDescending(kv => kv.Value)
                .Take(20)
                .ToList();
            long maxFld = topFlds.Count > 0 ? topFlds[0].Value : 1;
            res.TopFolders = topFlds.Select(kv => new DiskEntryItem
            {
                Name = FormatFolderLabel(driveRoot, kv.Key),
                FullPath = kv.Key,
                SizeBytes = kv.Value,
                IsDirectory = true,
                SharePercent = Math.Clamp((double)kv.Value / maxFld * 100.0, 2, 100),
                IsProtected = IsProtectedPath(kv.Key, true)
            }).ToList();

            var topFl = largeFiles
                .OrderByDescending(f => f.size)
                .Take(25)
                .ToList();
            long maxFl = topFl.Count > 0 ? topFl[0].size : 1;
            res.TopFiles = topFl.Select(f => new DiskEntryItem
            {
                Name = f.name,
                FullPath = f.path,
                SizeBytes = f.size,
                IsDirectory = false,
                SharePercent = Math.Clamp((double)f.size / maxFl * 100.0, 2, 100),
                IsProtected = IsProtectedPath(f.path, false)
            }).ToList();

            sw.Stop();
            res.Elapsed = sw.Elapsed;
            return res;
        }, ct);
    }

    private static string FormatFolderLabel(string root, string fullPath)
    {
        if (fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            string rel = fullPath[root.Length..].TrimStart('\\');
            return string.IsNullOrEmpty(rel) ? fullPath : rel;
        }
        return fullPath;
    }

    public static bool IsProtectedPath(string path, bool isDirectory)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        string norm = path.TrimEnd('\\').ToLowerInvariant();
        string name = Path.GetFileName(norm);

        // Critical Windows system files
        if (!isDirectory)
        {
            return name is "pagefile.sys" or "hiberfil.sys" or "swapfile.sys" or "bootmgr" or "ntldr"
                || norm.StartsWith(@"c:\windows\system32\")
                || norm.StartsWith(@"c:\windows\syswow64\");
        }

        // Critical root/system directories
        string[] blocked =
        {
            "c:", @"c:\windows", @"c:\windows\system32", @"c:\windows\syswow64",
            @"c:\program files", @"c:\program files (x86)", @"c:\users",
            @"c:\programdata", @"c:\system volume information", @"c:\$recycle.bin", @"c:\recovery"
        };
        if (blocked.Contains(norm)) return true;

        // Protect user profile root (allow deleting subfolders like Downloads inside carefully? No, block root profile)
        string? parent = Path.GetDirectoryName(norm)?.TrimEnd('\\');
        if (parent == @"c:\users") return true;

        return false;
    }

    public static void OpenInExplorer(DiskEntryItem item)
    {
        try
        {
            if (item.IsDirectory && Directory.Exists(item.FullPath))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{item.FullPath}\"") { UseShellExecute = true });
            else if (!item.IsDirectory && File.Exists(item.FullPath))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{item.FullPath}\"") { UseShellExecute = true });
        }
        catch { }
    }

    public static (bool ok, string msg) DeleteToRecycleBin(DiskEntryItem item)
    {
        if (item.IsProtected)
            return (false, $"ไม่สามารถลบรายการสำคัญของระบบได้: {item.Name}");

        try
        {
            if (item.IsDirectory)
            {
                if (!Directory.Exists(item.FullPath)) return (false, "ไม่พบโฟลเดอร์นี้แล้ว");
                FileSystem.DeleteDirectory(item.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                return (true, $"ย้ายโฟลเดอร์ '{item.Name}' ({item.SizeText}) ลงถังขยะแล้ว");
            }
            else
            {
                if (!File.Exists(item.FullPath)) return (false, "ไม่พบไฟล์นี้แล้ว");
                FileSystem.DeleteFile(item.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                return (true, $"ย้ายไฟล์ '{item.Name}' ({item.SizeText}) ลงถังขยะแล้ว");
            }
        }
        catch (Exception ex)
        {
            return (false, $"ลบไม่สำเร็จ (อาจกำลังใช้งานหรือต้องสิทธิ์ Admin): {ex.Message}");
        }
    }
}
