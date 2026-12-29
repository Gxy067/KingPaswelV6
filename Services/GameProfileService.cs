using System.Diagnostics;
using System.IO;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using KingPaswel.Models;

namespace KingPaswel.Services;

public class GameProfileRule : ObservableObject
{
    private bool _enabled = true;
    private string _displayName = "";
    private string _processNames = ""; // comma-separated, no .exe
    private string _priority = "High"; // AboveNormal | High
    private bool _avoidCore0;
    private bool _forceTimerHalfMs = true;
    private bool _switchHighPerfPlan = true;
    private bool _killBackgroundApps;
    private bool _restoreOnExit = true;

    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    public bool Enabled { get => _enabled; set => SetProperty(ref _enabled, value); }
    public string DisplayName { get => _displayName; set => SetProperty(ref _displayName, value); }
    public string ProcessNames { get => _processNames; set => SetProperty(ref _processNames, value); }
    public string Priority { get => _priority; set => SetProperty(ref _priority, value); }
    public bool AvoidCore0 { get => _avoidCore0; set => SetProperty(ref _avoidCore0, value); }
    public bool ForceTimerHalfMs { get => _forceTimerHalfMs; set => SetProperty(ref _forceTimerHalfMs, value); }
    public bool SwitchHighPerfPlan { get => _switchHighPerfPlan; set => SetProperty(ref _switchHighPerfPlan, value); }
    public bool KillBackgroundApps { get => _killBackgroundApps; set => SetProperty(ref _killBackgroundApps, value); }
    public bool RestoreOnExit { get => _restoreOnExit; set => SetProperty(ref _restoreOnExit, value); }

    [JsonIgnore]
    public string SummaryText
    {
        get
        {
            var parts = new List<string> { Priority };
            if (AvoidCore0) parts.Add("No Core 0");
            if (ForceTimerHalfMs) parts.Add("0.5ms");
            if (SwitchHighPerfPlan) parts.Add("HighPerf Plan");
            if (KillBackgroundApps) parts.Add("Kill BG");
            if (RestoreOnExit) parts.Add("Auto-Restore");
            return string.Join(" · ", parts);
        }
    }

