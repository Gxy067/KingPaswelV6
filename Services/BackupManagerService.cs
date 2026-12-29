using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace KingPaswel.Services;

public class BackupRecordItem
{
    public string Key { get; set; } = "";
    public string Hive { get; set; } = "";
    public string SubKey { get; set; } = "";
    public string ValueName { get; set; } = "";
    public bool Existed { get; set; }
    public string Kind { get; set; } = "";
    public string ValueString { get; set; } = "";

    public string ShortKey => string.IsNullOrEmpty(SubKey)
        ? Hive
        : (SubKey.Length > 48 ? "..." + SubKey[^45..] : SubKey);

    public string OriginalSummary => Existed
        ? $"{(string.IsNullOrEmpty(Kind) ? "Value" : Kind)} = {(string.IsNullOrEmpty(ValueString) ? "(empty)" : ValueString)}"
        : "(ไม่มีค่านี้เดิม — กู้คืนจะลบออก)";
}

public class BackupSnapshotFile
{
    public string FilePath { get; set; } = "";
    public string FileName { get; set; } = "";
    public long SizeBytes { get; set; }
    public int EntryCount { get; set; }
    public DateTime ModifiedAt { get; set; }

    public string MetaText => $"{EntryCount} รายการ · {FormatSize(SizeBytes)} · {ModifiedAt:dd/MM/yyyy HH:mm}";

    private static string FormatSize(long bytes) =>
        bytes < 1024 ? $"{bytes} B" :
        bytes < 1024 * 1024 ? $"{bytes / 1024.0:0.0} KB" :
        $"{bytes / (1024.0 * 1024.0):0.00} MB";
}

public class SystemRestorePointItem
{
    public uint SequenceNumber { get; set; }
    public string Description { get; set; } = "";
    public string RestorePointType { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public bool HasCreatedAt { get; set; }

    public string SeqBadge => $"#{SequenceNumber}";
    public string MetaText =>
        $"{(HasCreatedAt ? CreatedAt.ToString("dd/MM/yyyy HH:mm") : "ไม่ระบุเวลา")} · {RestorePointType}";
}

public class ShadowStorageInfo
{
    public bool Available { get; set; }
    public string UsedText { get; set; } = "—";
    public string AllocatedText { get; set; } = "—";
    public string MaxText { get; set; } = "—";
    public string Summary => Available
        ? $"พื้นที่ Restore Points (C:): ใช้อยู่ {UsedText} · จองไว้ {AllocatedText} · สูงสุด {MaxText}"
        : "ไม่พบข้อมูล Shadow Storage (ต้องเปิดแบบ Run as Administrator เพื่อดูขนาด)";
}

/// <summary>
/// Manages KingPaswel backup.json records, saved backup snapshots, and Windows System Restore Points.
/// </summary>
public sealed class BackupManagerService
{
    [DllImport("srclient.dll", SetLastError = true)]
    private static extern int SRRemoveRestorePoint(uint dwRPNum);

    public string DataDir { get; }
    public string BackupJsonPath { get; }
    public string SnapshotsDir { get; }

    public BackupManagerService()
    {
        DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KingPaswel");
        Directory.CreateDirectory(DataDir);
        BackupJsonPath = Path.Combine(DataDir, "backup.json");
        SnapshotsDir = Path.Combine(DataDir, "backups");
        Directory.CreateDirectory(SnapshotsDir);
    }

    public List<BackupRecordItem> LoadBackupEntries()
    {
        var list = new List<BackupRecordItem>();
        try
        {
            if (!File.Exists(BackupJsonPath)) return list;
            string json = File.ReadAllText(BackupJsonPath);
            var dict = JsonSerializer.Deserialize<Dictionary<string, BackupEntry>>(json);
            if (dict == null) return list;

            foreach (var kv in dict.OrderBy(k => k.Key))
            {
                var e = kv.Value;
                list.Add(new BackupRecordItem
                {
                    Key = kv.Key,
                    Hive = e.Hive,
                    SubKey = e.SubKey,
                    ValueName = e.ValueName,
                    Existed = e.Existed,
                    Kind = e.Kind ?? "",
                    ValueString = e.ValueString ?? ""
                });
            }
        }
        catch { }
        return list;
    }

