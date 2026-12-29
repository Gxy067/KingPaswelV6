using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text.Json;
using KingPaswel.Models;
using Microsoft.Win32;

namespace KingPaswel.Services;

public class BackupEntry
{
    public string Hive { get; set; } = "";
    public string SubKey { get; set; } = "";
    public string ValueName { get; set; } = "";
    public bool Existed { get; set; }
    public string? Kind { get; set; }
    public string? ValueString { get; set; }
}

public class TweakEngine
{
    private readonly string _backupPath;
    private readonly SystemTelemetryService _telemetry;
    private Dictionary<string, BackupEntry> _backups = new();

    public TweakEngine(SystemTelemetryService telemetry)
    {
        _telemetry = telemetry;
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KingPaswel");
        Directory.CreateDirectory(dir);
        _backupPath = Path.Combine(dir, "backup.json");
        LoadBackups();
    }

    public static bool IsAdministrator()
    {
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(id);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    public string BackupPath => _backupPath;

    public void ReloadBackups() => LoadBackups();

    private void LoadBackups()
    {
        try
        {
            if (File.Exists(_backupPath))
            {
                var json = File.ReadAllText(_backupPath);
                _backups = JsonSerializer.Deserialize<Dictionary<string, BackupEntry>>(json) ?? new();
            }
        }
        catch { _backups = new(); }
    }

    private void SaveBackups()
    {
        try
        {
            File.WriteAllText(_backupPath, JsonSerializer.Serialize(_backups, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    private static string OpKey(RegistryOp op) => $"{op.Hive}\\{op.SubKey}::{op.ValueName}";

    private static RegistryKey OpenBase(RegistryHive hive, bool writable)
    {
        var view = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default;
        return RegistryKey.OpenBaseKey(hive, view);
    }

    public void RefreshStates(IEnumerable<TweakPageModel> pages)
    {
        foreach (var page in pages)
        {
            foreach (var sec in page.Sections)
            {
                foreach (var grp in sec.Groups)
                {
                    foreach (var item in grp.Items)
                    {
                        bool on = EvaluateItemState(item, out var detail);
                        item.IsAppliedOnMachine = on;
                        item.IsEnabled = on;
                        if (!string.IsNullOrEmpty(detail))
                            item.DetailValue = detail;
                    }
                    grp.RefreshStats();
                }
            }
        }
    }

    private bool EvaluateItemState(TweakItem item, out string detail)
    {
        detail = item.DetailLabel ?? "";
        if (item.CustomCheck != null)
        {
            try { return item.CustomCheck(); } catch { return false; }
        }

        if (item.Kind == TweakActionKind.PowerPlan)
        {
            string active = _telemetry.CurrentPowerPlanName;
            detail = $"Active plan = {active}";
            if (item.Id == "plan_low")
                return active.Contains("Low", StringComparison.OrdinalIgnoreCase);
            return active.Contains("KING", StringComparison.OrdinalIgnoreCase) &&
                   !active.Contains("Low", StringComparison.OrdinalIgnoreCase);
        }

        if (item.Kind == TweakActionKind.TimerService)
        {
            bool forced = _telemetry.IsTimerForced;
            detail = forced ? "0.50 ms (Active)" : $"{_telemetry.GetCurrentTimerMs():0.00} ms (Default)";
            return forced;
        }

        if (item.Kind == TweakActionKind.Registry && item.RegistryOps.Count > 0)
        {
            var first = item.RegistryOps[0];
            try
            {
                using var root = OpenBase(first.Hive, false);
                using var key = root.OpenSubKey(first.SubKey, false);
                var val = key?.GetValue(first.ValueName);
                string keyShort = first.SubKey.Split('\\').LastOrDefault() ?? first.SubKey;
                detail = val == null ? $"{keyShort} = (ไม่ได้ตั้งค่า)" : $"{keyShort} = {FormatRegVal(val)}";

                if (first.EnabledValue == null) return false;
                if (val == null) return false;
                return ValuesEqual(val, first.EnabledValue);
            }
            catch
            {
                detail = $"{first.SubKey.Split('\\').LastOrDefault()} = (อ่านไม่ได้)";
                return false;
            }
        }

        return false;
    }

    private static string FormatRegVal(object val)
    {
        if (val is byte[] b) return b.Length <= 8 ? BitConverter.ToString(b) : $"{b.Length} bytes";
        if (val is string[] sa) return string.Join(",", sa);
        return val.ToString() ?? "";
    }

    private static bool ValuesEqual(object actual, object expected)
    {
        if (actual is byte[] ba && expected is byte[] be) return ba.SequenceEqual(be);
        return string.Equals(actual.ToString(), expected.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private void BackupIfNeeded(RegistryOp op)
    {
        var k = OpKey(op);
        if (_backups.ContainsKey(k)) return;
        try
        {
            using var root = OpenBase(op.Hive, false);
            using var key = root.OpenSubKey(op.SubKey, false);
            var val = key?.GetValue(op.ValueName);
            if (val != null)
            {
                var kind = key!.GetValueKind(op.ValueName);
                string vs = val is byte[] bytes ? Convert.ToBase64String(bytes)
                          : val is string[] arr ? JsonSerializer.Serialize(arr)
                          : val.ToString() ?? "";
                _backups[k] = new BackupEntry
                {
                    Hive = op.Hive.ToString(),
                    SubKey = op.SubKey,
                    ValueName = op.ValueName,
                    Existed = true,
                    Kind = kind.ToString(),
                    ValueString = vs
                };
            }
            else
            {
                _backups[k] = new BackupEntry
                {
                    Hive = op.Hive.ToString(),
                    SubKey = op.SubKey,
                    ValueName = op.ValueName,
                    Existed = false
                };
            }
        }
        catch { }
    }

    public (int applied, int failed, List<string> messages) ApplyPageChanges(
        TweakPageModel page, bool createRestorePoint, Action<string, string>? onItemLog = null)
    {
        var msgs = new List<string>();
        int applied = 0, failed = 0;

        var pending = page.Sections
            .SelectMany(s => s.Groups)
            .SelectMany(g => g.Items)
            .Where(i => i.HasPendingChange)
            .ToList();

        if (pending.Count == 0)
        {
            const string empty = "ไม่มีรายการที่เปลี่ยนแปลง";
            msgs.Add(empty);
            onItemLog?.Invoke(empty, "INFO");
            return (0, 0, msgs);
        }

        if (createRestorePoint && IsAdministrator())
        {
            const string rpMsg = "กำลังสร้าง System Restore Point...";
            msgs.Add(rpMsg);
            onItemLog?.Invoke(rpMsg, "INFO");
            CreateRestorePoint($"KINGPASWEL - {page.Title}");
        }

        foreach (var item in pending)
        {
            var (ok, msg) = ApplyItem(item, item.IsEnabled);
            if (ok)
            {
                item.IsAppliedOnMachine = item.IsEnabled;
                EvaluateItemState(item, out var d);
                item.DetailValue = d;
                applied++;
                string line = $"[{page.Title}] {(item.IsEnabled ? "เปิด" : "ปิด")} {item.Title}{(item.RequireRestart ? " (ต้องรีสตาร์ต)" : "")}";
                msgs.Add(line);
                onItemLog?.Invoke(line, "OK");
            }
            else
            {
                item.IsEnabled = item.IsAppliedOnMachine;
                failed++;
                string line = $"[{page.Title}] ล้มเหลว: {item.Title} ({msg})";
                msgs.Add(line);
                onItemLog?.Invoke(line, "FAIL");
            }
        }

        foreach (var sec in page.Sections)
            foreach (var grp in sec.Groups)
                grp.RefreshStats();

        SaveBackups();
        return (applied, failed, msgs);
    }

    public (bool ok, string msg) ApplyItem(TweakItem item, bool enable)
    {
        try
        {
            if (item.CustomApply != null)
                return item.CustomApply(enable);

            if (item.Kind == TweakActionKind.TimerService)
            {
                bool ok = _telemetry.SetTimerResolution(enable);
                return (ok, ok ? (enable ? "0.50 ms" : "Default") : "NtSetTimerResolution failed");
            }

            if (item.Kind == TweakActionKind.PowerPlan)
            {
                return ApplyPowerPlan(item.Id, enable);
            }

            if (item.Kind == TweakActionKind.PowerCfg || item.Kind == TweakActionKind.Netsh || item.Kind == TweakActionKind.BcdEdit)
            {
                var cmd = enable ? item.EnableCommand : item.DisableCommand;
                if (string.IsNullOrWhiteSpace(cmd)) return (true, "No command");
                return RunShell(cmd);
            }

            if (item.Kind == TweakActionKind.Registry)
            {
                foreach (var op in item.RegistryOps)
                {
                    BackupIfNeeded(op);
                    using var root = OpenBase(op.Hive, true);
                    if (enable)
                    {
                        using var key = root.CreateSubKey(op.SubKey, true);
                        if (key == null) return (false, "เปิด Registry ไม่ได้");
                        if (op.EnabledValue != null)
                            key.SetValue(op.ValueName, op.EnabledValue, op.Kind);
                    }
                    else
                    {
                        using var key = root.OpenSubKey(op.SubKey, true);
                        if (key == null) continue;
                        if (op.DeleteOnDisable || op.DisabledValue == null)
                            key.DeleteValue(op.ValueName, false);
                        else
                            key.SetValue(op.ValueName, op.DisabledValue, op.Kind);
                    }
                }
                return (true, "OK");
            }

            return (true, "Updated");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
        {
            return (false, "ต้องเปิดโปรแกรมแบบ Run as Administrator");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public (int restored, List<string> messages) RestorePageDefaults(TweakPageModel page)
    {
        var msgs = new List<string>();
        int count = 0;
        foreach (var item in page.Sections.SelectMany(s => s.Groups).SelectMany(g => g.Items))
        {
            bool changed = false;
            if (item.Kind == TweakActionKind.Registry)
            {
                foreach (var op in item.RegistryOps)
                {
                    if (_backups.TryGetValue(OpKey(op), out var entry))
                    {
                        try
                        {
                            using var root = OpenBase(op.Hive, true);
                            if (entry.Existed && entry.ValueString != null && Enum.TryParse<RegistryValueKind>(entry.Kind, out var vk))
                            {
                                using var key = root.CreateSubKey(op.SubKey, true);
                                object parsed = vk switch
                                {
                                    RegistryValueKind.DWord => int.Parse(entry.ValueString),
                                    RegistryValueKind.QWord => long.Parse(entry.ValueString),
                                    RegistryValueKind.Binary => Convert.FromBase64String(entry.ValueString),
                                    RegistryValueKind.MultiString => JsonSerializer.Deserialize<string[]>(entry.ValueString) ?? Array.Empty<string>(),
                                    _ => entry.ValueString
                                };
                                key?.SetValue(op.ValueName, parsed, vk);
                            }
                            else
                            {
                                using var key = root.OpenSubKey(op.SubKey, true);
                                key?.DeleteValue(op.ValueName, false);
                            }
                            changed = true;
                        }
                        catch (Exception ex)
                        {
                            msgs.Add($"คืนค่าไม่สำเร็จ: {item.Title} ({ex.Message})");
                        }
                    }
                    else if (item.IsAppliedOnMachine)
                    {
                        var (ok, _) = ApplyItem(item, false);
                        if (ok) changed = true;
                    }
                }
            }
            else if (item.IsAppliedOnMachine)
            {
                var (ok, _) = ApplyItem(item, false);
                if (ok) changed = true;
            }

            if (changed)
            {
                count++;
                item.IsAppliedOnMachine = false;
                item.IsEnabled = false;
                EvaluateItemState(item, out var d);
                item.DetailValue = d;
            }
        }

        foreach (var sec in page.Sections)
            foreach (var grp in sec.Groups)
                grp.RefreshStats();

        msgs.Add($"คืนค่าเริ่มต้นแล้ว {count} รายการในหน้า {page.Title}");
        return (count, msgs);
    }

    private (bool ok, string msg) ApplyPowerPlan(string planId, bool enable)
    {
        if (!enable)
        {
            // Activate Balanced (381b4222-f694-41f0-9685-ff5bb260df2e)
            var r = RunShell("powercfg /setactive 381b4222-f694-41f0-9685-ff5bb260df2e");
            _telemetry.RefreshPowerPlan();
            return r;
        }

        string baseGuid = planId.Contains("low", StringComparison.OrdinalIgnoreCase)
            ? "a1841308-3541-4fab-bc81-f71556f20b4a"  // Power Saver
            : "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"; // High Performance
        string planName = planId.Contains("low", StringComparison.OrdinalIgnoreCase) ? "KINGPASWEL Low" : "KINGPASWEL";

        var dup = RunShell($"powercfg /duplicatescheme {baseGuid}");
        var match = System.Text.RegularExpressions.Regex.Match(dup.msg, @"[0-9a-fA-F]{8}-([0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}");
        if (match.Success)
        {
            string newGuid = match.Value;
            RunShell($"powercfg /changename {newGuid} \"{planName}\" \"KINGPASWEL Power Plan\"");
            RunShell($"powercfg /setactive {newGuid}");
            if (!planId.Contains("low", StringComparison.OrdinalIgnoreCase))
            {
                // Max performance core settings
                RunShell($"powercfg /setacvalueindex {newGuid} SUB_PROCESSOR PROCTHROTTLEMIN 100");
                RunShell($"powercfg /setacvalueindex {newGuid} SUB_PROCESSOR PROCTHROTTLEMAX 100");
                RunShell($"powercfg /setacvalueindex {newGuid} SUB_PROCESSOR CPMINCORES 100");
                RunShell($"powercfg /setactive {newGuid}");
            }
            _telemetry.RefreshPowerPlan();
            return (true, $"Activated {planName}");
        }
        var fallback = RunShell($"powercfg /setactive {baseGuid}");
        _telemetry.RefreshPowerPlan();
        return fallback;
    }

    private static (bool ok, string msg) RunShell(string command)
    {
        try
        {
            var psi = new ProcessStartInfo("cmd.exe", $"/c {command}")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return (false, "เริ่มคำสั่งไม่ได้");
            string stdout = p.StandardOutput.ReadToEnd();
            string stderr = p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            if (p.ExitCode == 0) return (true, stdout.Trim());
            return (false, string.IsNullOrWhiteSpace(stderr) ? stdout.Trim() : stderr.Trim());
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    private static void CreateRestorePoint(string description)
    {
        try
        {
            var psi = new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -Command \"Checkpoint-Computer -Description '{description}' -RestorePointType MODIFY_SETTINGS -ErrorAction SilentlyContinue\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(30000);
        }
        catch { }
    }
}
