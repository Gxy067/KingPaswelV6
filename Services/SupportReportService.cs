using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using KingPaswel.Models;
using Microsoft.Win32;

namespace KingPaswel.Services;

public class HardwareAdapterSpec
{
    public string Name { get; set; } = "";
    public string DriverVersion { get; set; } = "—";
    public string DriverDate { get; set; } = "—";
    public string Extra { get; set; } = "";
}

public class SupportReportData
{
    public DateTime GeneratedAt { get; set; } = DateTime.Now;
    public string AppVersion { get; set; } = UpdateService.CurrentVersion;
    public bool IsAdmin { get; set; }
    public string ComputerName { get; set; } = Environment.MachineName;
    public string OsName { get; set; } = "";
    public string OsBuild { get; set; } = "";
    public string BiosVendor { get; set; } = "—";
    public string BiosVersion { get; set; } = "—";
    public string BiosDate { get; set; } = "—";
    public string Motherboard { get; set; } = "—";
    public string CpuName { get; set; } = "";
    public int Threads { get; set; }
    public double ClockGhz { get; set; }
    public int? CpuTempC { get; set; }
    public string RamSummary { get; set; } = "";
    public string PowerPlan { get; set; } = "";
    public string TimerRes { get; set; } = "";
    public string ActiveDns { get; set; } = "";
    public List<HardwareAdapterSpec> Gpus { get; set; } = new();
    public List<HardwareAdapterSpec> Nics { get; set; } = new();
    public List<string> Drives { get; set; } = new();
    public DiagnoseReport? Diagnose { get; set; }
    public List<(string Page, List<string> Items)> ActiveTweaksByPage { get; set; } = new();
    public int TotalActiveTweaks { get; set; }
}

/// <summary>
/// Collects system specs, BIOS/GPU/LAN driver versions, Smart Diagnose score,
/// and active tweaks, exporting them as Discord-ready .txt or styled .html reports.
/// </summary>
public sealed class SupportReportService
{
    private readonly SystemTelemetryService _telemetry;
    private readonly StandbyMemoryService _standby;
    private readonly DnsService _dns;

    public SupportReportService(SystemTelemetryService telemetry, StandbyMemoryService standby, DnsService dns)
    {
        _telemetry = telemetry;
        _standby = standby;
        _dns = dns;
    }