    public (int count, long bytes, DateTime? modified) GetBackupJsonMeta()
    {
        try
        {
            if (!File.Exists(BackupJsonPath)) return (0, 0, null);
            var fi = new FileInfo(BackupJsonPath);
            var list = LoadBackupEntries();
            return (list.Count, fi.Length, fi.LastWriteTime);
        }
        catch
        {
            return (0, 0, null);
        }
    }

    public (bool ok, string msg) RestoreEntry(BackupRecordItem item)
    {
        try
        {
            if (!Enum.TryParse<RegistryHive>(item.Hive, true, out var hive))
                return (false, $"ไม่รู้จัก Hive: {item.Hive}");

            var view = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default;
            using var root = RegistryKey.OpenBaseKey(hive, view);
            if (item.Existed && !string.IsNullOrEmpty(item.ValueString) && Enum.TryParse<RegistryValueKind>(item.Kind, out var vk))
            {
                using var key = root.CreateSubKey(item.SubKey, true);
                if (key == null) return (false, "เปิด Registry key ไม่ได้");
                object parsed = vk switch
                {
                    RegistryValueKind.DWord => int.Parse(item.ValueString),
                    RegistryValueKind.QWord => long.Parse(item.ValueString),
                    RegistryValueKind.Binary => Convert.FromBase64String(item.ValueString),
                    RegistryValueKind.MultiString => JsonSerializer.Deserialize<string[]>(item.ValueString) ?? Array.Empty<string>(),
                    _ => item.ValueString
                };
                key.SetValue(item.ValueName, parsed, vk);
            }
            else
            {
                using var key = root.OpenSubKey(item.SubKey, true);
                key?.DeleteValue(item.ValueName, false);
            }
            return (true, $"กู้คืน {item.ValueName} สำเร็จ");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
        {
            return (false, $"ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่อกู้คืน {item.Hive}\\{item.ValueName}");
        }
        catch (Exception ex)
        {
            return (false, $"กู้คืน {item.ValueName} ล้มเหลว: {ex.Message}");
        }
    }

    public (int ok, int fail, string msg) RestoreAllEntries()
    {
        var items = LoadBackupEntries();
        if (items.Count == 0) return (0, 0, "ไม่มีรายการใน backup.json");
        int ok = 0, fail = 0;
        foreach (var it in items)
        {
            var (success, _) = RestoreEntry(it);
            if (success) ok++; else fail++;
        }
        return (ok, fail, $"กู้คืนจาก backup.json เสร็จสิ้น: สำเร็จ {ok} · ล้มเหลว {fail}{(fail > 0 ? " (บางค่า HKLM ต้อง Admin)" : "")}");
    }

    public (bool ok, string msg) DeleteEntry(string key)
    {
        try
        {
            if (!File.Exists(BackupJsonPath)) return (false, "ไม่พบไฟล์ backup.json");
            var dict = JsonSerializer.Deserialize<Dictionary<string, BackupEntry>>(File.ReadAllText(BackupJsonPath)) ?? new();
            if (!dict.Remove(key)) return (false, "ไม่พบรายการนี้ในไฟล์สำรอง");
            File.WriteAllText(BackupJsonPath, JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true }));
            return (true, "ลบรายการสำรองออกแล้ว");
        }
        catch (Exception ex)
        {
            return (false, $"ลบไม่สำเร็จ: {ex.Message}");
        }
    }

