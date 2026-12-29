using System.IO;
using KingPaswel.Models;

namespace KingPaswel.Services;

public enum DiagnoseSeverity
{
    Critical = 0,
    Warning = 1,
    Info = 2,
    Good = 3
}

public class DiagnoseFinding : ObservableObject
{
    private string _statusNote = "";
    private bool _isFixed;

    public string Id { get; set; } = "";
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public int PointsEarned { get; set; }
    public int PointsMax { get; set; }
    public int PointsLost => Math.Max(0, PointsMax - PointsEarned);
    public DiagnoseSeverity Severity { get; set; } = DiagnoseSeverity.Good;
    public bool CanAutoFix { get; set; }
    public bool RequiresAdmin { get; set; }
    public bool RequiresRestart { get; set; }
    public string ActionLabel { get; set; } = "";
    public string ActionTarget { get; set; } = ""; // "autofix" | "cleanup" | "startup" | "backup" | "irq" | "none"
    public string RecommendedDnsId { get; set; } = "";

    public bool IsFixed
    {
        get => _isFixed;
        set
        {
            if (SetProperty(ref _isFixed, value))
            {
                OnPropertyChanged(nameof(SeverityLabel));
                OnPropertyChanged(nameof(SeverityColorHex));
            }
        }
    }

    public string StatusNote
    {
        get => _statusNote;
        set => SetProperty(ref _statusNote, value);
    }

    public string ImpactBadge => PointsLost > 0 ? $"-{PointsLost} pts" : "OK";
    public string SeverityLabel => IsFixed ? "FIXED" : Severity switch
    {
        DiagnoseSeverity.Critical => "CRITICAL",
        DiagnoseSeverity.Warning => "WARNING",
        DiagnoseSeverity.Info => "INFO",
        _ => "GOOD"
    };
    public string SeverityColorHex => IsFixed ? "#4ADE80" : Severity switch
    {
        DiagnoseSeverity.Critical => "#F87171",
        DiagnoseSeverity.Warning => "#FBBF24",
        DiagnoseSeverity.Info => "#38BDF8",
        _ => "#4ADE80"
    };
    public string MetaFlags =>
        (RequiresAdmin && RequiresRestart) ? "ADMIN · RESTART" :
        RequiresAdmin ? "ADMIN" :
        RequiresRestart ? "RESTART" : "";
    public bool HasAction => !IsFixed && (CanAutoFix || ActionTarget != "none");
}

public class DiagnoseReport
{
    public DateTime ScannedAt { get; set; } = DateTime.Now;
    public int Score { get; set; }
    public string Grade { get; set; } = "B";
    public string Headline { get; set; } = "";
    public int CriticalCount { get; set; }
    public int WarningCount { get; set; }
    public int GoodCount { get; set; }
    public int AutoFixableCount { get; set; }
    public string BestDnsLabel { get; set; } = "";
    public double BestDnsMs { get; set; }
    public List<DiagnoseFinding> Findings { get; set; } = new();
}

/// <summary>
/// Local rule-based Smart Diagnose engine analyzing 9 key Windows gaming performance dimensions,
/// producing a 0–100 Health Score, prioritized bottleneck findings, and safe one-click fixes.
/// </summary>
public sealed class SmartDiagnoseService
{
    private readonly SystemTelemetryService _telemetry;
    private readonly CleanupService _cleanup;
    private readonly StandbyMemoryService _standby;
    private readonly DnsService _dns;
    private readonly InterruptAffinityService _irq = new();
    private readonly StartupAndServicesManager _startup = new();

    public SmartDiagnoseService(
        SystemTelemetryService telemetry,
        CleanupService cleanup,
        StandbyMemoryService standby,
        DnsService dns)
    {
        _telemetry = telemetry;
        _cleanup = cleanup;
        _standby = standby;
        _dns = dns;
    }