    public SupportReportData Collect(IEnumerable<TweakPageModel> pages, DiagnoseReport? diagnose = null)
    {
        var snap = _telemetry.Sample();
        var mem = _standby.QueryMemory();
        var (adName, adDns) = _dns.GetActiveAdapterInfo();

        var data = new SupportReportData
        {
            GeneratedAt = DateTime.Now,
            IsAdmin = TweakEngine.IsAdministrator(),
            CpuName = snap.CpuName,
            Threads = snap.Threads,
            ClockGhz = snap.ClockGhz,
            CpuTempC = snap.CpuTempC,
            RamSummary = $"{snap.RamUsedGb:0.0} / {snap.RamTotalGb:0.0} GB ({snap.RamPercent}%) | Available: {mem.PhysicalAvailableMb:N0} MB | Standby Cache: {mem.SystemCacheMb:N0} MB",
            PowerPlan = snap.PowerPlanName,
            TimerRes = $"{snap.TimerMs:0.00} ms {(_telemetry.IsTimerForced ? "(Forced)" : "(Default)")}",
            ActiveDns = $"{adName} -> {adDns}",
            Gpus = ReadClassAdapters(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}", includeVram: true),
            Nics = ReadActiveNics(),
            Drives = ReadDrives(),
            Diagnose = diagnose
        };

        // OS version from Registry
        try
        {
            using var cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (cv != null)
            {
                string prod = cv.GetValue("ProductName")?.ToString() ?? "Windows";
                string disp = cv.GetValue("DisplayVersion")?.ToString() ?? "";
                string build = cv.GetValue("CurrentBuildNumber")?.ToString() ?? "";
                string ubr = cv.GetValue("UBR")?.ToString() ?? "";
                data.OsName = $"{prod} {disp}".Trim();
                data.OsBuild = string.IsNullOrEmpty(ubr) ? build : $"{build}.{ubr}";
            }
        }
        catch { data.OsName = Environment.OSVersion.ToString(); }

        // BIOS & Motherboard from Registry
        try
        {
            using var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            if (bios != null)
            {
                data.BiosVendor = bios.GetValue("BIOSVendor")?.ToString()?.Trim() ?? "—";
                data.BiosVersion = bios.GetValue("BIOSVersion")?.ToString()?.Trim() ?? "—";
                data.BiosDate = bios.GetValue("BIOSReleaseDate")?.ToString()?.Trim() ?? "—";
                string mfg = bios.GetValue("BaseBoardManufacturer")?.ToString()?.Trim() ?? "";
                string prod = bios.GetValue("BaseBoardProduct")?.ToString()?.Trim() ?? "";
                data.Motherboard = $"{mfg} {prod}".Trim();
                if (string.IsNullOrEmpty(data.Motherboard)) data.Motherboard = "—";
            }
        }
        catch { }

        // Active Tweaks per page
        int totalOn = 0;
        foreach (var p in pages)
        {
            var active = p.Sections.SelectMany(s => s.Groups).SelectMany(g => g.Items)
                .Where(i => i.IsAppliedOnMachine)
                .Select(i => i.Title)
                .ToList();
            if (active.Count > 0)
            {
                data.ActiveTweaksByPage.Add((p.Title, active));
                totalOn += active.Count;
            }
        }
        data.TotalActiveTweaks = totalOn;
        return data;
    }

    public string BuildTextReport(SupportReportData d)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=============================================================");
        sb.AppendLine($"  KINGPASWEL v{d.AppVersion} — SPEC & SUPPORT REPORT");
        sb.AppendLine($"  Generated : {d.GeneratedAt:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"  Machine   : {d.ComputerName} | Admin: {(d.IsAdmin ? "YES" : "NO")}");
        sb.AppendLine("=============================================================");
        sb.AppendLine();
        sb.AppendLine("[SYSTEM & BIOS]");
        sb.AppendLine($"  OS          : {d.OsName} (Build {d.OsBuild})");
        sb.AppendLine($"  Motherboard : {d.Motherboard}");
        sb.AppendLine($"  BIOS        : {d.BiosVendor} | {d.BiosVersion} ({d.BiosDate})");
        sb.AppendLine($"  CPU         : {d.CpuName} ({d.Threads}T @ {d.ClockGhz:0.00} GHz){(d.CpuTempC.HasValue ? $" | {d.CpuTempC}°C" : "")}");
        sb.AppendLine($"  RAM         : {d.RamSummary}");
        sb.AppendLine($"  Power Plan  : {d.PowerPlan}");
        sb.AppendLine($"  Timer Res   : {d.TimerRes}");
        sb.AppendLine($"  Active DNS  : {d.ActiveDns}");
        sb.AppendLine();
        sb.AppendLine("[GRAPHICS (GPU) & DRIVERS]");
        foreach (var g in d.Gpus)
            sb.AppendLine($"  - {g.Name} | Driver {g.DriverVersion} ({g.DriverDate}){(string.IsNullOrEmpty(g.Extra) ? "" : " | " + g.Extra)}");
        sb.AppendLine();
        sb.AppendLine("[NETWORK (LAN/WI-FI) & DRIVERS]");
        foreach (var n in d.Nics)
            sb.AppendLine($"  - {n.Name} | Driver {n.DriverVersion} ({n.DriverDate}){(string.IsNullOrEmpty(n.Extra) ? "" : " | " + n.Extra)}");
        sb.AppendLine();
        sb.AppendLine("[STORAGE]");
        foreach (var dr in d.Drives)
            sb.AppendLine($"  - {dr}");
        sb.AppendLine();
        if (d.Diagnose != null)
        {
            sb.AppendLine($"[SMART DIAGNOSE HEALTH SCORE: {d.Diagnose.Score}/100 (GRADE {d.Diagnose.Grade})]");
            sb.AppendLine($"  Summary: {d.Diagnose.Headline}");
            foreach (var f in d.Diagnose.Findings)
                sb.AppendLine($"  - [{f.SeverityLabel}] {f.Category}: {f.Title} ({f.ImpactBadge})");
            sb.AppendLine();
        }
        sb.AppendLine($"[ACTIVE TWEAKS: {d.TotalActiveTweaks} ENABLED]");
        foreach (var (page, items) in d.ActiveTweaksByPage)
        {
            sb.AppendLine($"  * {page} ({items.Count}): {string.Join(", ", items)}");
        }
        return sb.ToString();
    }