    public List<BackupSnapshotFile> ListSnapshots()
    {
        var result = new List<BackupSnapshotFile>();
        try
        {
            Directory.CreateDirectory(SnapshotsDir);
            foreach (var path in Directory.GetFiles(SnapshotsDir, "*.json").OrderByDescending(File.GetLastWriteTime))
            {
                var fi = new FileInfo(path);
                int cnt = 0;
                try
                {
                    var d = JsonSerializer.Deserialize<Dictionary<string, BackupEntry>>(File.ReadAllText(path));
                    cnt = d?.Count ?? 0;
                }
                catch { }
                result.Add(new BackupSnapshotFile
                {
                    FilePath = path,
                    FileName = fi.Name,
                    SizeBytes = fi.Length,
                    EntryCount = cnt,
                    ModifiedAt = fi.LastWriteTime
                });
            }
        }
        catch { }
        return result;
    }

    public (bool ok, string msg) SaveSnapshotCopy()
    {
        try
        {
            if (!File.Exists(BackupJsonPath))
                return (false, "ยังไม่มีไฟล์ backup.json (ระบบจะสร้างเมื่อปรับตั้งค่า Registry ครั้งแรก)");
            Directory.CreateDirectory(SnapshotsDir);
            string name = $"backup-{DateTime.Now:yyyyMMdd-HHmmss}.json";
            string dest = Path.Combine(SnapshotsDir, name);
            File.Copy(BackupJsonPath, dest, overwrite: true);
            return (true, $"บันทึกสำเนา backup แล้ว: {name}");
        }
        catch (Exception ex)
        {
            return (false, $"สร้างสำเนาไม่สำเร็จ: {ex.Message}");
        }
    }

    public (bool ok, string msg) LoadSnapshotIntoActive(string snapshotPath)
    {
        try
        {
            if (!File.Exists(snapshotPath)) return (false, "ไม่พบไฟล์สำรองนี้");
            // Validate JSON first
            var d = JsonSerializer.Deserialize<Dictionary<string, BackupEntry>>(File.ReadAllText(snapshotPath));
            if (d == null) return (false, "ไฟล์สำรองรูปแบบไม่ถูกต้อง");
            File.Copy(snapshotPath, BackupJsonPath, overwrite: true);
            return (true, $"โหลดสำเนา {Path.GetFileName(snapshotPath)} ({d.Count} รายการ) เป็น backup.json หลักแล้ว");
        }
        catch (Exception ex)
        {
            return (false, $"โหลดสำเนาไม่สำเร็จ: {ex.Message}");
        }
    }

    public (bool ok, string msg) DeleteSnapshot(string snapshotPath)
    {
        try
        {
            if (File.Exists(snapshotPath)) File.Delete(snapshotPath);
            return (true, $"ลบไฟล์ {Path.GetFileName(snapshotPath)} แล้ว");
        }
        catch (Exception ex)
        {
            return (false, $"ลบไฟล์ไม่สำเร็จ: {ex.Message}");
        }
    }