    public async Task<DiagnoseReport> RunFullDiagnoseAsync(IProgress<string>? progress = null)
    {
        var findings = new List<DiagnoseFinding>();
        bool isAdmin = TweakEngine.IsAdministrator();

        // 1. Live telemetry snapshot (CPU / Temp / Throttle / Power Plan)
        progress?.Report("กำลังตรวจสอบ Power Plan, อุณหภูมิ และ Timer...");
        var snap = _telemetry.Sample();

        // Power Plan (10 pts)
        string plan = snap.PowerPlanName ?? "Balanced";
        bool planGood = plan.Contains("KING", StringComparison.OrdinalIgnoreCase) ||
                        plan.Contains("High performance", StringComparison.OrdinalIgnoreCase) ||
                        plan.Contains("Ultimate", StringComparison.OrdinalIgnoreCase);
        findings.Add(new DiagnoseFinding
        {
            Id = "powerplan",
            Category = "POWER",
            Title = planGood ? $"Power Plan เหมาะสมแล้ว ({plan})" : $"Power Plan ยังเป็น {plan}",
            Detail = planGood
                ? "CPU พร้อมจ่ายสัญญาณนาฬิกาเต็มกำลังขณะเล่นเกม"
                : "โหมด Balanced/Power Saver ทำให้คล็อก CPU ขึ้นลงช้าและเกิดอาการสะดุดได้ แนะนำสลับเป็น High Performance / KINGPASWEL",
            PointsEarned = planGood ? 10 : (plan.Contains("Low", StringComparison.OrdinalIgnoreCase) || plan.Contains("Saver", StringComparison.OrdinalIgnoreCase) ? 2 : 5),
            PointsMax = 10,
            Severity = planGood ? DiagnoseSeverity.Good : DiagnoseSeverity.Warning,
            CanAutoFix = !planGood,
            ActionLabel = "เปิด High Perf",
            ActionTarget = planGood ? "none" : "autofix"
        });

        // 2. Timer Resolution (10 pts)
        double tmMs = _telemetry.GetCurrentTimerMs();
        bool tmGood = _telemetry.IsTimerForced || tmMs <= 0.6;
        findings.Add(new DiagnoseFinding
        {
            Id = "timer",
            Category = "LATENCY",
            Title = tmGood ? $"Timer Resolution ล็อกที่ {tmMs:0.00} ms" : $"Timer Resolution อยู่ที่ {tmMs:0.00} ms (ค่าเริ่มต้น)",
            Detail = tmGood
                ? "ความละเอียดตัวจับเวลาสูงสุด ช่วยลด input lag และ frametime jitter"
                : "Windows ใช้คาบเวลาหยาบกว่าปกติ แนะนำเปิด 0.50 ms เพื่อให้ตอบสนองเมาส์และเฟรมนิ่งขึ้น",
            PointsEarned = tmGood ? 10 : 4,
            PointsMax = 10,
            Severity = tmGood ? DiagnoseSeverity.Good : DiagnoseSeverity.Warning,
            CanAutoFix = !tmGood,
            ActionLabel = "เปิด 0.5 ms",
            ActionTarget = tmGood ? "none" : "autofix"
        });

        // 3. Available RAM & Standby Cache (15 pts)
        progress?.Report("กำลังตรวจสอบ RAM ว่าง และ Standby Cache...");
        var mem = _standby.QueryMemory();
        double freePct = mem.PhysicalTotalMb > 0 ? (double)mem.PhysicalAvailableMb / mem.PhysicalTotalMb * 100.0 : 50;
        bool heavyStandby = mem.SystemCacheMb >= 6144 && mem.PhysicalAvailableMb < 8192;
        int ramPts = mem.PhysicalAvailableMb < 2048 ? 3
                   : mem.PhysicalAvailableMb < 4096 ? 8
                   : heavyStandby ? 10
                   : 15;
        DiagnoseSeverity ramSev = ramPts <= 5 ? DiagnoseSeverity.Critical : (ramPts <= 11 ? DiagnoseSeverity.Warning : DiagnoseSeverity.Good);
        findings.Add(new DiagnoseFinding
        {
            Id = "memory",
            Category = "MEMORY",
            Title = ramSev == DiagnoseSeverity.Good
                ? $"RAM ว่างเพียงพอ ({mem.PhysicalAvailableMb:N0} MB)"
                : $"RAM ว่างน้อย / Cache สะสม ({mem.PhysicalAvailableMb:N0} MB · Cache {mem.SystemCacheMb:N0} MB)",
            Detail = ramSev == DiagnoseSeverity.Good
                ? $"เหลือ RAM ว่าง {freePct:0}% ของระบบ พร้อมเปิดเกมหนักได้สบาย"
                : "Standby List / Working Set สะสมสูง อาจทำให้เกม Open-World หรือ FiveM เกิด micro-stutter",
            PointsEarned = ramPts,
            PointsMax = 15,
            Severity = ramSev,
            CanAutoFix = ramSev != DiagnoseSeverity.Good,
            RequiresAdmin = true,
            ActionLabel = "Boost RAM + Standby",
            ActionTarget = ramSev != DiagnoseSeverity.Good ? "autofix" : "none"
        });

        // 4. Drive C: Free Space (15 pts)
        double diskFreeGb = snap.DiskFreeGb;
        int diskPts = diskFreeGb < 3 ? 0 : diskFreeGb < 10 ? 6 : diskFreeGb < 20 ? 11 : 15;
        DiagnoseSeverity diskSev = diskFreeGb < 5 ? DiagnoseSeverity.Critical : (diskFreeGb < 20 ? DiagnoseSeverity.Warning : DiagnoseSeverity.Good);
        findings.Add(new DiagnoseFinding
        {
            Id = "disk",
            Category = "STORAGE",
            Title = diskSev == DiagnoseSeverity.Good
                ? $"พื้นที่ว่างไดรฟ์ {snap.SystemDriveLetter} ดี ({diskFreeGb:0.0} GB)"
                : $"พื้นที่ว่างไดรฟ์ {snap.SystemDriveLetter} เหลือน้อย ({diskFreeGb:0.0} GB)",
            Detail = diskSev == DiagnoseSeverity.Good
                ? "SSD มีพื้นที่ว่างเพียงพอสำหรับ pagefile, shader cache และอัปเดตเกม"
                : "พื้นที่ไดรฟ์ระบบใกล้เต็ม ทำให้ SSD ช้าลง โหลดแมพช้า และเกมกระตุก แนะนำล้างไฟล์ขยะหรือลบ Restore Point เก่า",
            PointsEarned = diskPts,
            PointsMax = 15,
            Severity = diskSev,
            CanAutoFix = false,
            ActionLabel = "ไปหน้า Cleanup",
            ActionTarget = diskSev != DiagnoseSeverity.Good ? "cleanup" : "none"
        });

        // 5. CPU / GPU Temperature & Throttling (12 pts)
        int maxTemp = Math.Max(snap.CpuTempC ?? 0, snap.GpuTempC ?? 0);
        int tempPts = snap.ThrottleState == "THROTTLE" ? 2
                    : snap.ThrottleState == "HOT" ? 6
                    : snap.ThrottleState == "WARM" ? 10
                    : 12;
        DiagnoseSeverity tempSev = snap.ThrottleState == "THROTTLE" ? DiagnoseSeverity.Critical
                                 : snap.ThrottleState == "HOT" ? DiagnoseSeverity.Warning
                                 : DiagnoseSeverity.Good;
        findings.Add(new DiagnoseFinding
        {
            Id = "thermal",
            Category = "THERMAL",
            Title = tempSev == DiagnoseSeverity.Good
                ? (maxTemp > 0 ? $"อุณหภูมิปกติ ({maxTemp}°C)" : $"ประสิทธิภาพ CPU ปกติ (Perf {snap.CpuPerfPercent}%)")
                : $"พบความเสี่ยงความร้อน/ลดคล็อก ({snap.ThrottleState})",
            Detail = snap.ThrottleReason,
            PointsEarned = tempPts,
            PointsMax = 12,
            Severity = tempSev,
            CanAutoFix = false,
            ActionLabel = "",
            ActionTarget = "none"
        });

        // 6. GPU & NIC IRQ on Core 0 (10 pts)
        progress?.Report("กำลังตรวจสอบ IRQ Affinity ของ GPU & NIC...");
        var irqDevs = await Task.Run(() => _irq.ScanDevices());
        int onCore0 = irqDevs.Count(d => !d.IsPinnedOffCore0);
        int irqPts = irqDevs.Count == 0 ? 10 : (onCore0 == 0 ? 10 : Math.Max(2, 10 - onCore0 * 2));
        DiagnoseSeverity irqSev = onCore0 == 0 ? DiagnoseSeverity.Good : DiagnoseSeverity.Warning;
        findings.Add(new DiagnoseFinding
        {
            Id = "irq",
            Category = "IRQ",
            Title = onCore0 == 0
                ? $"IRQ ของ GPU/NIC แยกออกจาก Core 0 แล้ว"
                : $"พบ GPU/NIC จำนวน {onCore0}/{irqDevs.Count} อุปกรณ์ยังอยู่บน Core 0",
            Detail = onCore0 == 0
                ? "Interrupt ของการ์ดจอและแลนถูกกระจายเรียบร้อย ลด frametime spike"
                : "อุปกรณ์หลายตัวแย่ง Interrupt บน Core 0 เดียวกับเธรดหลักเกม แนะนำย้ายออกและรีสตาร์ตเครื่อง",
            PointsEarned = irqPts,
            PointsMax = 10,
            Severity = irqSev,
            CanAutoFix = onCore0 > 0,
            RequiresAdmin = onCore0 > 0,
            RequiresRestart = onCore0 > 0,
            ActionLabel = "ย้ายออกจาก Core 0",
            ActionTarget = onCore0 > 0 ? "autofix" : "none"
        });

        // 7. DNS Speed & Multi-DNS Race (10 pts)
        progress?.Report("กำลังทดสอบความเร็ว DNS (Multi-DNS Race)...");
        var (adName, adDns) = _dns.GetActiveAdapterInfo();
        var race = await _dns.RaceAllDnsAsync(2);
        var winner = race.FirstOrDefault(r => r.IsWinner);
        string bestLabel = winner?.Preset.Label ?? "Cloudflare 1.1.1.1";
        double bestMs = winner?.Result.AvgMs ?? 0;

        bool usingFastDns = adDns.Contains("1.1.1.1") || adDns.Contains("8.8.8.8") ||
                            adDns.Contains("9.9.9.9") || adDns.Contains("208.67.222.222");
        bool dnsSlow = winner != null && !usingFastDns;
        int dnsPts = !dnsSlow ? 10 : 6;
        findings.Add(new DiagnoseFinding
        {
            Id = "dns",
            Category = "NETWORK",
            Title = !dnsSlow
                ? $"DNS พร้อมใช้งาน ({(string.IsNullOrEmpty(adDns) ? bestLabel : adDns)})"
                : $"ยังใช้ DNS เริ่มต้นของ Router/ISP ({adDns})",
            Detail = winner != null
                ? $"ผลการแข่งเร็วที่สุด: {bestLabel} ({bestMs:0.0} ms) · Adapter: {adName}"
                : $"ไม่สามารถวัดค่า DNS Race ได้ (เช็กการเชื่อมต่ออินเทอร์เน็ต)",
            PointsEarned = dnsPts,
            PointsMax = 10,
            Severity = dnsSlow ? DiagnoseSeverity.Info : DiagnoseSeverity.Good,
            CanAutoFix = dnsSlow && winner != null,
            RequiresAdmin = dnsSlow,
            RecommendedDnsId = winner?.Preset.Id ?? "cloudflare",
            ActionLabel = $"สลับเป็น {winner?.Preset.Primary ?? "1.1.1.1"}",
            ActionTarget = dnsSlow && winner != null ? "autofix" : "none"
        });

        // 8. Startup Apps Count (10 pts)
        progress?.Report("กำลังตรวจสอบโปรแกรมเปิดพร้อมเครื่อง...");
        var apps = await Task.Run(() => _startup.LoadStartupApps());
        int enabledApps = apps.Count(a => a.IsEnabled);
        int stPts = enabledApps <= 5 ? 10 : enabledApps <= 9 ? 7 : enabledApps <= 14 ? 4 : 2;
        DiagnoseSeverity stSev = enabledApps <= 6 ? DiagnoseSeverity.Good : (enabledApps >= 12 ? DiagnoseSeverity.Warning : DiagnoseSeverity.Info);
        findings.Add(new DiagnoseFinding
        {
            Id = "startup",
            Category = "STARTUP",
            Title = enabledApps <= 6
                ? $"Startup Apps กำลังดี ({enabledApps} โปรแกรม)"
                : $"เปิดโปรแกรมพร้อมเครื่องเยอะ ({enabledApps} โปรแกรม)",
            Detail = enabledApps <= 6
                ? "จำนวนโปรแกรมเบื้องหลังน้อย เปิดเครื่องไวและไม่แย่ง RAM"
                : "โปรแกรมเปิดอัตโนมัติกิน RAM และ CPU ตอนเปิดเครื่อง แนะนำเข้าไปปิดตัวที่ไม่ได้ใช้",
            PointsEarned = stPts,
            PointsMax = 10,
            Severity = stSev,
            CanAutoFix = false,
            ActionLabel = "จัดการ Startup",
            ActionTarget = stSev != DiagnoseSeverity.Good ? "startup" : "none"
        });

        // 9. System Restore Points / Shadow Storage (8 pts)
        var shadow = await Task.Run(() => BackupManagerService.QueryShadowStorage());
        int rpPts = 8;
        DiagnoseSeverity rpSev = DiagnoseSeverity.Good;
        string rpTitle = "พื้นที่ Restore Point ปกติ";
        string rpDetail = shadow.Available ? shadow.Summary : "เปิดแบบ Run as Administrator เพื่อตรวจสอบขนาด Shadow Storage บนไดรฟ์ C:";
        if (!shadow.Available && !isAdmin)
        {
            rpSev = DiagnoseSeverity.Info;
            rpTitle = "ข้ามการตรวจ Shadow Storage (ต้องสิทธิ์ Admin)";
        }
        else if (shadow.Available && diskFreeGb < 15 && shadow.UsedText.Contains("GB", StringComparison.OrdinalIgnoreCase))
        {
            rpPts = 4;
            rpSev = DiagnoseSeverity.Warning;
            rpTitle = $"Restore Points ใช้พื้นที่ {shadow.UsedText} ขณะไดรฟ์ C: ใกล้เต็ม";
            rpDetail = $"{shadow.Summary} — แนะนำลบจุดเก่าเพื่อคืนพื้นที่";
        }
        findings.Add(new DiagnoseFinding
        {
            Id = "restorepoints",
            Category = "BACKUP",
            Title = rpTitle,
            Detail = rpDetail,
            PointsEarned = rpPts,
            PointsMax = 8,
            Severity = rpSev,
            CanAutoFix = false,
            ActionLabel = rpSev == DiagnoseSeverity.Warning ? "จัดการจุดกู้คืน" : "",
            ActionTarget = rpSev == DiagnoseSeverity.Warning ? "backup" : "none"
        });

        // Compute total score 0–100 & sort worst bottlenecks first
        int earned = findings.Sum(f => f.PointsEarned);
        int max = findings.Sum(f => f.PointsMax);
        int score = max > 0 ? (int)Math.Clamp(Math.Round((double)earned / max * 100.0), 0, 100) : 100;

        string grade = score >= 90 ? "S" : score >= 80 ? "A" : score >= 65 ? "B" : score >= 50 ? "C" : "D";
        var ordered = findings
            .OrderBy(f => f.Severity)
            .ThenByDescending(f => f.PointsLost)
            .ToList();

        int crit = ordered.Count(f => f.Severity == DiagnoseSeverity.Critical);
        int warn = ordered.Count(f => f.Severity == DiagnoseSeverity.Warning);
        int good = ordered.Count(f => f.Severity == DiagnoseSeverity.Good);
        int fixable = ordered.Count(f => f.CanAutoFix);

        string headline = score >= 90
            ? "เครื่องของคุณอยู่ในสภาพดีเยี่ยม พร้อมเล่นเกมลื่นสุด!"
            : crit > 0
                ? $"พบตัวการสำคัญ {crit} จุด และคำเตือน {warn} จุด — แนะนำแก้ไขทันที"
                : warn > 0
                    ? $"พบจุดที่ปรับให้ลื่นขึ้นได้ {warn} จุด (กด Fix All เพื่อแก้ไขอัตโนมัติ {fixable} รายการ)"
                    : "เครื่องพร้อมใช้งานดีมาก มีจุดปรับเสริมเล็กน้อยเท่านั้น";

        return new DiagnoseReport
        {
            ScannedAt = DateTime.Now,
            Score = score,
            Grade = grade,
            Headline = headline,
            CriticalCount = crit,
            WarningCount = warn,
            GoodCount = good,
            AutoFixableCount = fixable,
            BestDnsLabel = bestLabel,
            BestDnsMs = bestMs,
            Findings = ordered
        };
    }