    public string BuildDiscordShortSummary(SupportReportData d)
    {
        string gpu = d.Gpus.FirstOrDefault() is { } g ? $"{g.Name} (v{g.DriverVersion})" : "—";
        string nic = d.Nics.FirstOrDefault() is { } n ? $"{n.Name} (v{n.DriverVersion})" : "—";
        string score = d.Diagnose != null ? $"{d.Diagnose.Score}/100 (Grade {d.Diagnose.Grade})" : "N/A";
        return $"""
            ```
            KingPaswel v{d.AppVersion} Support Summary ({d.GeneratedAt:yyyy-MM-dd HH:mm})
            OS     : {d.OsName} (Build {d.OsBuild})
            BIOS   : {d.BiosVendor} {d.BiosVersion} ({d.BiosDate}) | MB: {d.Motherboard}
            CPU    : {d.CpuName} ({d.Threads}T @ {d.ClockGhz:0.00} GHz)
            GPU    : {gpu}
            NIC    : {nic}
            RAM    : {d.RamSummary}
            Power  : {d.PowerPlan} | Timer: {d.TimerRes}
            Score  : {score} | Tweaks ON: {d.TotalActiveTweaks}
            ```
            """;
    }

    public string BuildHtmlReport(SupportReportData d)
    {
        static string H(string? s) => WebUtility.HtmlEncode(s ?? "—");
        var th = AppSettingsService.CurrentTheme;
        string accent = $"#{th.Main.R:X2}{th.Main.G:X2}{th.Main.B:X2}";

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang='th'><head><meta charset='utf-8'>");
        sb.AppendLine($"<title>KingPaswel v{H(d.AppVersion)} Support Report</title>");
        sb.AppendLine("<style>");
        sb.AppendLine($"body{{background:#090A0F;color:#E6E9F2;font-family:'Segoe UI',system-ui,sans-serif;margin:0;padding:28px;line-height:1.5}}");
        sb.AppendLine(".wrap{max-width:960px;margin:0 auto}");
        sb.AppendLine($".hero{{background:#11131B;border:1px solid {accent}55;border-radius:16px;padding:22px 26px;margin-bottom:18px}}");
        sb.AppendLine($".brand{{color:{accent};font-weight:800;letter-spacing:1px;font-size:12px}}");
        sb.AppendLine("h1{margin:4px 0 6px;font-size:26px;color:#fff}");
        sb.AppendLine(".meta{color:#949BB2;font-size:12px;font-family:Consolas,monospace}");
        sb.AppendLine(".card{background:#0F1118;border:1px solid #232635;border-radius:14px;padding:18px 22px;margin-bottom:14px}");
        sb.AppendLine($"h2{{margin:0 0 12px;font-size:15px;color:{accent};text-transform:uppercase;letter-spacing:.6px}}");
        sb.AppendLine("table{width:100%;border-collapse:collapse;font-size:13px}");
        sb.AppendLine("td,th{padding:7px 8px;border-bottom:1px solid #1C1F2B;text-align:left;vertical-align:top}");
        sb.AppendLine("td.k{width:170px;color:#8E95AD;font-weight:600}");
        sb.AppendLine(".badge{display:inline-block;padding:2px 8px;border-radius:6px;font-size:11px;font-weight:700;font-family:Consolas,monospace}");
        sb.AppendLine(".CRITICAL{background:#3B1214;color:#F87171}.WARNING{background:#33240B;color:#FBBF24}.INFO{background:#0D2434;color:#38BDF8}.GOOD,.FIXED{background:#10291B;color:#4ADE80}");
        sb.AppendLine(".pill{display:inline-block;background:#171A24;border:1px solid #2A2E40;border-radius:7px;padding:3px 9px;margin:2px 4px 2px 0;font-size:12px}");
        sb.AppendLine("</style></head><body><div class='wrap'>");

        sb.AppendLine($"<div class='hero'><div class='brand'>KINGPASWEL SUITE v{H(d.AppVersion)}</div>");
        sb.AppendLine("<h1>Spec &amp; Support Diagnostic Report</h1>");
        sb.AppendLine($"<div class='meta'>Generated: {d.GeneratedAt:yyyy-MM-dd HH:mm:ss} &nbsp;|&nbsp; PC: {H(d.ComputerName)} &nbsp;|&nbsp; Admin: {(d.IsAdmin ? "YES" : "NO")} &nbsp;|&nbsp; Active Tweaks: {d.TotalActiveTweaks}</div></div>");

        sb.AppendLine("<div class='card'><h2>System &amp; BIOS</h2><table>");
        sb.AppendLine($"<tr><td class='k'>OS</td><td>{H(d.OsName)} (Build {H(d.OsBuild)})</td></tr>");
        sb.AppendLine($"<tr><td class='k'>Motherboard</td><td>{H(d.Motherboard)}</td></tr>");
        sb.AppendLine($"<tr><td class='k'>BIOS</td><td>{H(d.BiosVendor)} · {H(d.BiosVersion)} ({H(d.BiosDate)})</td></tr>");
        sb.AppendLine($"<tr><td class='k'>CPU</td><td>{H(d.CpuName)} ({d.Threads}T @ {d.ClockGhz:0.00} GHz){(d.CpuTempC.HasValue ? $" · {d.CpuTempC}°C" : "")}</td></tr>");
        sb.AppendLine($"<tr><td class='k'>RAM</td><td>{H(d.RamSummary)}</td></tr>");
        sb.AppendLine($"<tr><td class='k'>Power / Timer</td><td>{H(d.PowerPlan)} &nbsp;|&nbsp; {H(d.TimerRes)}</td></tr>");
        sb.AppendLine($"<tr><td class='k'>Active DNS</td><td>{H(d.ActiveDns)}</td></tr>");
        sb.AppendLine("</table></div>");

        sb.AppendLine("<div class='card'><h2>GPU &amp; Network Drivers</h2><table>");
        sb.AppendLine("<tr><th>Device</th><th>Driver Version</th><th>Date</th><th>Details</th></tr>");
        foreach (var g in d.Gpus)
            sb.AppendLine($"<tr><td>GPU · {H(g.Name)}</td><td>{H(g.DriverVersion)}</td><td>{H(g.DriverDate)}</td><td>{H(g.Extra)}</td></tr>");
        foreach (var n in d.Nics)
            sb.AppendLine($"<tr><td>NIC · {H(n.Name)}</td><td>{H(n.DriverVersion)}</td><td>{H(n.DriverDate)}</td><td>{H(n.Extra)}</td></tr>");
        sb.AppendLine("</table></div>");

        sb.AppendLine("<div class='card'><h2>Storage</h2><table>");
        foreach (var dr in d.Drives)
            sb.AppendLine($"<tr><td>{H(dr)}</td></tr>");
        sb.AppendLine("</table></div>");

        if (d.Diagnose != null)
        {
            sb.AppendLine($"<div class='card'><h2>Smart Diagnose — {d.Diagnose.Score}/100 (Grade {H(d.Diagnose.Grade)})</h2>");
            sb.AppendLine($"<p style='margin:0 0 10px;color:#C4C9DA'>{H(d.Diagnose.Headline)}</p><table>");
            foreach (var f in d.Diagnose.Findings)
                sb.AppendLine($"<tr><td><span class='badge {f.SeverityLabel}'>{H(f.SeverityLabel)}</span></td><td><b>{H(f.Title)}</b><br><span style='color:#8E95AD;font-size:12px'>{H(f.Detail)}</span></td><td>{H(f.ImpactBadge)}</td></tr>");
            sb.AppendLine("</table></div>");
        }

        sb.AppendLine($"<div class='card'><h2>Active Tweaks ({d.TotalActiveTweaks})</h2>");
        foreach (var (page, items) in d.ActiveTweaksByPage)
        {
            sb.AppendLine($"<div style='margin-bottom:8px'><b style='color:#fff'>{H(page)} ({items.Count}):</b><br>");
            foreach (var it in items)
                sb.AppendLine($"<span class='pill'>{H(it)}</span>");
            sb.AppendLine("</div>");
        }
        sb.AppendLine("</div></div></body></html>");
        return sb.ToString();
    }