    public async Task<(List<SystemRestorePointItem> points, ShadowStorageInfo storage, string? note)> QuerySystemRestorePointsAsync()
    {
        return await Task.Run(() =>
        {
            var points = new List<SystemRestorePointItem>();
            string? note = null;
            bool isAdmin = TweakEngine.IsAdministrator();

            try
            {
                string script = "Get-ComputerRestorePoint -ErrorAction Stop | Select-Object SequenceNumber,Description,RestorePointType,CreationTime | ConvertTo-Json -Compress";
                var (code, stdout, stderr) = RunPowerShell(script, 12000);
                if (code == 0 && !string.IsNullOrWhiteSpace(stdout))
                {
                    using var doc = JsonDocument.Parse(stdout);
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var el in doc.RootElement.EnumerateArray())
                            points.Add(ParseRestorePoint(el));
                    }
                    else if (doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        points.Add(ParseRestorePoint(doc.RootElement));
                    }
                    points = points.OrderByDescending(p => p.SequenceNumber).ToList();
                }
                else if (!isAdmin)
                {
                    note = "ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่ออ่าน/จัดการ System Restore Points ของ Windows";
                }
                else if (!string.IsNullOrWhiteSpace(stderr) && !stderr.Contains("Cannot find", StringComparison.OrdinalIgnoreCase))
                {
                    note = "ไม่พบ Restore Point หรือ System Protection ยังไม่ได้เปิดบนไดรฟ์ C:";
                }
            }
            catch (Exception ex)
            {
                note = $"อ่าน System Restore Points ไม่สำเร็จ: {ex.Message}";
            }

            var storage = QueryShadowStorage();
            return (points, storage, note);
        });
    }

    private static SystemRestorePointItem ParseRestorePoint(JsonElement el)
    {
        uint seq = 0;
        if (el.TryGetProperty("SequenceNumber", out var s))
            uint.TryParse(s.ToString(), out seq);

        string desc = el.TryGetProperty("Description", out var d) ? (d.GetString() ?? "Restore Point") : "Restore Point";
        string typeStr = "System";
        if (el.TryGetProperty("RestorePointType", out var t))
        {
            typeStr = t.ToString() switch
            {
                "0" => "Application Install",
                "1" => "Application Uninstall",
                "10" => "Device Driver",
                "12" => "Modify Settings",
                "13" => "Cancelled Op",
                _ => $"Type {t}"
            };
        }

        DateTime dt = default;
        bool hasDt = false;
        if (el.TryGetProperty("CreationTime", out var ct))
        {
            string raw = ct.GetString() ?? "";
            // WMI DMTF format: 20261229085200.123456+420
            var m = Regex.Match(raw, @"^(\d{4})(\d{2})(\d{2})(\d{2})(\d{2})(\d{2})");
            if (m.Success)
            {
                hasDt = DateTime.TryParseExact(
                    $"{m.Groups[1].Value}{m.Groups[2].Value}{m.Groups[3].Value}{m.Groups[4].Value}{m.Groups[5].Value}{m.Groups[6].Value}",
                    "yyyyMMddHHmmss", null, System.Globalization.DateTimeStyles.None, out dt);
            }
            else if (raw.StartsWith("/Date(", StringComparison.OrdinalIgnoreCase))
            {
                var dm = Regex.Match(raw, @"-?\d+");
                if (dm.Success && long.TryParse(dm.Value, out long ms))
                {
                    dt = DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;
                    hasDt = true;
                }
            }
            else if (DateTime.TryParse(raw, out var parsed))
            {
                dt = parsed;
                hasDt = true;
            }
        }

        return new SystemRestorePointItem
        {
            SequenceNumber = seq,
            Description = desc,
            RestorePointType = typeStr,
            CreatedAt = dt,
            HasCreatedAt = hasDt
        };
    }

    public static ShadowStorageInfo QueryShadowStorage()
    {
        var info = new ShadowStorageInfo();
        try
        {
            var psi = new ProcessStartInfo("vssadmin.exe", "list shadowstorage /for=C:")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return info;
            string outText = p.StandardOutput.ReadToEnd();
            p.WaitForExit(6000);
            if (p.ExitCode != 0 || string.IsNullOrWhiteSpace(outText)) return info;

            var mUsed = Regex.Match(outText, @"Used Shadow Copy Storage space:\s*(.+)", RegexOptions.IgnoreCase);
            var mAlloc = Regex.Match(outText, @"Allocated Shadow Copy Storage space:\s*(.+)", RegexOptions.IgnoreCase);
            var mMax = Regex.Match(outText, @"Maximum Shadow Copy Storage space:\s*(.+)", RegexOptions.IgnoreCase);

            if (mUsed.Success || mAlloc.Success)
            {
                info.Available = true;
                info.UsedText = mUsed.Success ? mUsed.Groups[1].Value.Trim() : "—";
                info.AllocatedText = mAlloc.Success ? mAlloc.Groups[1].Value.Trim() : "—";
                info.MaxText = mMax.Success ? mMax.Groups[1].Value.Trim() : "—";
            }
        }
        catch { }
        return info;
    }

    public Task<(bool ok, string msg)> CreateRestorePointAsync(string description = "KingPaswel Manual Backup")
    {
        return Task.Run(() =>
        {
            if (!TweakEngine.IsAdministrator())
                return (false, "ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่อสร้าง System Restore Point");
            try
            {
                string safe = description.Replace("'", " ");
                string script = $"Checkpoint-Computer -Description '{safe}' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop";
                var (code, _, stderr) = RunPowerShell(script, 45000);
                if (code == 0)
                    return (true, $"สร้าง System Restore Point '{safe}' สำเร็จ");
                return (false, string.IsNullOrWhiteSpace(stderr)
                    ? "สร้างไม่สำเร็จ (อาจติดลิมิต Windows 1 จุด/24 ชม. หรือยังไม่ได้เปิด System Protection)"
                    : $"สร้างไม่สำเร็จ: {FirstLine(stderr)}");
            }
            catch (Exception ex)
            {
                return (false, $"สร้างไม่สำเร็จ: {ex.Message}");
            }
        });
    }

    public Task<(bool ok, string msg)> DeleteRestorePointAsync(uint sequenceNumber)
    {
        return Task.Run(() =>
        {
            if (!TweakEngine.IsAdministrator())
                return (false, "ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่อลบ System Restore Point");
            try
            {
                int rc = SRRemoveRestorePoint(sequenceNumber);
                if (rc == 0)
                    return (true, $"ลบ Restore Point #{sequenceNumber} สำเร็จ (คืนพื้นที่ไดรฟ์ C: แล้ว)");
                return (false, $"ลบ #{sequenceNumber} ไม่สำเร็จ (รหัส {rc})");
            }
            catch (Exception ex)
            {
                return (false, $"ลบ #{sequenceNumber} ไม่สำเร็จ: {ex.Message}");
            }
        });
    }

    public async Task<(int deleted, int failed, string msg)> DeleteOldRestorePointsKeepLatestAsync(IReadOnlyList<SystemRestorePointItem> points)
    {
        if (!TweakEngine.IsAdministrator())
            return (0, 0, "ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่อลบ Restore Points เก่า");
        if (points.Count <= 1)
            return (0, 0, "มี Restore Point ไม่เกิน 1 จุด ไม่มีจุดเก่าให้ลบ");

        var ordered = points.OrderByDescending(p => p.SequenceNumber).Skip(1).ToList();
        int del = 0, fail = 0;
        foreach (var pt in ordered)
        {
            var (ok, _) = await DeleteRestorePointAsync(pt.SequenceNumber);
            if (ok) del++; else fail++;
        }
        return (del, fail, $"ลบ Restore Point เก่าแล้ว {del} จุด{(fail > 0 ? $" (ไม่สำเร็จ {fail} จุด)" : "")} · เก็บจุดล่าสุดไว้");
    }

    public (bool ok, string msg) OpenSystemRestoreWizard()
    {
        try
        {
            Process.Start(new ProcessStartInfo("rstrui.exe") { UseShellExecute = true });
            return (true, "เปิดหน้าต่าง System Restore (rstrui.exe) แล้ว");
        }
        catch (Exception ex)
        {
            return (false, $"เปิด System Restore ไม่สำเร็จ: {ex.Message}");
        }
    }

    public void OpenBackupFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{DataDir}\"") { UseShellExecute = true });
        }
        catch { }
    }

    private static (int code, string stdout, string stderr) RunPowerShell(string script, int timeoutMs)
    {
        var psi = new ProcessStartInfo("powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"{script}\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi);
        if (p == null) return (-1, "", "เริ่ม PowerShell ไม่ได้");
        string stdout = p.StandardOutput.ReadToEnd();
        string stderr = p.StandardError.ReadToEnd();
        p.WaitForExit(timeoutMs);
        return (p.ExitCode, stdout.Trim(), stderr.Trim());
    }

    private static string FirstLine(string s)
    {
        var line = s.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? s;
        return line.Length > 120 ? line[..120] + "..." : line;
    }
}