    public async Task<(bool ok, string msg)> ApplySingleFixAsync(DiagnoseFinding finding)
    {
        switch (finding.Id)
        {
            case "powerplan":
                return await Task.Run(() =>
                {
                    var psi = new System.Diagnostics.ProcessStartInfo("powercfg", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c")
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardError = true
                    };
                    using var p = System.Diagnostics.Process.Start(psi);
                    p?.WaitForExit(5000);
                    _telemetry.RefreshPowerPlan();
                    bool ok = p != null && p.ExitCode == 0;
                    return (ok, ok ? "สลับเป็น High Performance Power Plan แล้ว" : "สลับ Power Plan ไม่สำเร็จ (ลองเปิดแบบ Admin)");
                });

            case "timer":
                bool tmOk = _telemetry.SetTimerResolution(true);
                return (tmOk, tmOk ? "เปิด Timer Resolution 0.50 ms แล้ว" : "ตั้งค่า Timer Resolution ไม่สำเร็จ");

            case "memory":
                return await Task.Run(() =>
                {
                    var (freedMb, trimmed) = _cleanup.ReduceMemory();
                    var (pOk, _, pMsg) = _standby.PurgeStandbyList();
                    return (true, $"คืนแรม {freedMb} MB ({trimmed} โปรเซส){(pOk ? " · " + pMsg : "")}");
                });

            case "irq":
                return await Task.Run(() =>
                {
                    if (!TweakEngine.IsAdministrator())
                        return (false, "ต้องเปิดแบบ Run as Administrator เพื่อย้าย IRQ");
                    var devs = _irq.ScanDevices().Where(d => !d.IsPinnedOffCore0).ToList();
                    int ok = 0;
                    foreach (var d in devs)
                    {
                        if (_irq.SetAffinityMask(d, _irq.GetRecommendedMask(d.DeviceType)).ok) ok++;
                    }
                    return (ok > 0, ok > 0 ? $"ย้าย IRQ ออกจาก Core 0 แล้ว {ok}/{devs.Count} อุปกรณ์ (รีสตาร์ตเพื่อให้มีผล)" : "ย้าย IRQ ไม่สำเร็จ");
                });

            case "dns":
                var preset = DnsService.Presets.FirstOrDefault(p => p.Id == finding.RecommendedDnsId) ?? DnsService.Presets[0];
                return await Task.Run(() => _dns.ApplyPreset(preset));

            default:
                return (false, "รายการนี้ต้องแก้ไขด้วยตนเอง");
        }
    }
}