    private static List<HardwareAdapterSpec> ReadClassAdapters(string regPath, bool includeVram)
    {
        var list = new List<HardwareAdapterSpec>();
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(regPath);
            if (root == null) return list;
            foreach (var sub in root.GetSubKeyNames())
            {
                if (!Regex.IsMatch(sub, @"^\d{4}$")) continue;
                using var k = root.OpenSubKey(sub);
                string desc = k?.GetValue("DriverDesc")?.ToString()?.Trim() ?? "";
                if (string.IsNullOrEmpty(desc)) continue;
                string ver = k?.GetValue("DriverVersion")?.ToString()?.Trim() ?? "—";
                string date = k?.GetValue("DriverDate")?.ToString()?.Trim() ?? "—";
                string extra = "";
                if (includeVram)
                {
                    var qw = k?.GetValue("HardwareInformation.qwMemorySize");
                    double gb = 0;
                    if (qw is byte[] b && b.Length >= 8) gb = BitConverter.ToUInt64(b, 0) / 1073741824.0;
                    else if (qw is long l && l > 0) gb = l / 1073741824.0;
                    else if (k?.GetValue("HardwareInformation.MemorySize") is byte[] mb && mb.Length >= 4) gb = BitConverter.ToUInt32(mb, 0) / 1073741824.0;
                    if (gb >= 0.5) extra = $"{gb:0.#} GB VRAM";
                }
                list.Add(new HardwareAdapterSpec { Name = desc, DriverVersion = ver, DriverDate = date, Extra = extra });
            }
        }
        catch { }
        return list;
    }

    private static List<HardwareAdapterSpec> ReadActiveNics()
    {
        var drivers = ReadClassAdapters(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}", false);
        var list = new List<HardwareAdapterSpec>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                var match = drivers.FirstOrDefault(d =>
                    d.Name.Contains(ni.Description, StringComparison.OrdinalIgnoreCase) ||
                    ni.Description.Contains(d.Name, StringComparison.OrdinalIgnoreCase));
                string speed = ni.Speed > 0 ? $"{ni.Speed / 1_000_000} Mbps" : "";
                list.Add(new HardwareAdapterSpec
                {
                    Name = ni.Description,
                    DriverVersion = match?.DriverVersion ?? "—",
                    DriverDate = match?.DriverDate ?? "—",
                    Extra = $"{ni.Name} · {speed}".Trim(' ', '·')
                });
            }
        }
        catch { }
        return list;
    }

    private static List<string> ReadDrives()
    {
        var list = new List<string>();
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                list.Add($"{d.Name.TrimEnd('\\')} ({(string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Local Disk" : d.VolumeLabel)}) — {CleanupItem.FormatBytes(d.AvailableFreeSpace)} free / {CleanupItem.FormatBytes(d.TotalSize)}");
            }
        }
        catch { }
        return list;
    }
}