    public bool MatchesProcessName(string procName)
    {
        if (string.IsNullOrWhiteSpace(procName) || string.IsNullOrWhiteSpace(ProcessNames)) return false;
        foreach (var raw in ProcessNames.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string target = raw.Trim();
            if (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) target = target[..^4];
            if (target.Length == 0) continue;
            if (procName.Equals(target, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}

/// <summary>
/// Watches running games against user-defined per-game rules.
/// Applies Priority, Affinity (No Core 0), Timer 0.5 ms, Power Plan, and optional BG Process Kill on launch;
/// restores previous Timer, Power Plan, and optionally relaunches closed apps automatically on game exit.
/// </summary>
public class GameProfileService
{
    private string? _activeRuleId;
    private string? _savedPlanGuid;
    private bool _savedTimerForced;
    private bool _switchedPlan;
    private bool _forcedTimer;
    private bool _killedBgForRule;
    private readonly HashSet<int> _boostedPids = new();

    public string? ActiveGameName { get; private set; }
    public bool HasActiveSession => _activeRuleId != null;

    public static List<GameProfileRule> CreateDefaultRules() => new()
    {
        new()
        {
            Id = "fivem",
            DisplayName = "FiveM",
            ProcessNames = "FiveM_GTAProcess,FiveM_b2944_GTAProcess,FiveM_b3095_GTAProcess,FiveM_b3258_GTAProcess,FiveM",
            Priority = "High",
            AvoidCore0 = true,
            ForceTimerHalfMs = true,
            SwitchHighPerfPlan = true,
            KillBackgroundApps = false,
            RestoreOnExit = true
        },
        new()
        {
            Id = "valorant",
            DisplayName = "Valorant",
            ProcessNames = "VALORANT-Win64-Shipping",
            Priority = "High",
            AvoidCore0 = true,
            ForceTimerHalfMs = true,
            SwitchHighPerfPlan = true,
            KillBackgroundApps = false,
            RestoreOnExit = true
        },
        new()
        {
            Id = "cs2",
            DisplayName = "Counter-Strike 2",
            ProcessNames = "cs2",
            Priority = "High",
            AvoidCore0 = true,
            ForceTimerHalfMs = true,
            SwitchHighPerfPlan = true,
            KillBackgroundApps = false,
            RestoreOnExit = true
        },
        new()
        {
            Id = "gtav",
            DisplayName = "GTA V",
            ProcessNames = "GTA5,GTA5_Enhanced",
            Priority = "High",
            AvoidCore0 = false,
            ForceTimerHalfMs = true,
            SwitchHighPerfPlan = true,
            KillBackgroundApps = false,
            RestoreOnExit = true
        },
        new()
        {
            Id = "pubg",
            DisplayName = "PUBG",
            ProcessNames = "TslGame",
            Priority = "High",
            AvoidCore0 = true,
            ForceTimerHalfMs = true,
            SwitchHighPerfPlan = true,
            KillBackgroundApps = false,
            RestoreOnExit = true
        }
    };

    public (bool changed, List<string> logs) PollAndSync(
        IReadOnlyList<GameProfileRule> rules,
        SystemTelemetryService telemetry,
        ProcessKillerService killer,
        PowerPlanService powerPlans)
    {
        var logs = new List<string>();
        var enabledRules = rules.Where(r => r.Enabled).ToList();
        if (enabledRules.Count == 0 && _activeRuleId == null)
            return (false, logs);

        // Scan processes once
        Process[] procs;
        try { procs = Process.GetProcesses(); }
        catch { return (false, logs); }

        GameProfileRule? matchedRule = null;
        var matchedProcs = new List<Process>();

        foreach (var p in procs)
        {
            try
            {
                string name = p.ProcessName;
                // Check FiveM wildcard variants cleanly
                foreach (var rule in enabledRules)
                {
                    bool hit = rule.MatchesProcessName(name) ||
                               (rule.Id == "fivem" && name.StartsWith("FiveM_", StringComparison.OrdinalIgnoreCase) &&
                                name.EndsWith("_GTAProcess", StringComparison.OrdinalIgnoreCase));
                    if (hit)
                    {
                        if (matchedRule == null || matchedRule.Id == rule.Id)
                        {
                            matchedRule = rule;
                            matchedProcs.Add(p);
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        // Case 1: Game started (new session)
        if (matchedRule != null && _activeRuleId != matchedRule.Id)
        {
            if (_activeRuleId != null)
            {
                var restoreLogs = RestorePreviousSession(rules.FirstOrDefault(r => r.Id == _activeRuleId), telemetry, killer, powerPlans);
                logs.AddRange(restoreLogs);
            }

            _activeRuleId = matchedRule.Id;
            ActiveGameName = matchedRule.DisplayName;
            _boostedPids.Clear();
            _savedTimerForced = telemetry.IsTimerForced;
            _savedPlanGuid = ReadActivePowerPlanGuid();
            _switchedPlan = false;
            _forcedTimer = false;
            _killedBgForRule = false;

            logs.Add($"[Profile] ตรวจพบ {matchedRule.DisplayName} เริ่มทำงาน — กำลังใช้โปรไฟล์อัตโนมัติ ({matchedRule.SummaryText})");

            if (matchedRule.ForceTimerHalfMs && !telemetry.IsTimerForced)
            {
                if (telemetry.SetTimerResolution(true))
                {
                    _forcedTimer = true;
                    logs.Add($"[Profile] เปิด Timer Resolution 0.5 ms ให้ {matchedRule.DisplayName}");
                }
            }

            if (matchedRule.SwitchHighPerfPlan)
            {
                var plans = powerPlans.ListPlans();
                var hp = plans.FirstOrDefault(x => x.Name.Contains("KINGPASWEL", StringComparison.OrdinalIgnoreCase) && !x.Name.Contains("Low", StringComparison.OrdinalIgnoreCase))
                      ?? plans.FirstOrDefault(x => x.Name.Contains("Ultimate", StringComparison.OrdinalIgnoreCase))
                      ?? plans.FirstOrDefault(x => x.Name.Contains("High performance", StringComparison.OrdinalIgnoreCase));
                if (hp != null && !hp.IsActive)
                {
                    var (ok, _) = powerPlans.ActivatePlan(hp);
                    if (ok)
                    {
                        _switchedPlan = true;
                        telemetry.RefreshPowerPlan();
                        logs.Add($"[Profile] สลับ Power Plan เป็น '{hp.Name}'");
                    }
                }
            }

            if (matchedRule.KillBackgroundApps)
            {
                var bg = killer.ScanBackgroundApps(preselectDefault: true);
                var toKill = bg.Where(b => b.IsSelected).ToList();
                if (toKill.Count > 0)
                {
                    var (killed, freedMb, _) = killer.KillSelected(toKill);
                    if (killed > 0)
                    {
                        _killedBgForRule = true;
                        logs.Add($"[Profile] ปิดแอพเบื้องหลัง {killed} รายการ (คืนแรม ~{freedMb:N0} MB)");
                    }
                }
            }

            ApplyToProcesses(matchedRule, matchedProcs, logs);
            return (true, logs);
        }

        // Case 2: Game still running — boost any newly spawned matching PID
        if (matchedRule != null && _activeRuleId == matchedRule.Id)
        {
            var fresh = matchedProcs.Where(p => !_boostedPids.Contains(p.Id)).ToList();
            if (fresh.Count > 0)
            {
                ApplyToProcesses(matchedRule, fresh, logs);
                return (true, logs);
            }
            return (false, logs);
        }

        // Case 3: Game exited — restore previous Timer / Power Plan / BG apps
        if (matchedRule == null && _activeRuleId != null)
        {
            var prevRule = rules.FirstOrDefault(r => r.Id == _activeRuleId);
            logs.AddRange(RestorePreviousSession(prevRule, telemetry, killer, powerPlans));
            return (true, logs);
        }

        return (false, logs);
    }

    private void ApplyToProcesses(GameProfileRule rule, List<Process> procs, List<string> logs)
    {
        var prioClass = rule.Priority.Equals("AboveNormal", StringComparison.OrdinalIgnoreCase)
            ? ProcessPriorityClass.AboveNormal
            : ProcessPriorityClass.High;

        int coreCount = Environment.ProcessorCount;
        long noCore0Mask = coreCount > 1 ? ((1L << Math.Min(coreCount, 62)) - 1) & ~1L : 1L;

        foreach (var p in procs)
        {
            try
            {
                p.PriorityClass = prioClass;
                if (rule.AvoidCore0 && coreCount > 1)
                    p.ProcessorAffinity = (IntPtr)noCore0Mask;
                _boostedPids.Add(p.Id);
                logs.Add($"[Profile] ตั้ง {p.ProcessName} (PID {p.Id}) -> {rule.Priority}{(rule.AvoidCore0 && coreCount > 1 ? " · No Core 0" : "")}");
            }
            catch { }
        }
    }

    private List<string> RestorePreviousSession(
        GameProfileRule? rule,
        SystemTelemetryService telemetry,
        ProcessKillerService killer,
        PowerPlanService powerPlans)
    {
        var logs = new List<string>();
        string gameName = rule?.DisplayName ?? ActiveGameName ?? "Game";
        bool shouldRestore = rule?.RestoreOnExit ?? true;

        if (shouldRestore)
        {
            if (_forcedTimer && !_savedTimerForced)
            {
                telemetry.SetTimerResolution(false);
                logs.Add($"[Profile] {gameName} ปิดแล้ว — คืนค่า Timer Resolution ปกติ");
            }
            if (_switchedPlan && !string.IsNullOrWhiteSpace(_savedPlanGuid))
            {
                var prev = powerPlans.ListPlans().FirstOrDefault(x => x.Guid.Equals(_savedPlanGuid, StringComparison.OrdinalIgnoreCase));
                if (prev != null)
                {
                    powerPlans.ActivatePlan(prev);
                    telemetry.RefreshPowerPlan();
                    logs.Add($"[Profile] คืนค่า Power Plan กลับเป็น '{prev.Name}'");
                }
            }
            if (_killedBgForRule)
            {
                var (relaunched, _) = killer.RelaunchLastKilled();
                if (relaunched > 0)
                    logs.Add($"[Profile] เปิดแอพเบื้องหลังกลับให้อัตโนมัติ {relaunched} รายการ");
            }
        }
        else
        {
            logs.Add($"[Profile] {gameName} ปิดแล้ว (ปิดตัวเลือก Auto-Restore)");
        }

        _activeRuleId = null;
        ActiveGameName = null;
        _savedPlanGuid = null;
        _switchedPlan = false;
        _forcedTimer = false;
        _killedBgForRule = false;
        _boostedPids.Clear();
        return logs;
    }

    private static string? ReadActivePowerPlanGuid()
    {
        try
        {
            var psi = new ProcessStartInfo("powercfg", "/getactivescheme")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            string outText = p?.StandardOutput.ReadToEnd() ?? "";
            p?.WaitForExit(3000);
            var m = Regex.Match(outText, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})");
            return m.Success ? m.Groups[1].Value : null;
        }
        catch { return null; }
    }
}
