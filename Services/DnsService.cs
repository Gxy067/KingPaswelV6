using System.Diagnostics;
using System.Net.NetworkInformation;

namespace KingPaswel.Services;

public record DnsPreset(string Id, string Label, string Primary, string Secondary);

public class DnsRaceEntry
{
    public DnsPreset Preset { get; set; } = null!;
    public PingTestResult Result { get; set; } = null!;
    public bool IsWinner { get; set; }
}

public class PingTestResult
{
    public bool Success { get; set; }
    public string Target { get; set; } = "";
    public double AvgMs { get; set; }
    public double JitterMs { get; set; }
    public int LossPercent { get; set; }
    public string Summary => Success
        ? $"Ping {AvgMs:0.0} ms · Jitter {JitterMs:0.0} ms · Loss {LossPercent}%"
        : "ไม่สามารถ ping ปลายทางได้";
}

/// <summary>
/// Manages quick DNS switching, DNS cache flush, and live Ping/Jitter measurement.
/// </summary>
public sealed class DnsService
{
    public static readonly IReadOnlyList<DnsPreset> Presets = new List<DnsPreset>
    {
        new("cloudflare", "Cloudflare 1.1.1.1", "1.1.1.1", "1.0.0.1"),
        new("google", "Google 8.8.8.8", "8.8.8.8", "8.8.4.4"),
        new("quad9", "Quad9 9.9.9.9", "9.9.9.9", "149.112.112.112"),
        new("opendns", "OpenDNS 208.67.222.222", "208.67.222.222", "208.67.220.220"),
        new("dhcp", "DHCP (Auto)", "", "")
    };

    public async Task<List<DnsRaceEntry>> RaceAllDnsAsync(int count = 4)
    {
        var candidates = Presets.Where(p => !string.IsNullOrWhiteSpace(p.Primary)).ToList();
        var tasks = candidates.Select(async preset => new DnsRaceEntry
        {
            Preset = preset,
            Result = await PingTestAsync(preset.Primary, count)
        });
        var results = (await Task.WhenAll(tasks))
            .OrderBy(r => r.Result.Success ? 0 : 1)
            .ThenBy(r => r.Result.LossPercent)
            .ThenBy(r => r.Result.AvgMs)
            .ThenBy(r => r.Result.JitterMs)
            .ToList();

        if (results.Count > 0 && results[0].Result.Success)
            results[0].IsWinner = true;
        return results;
    }

    public (string name, string dnsText) GetActiveAdapterInfo()
    {
        try
        {
            var ni = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .OrderByDescending(n => n.GetIPStatistics().BytesReceived)
                .FirstOrDefault();

            if (ni == null) return ("No active adapter", "—");
            var dns = ni.GetIPProperties().DnsAddresses
                .Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                .Select(a => a.ToString())
                .ToList();
            return (ni.Name, dns.Count > 0 ? string.Join(", ", dns) : "Auto (DHCP)");
        }
        catch
        {
            return ("Unknown", "—");
        }
    }

    public (bool ok, string msg) ApplyPreset(DnsPreset preset)
    {
        var (iface, _) = GetActiveAdapterInfo();
        if (string.IsNullOrWhiteSpace(iface) || iface == "No active adapter" || iface == "Unknown")
            return (false, "ไม่พบ Network Adapter ที่ใช้งานอยู่");

        try
        {
            if (preset.Id == "dhcp")
            {
                var r = RunCmd($"netsh interface ipv4 set dnsservers name=\"{iface}\" source=dhcp");
                return r.ok
                    ? (true, $"รีเซ็ต DNS ของ {iface} เป็น DHCP (Auto)")
                    : (false, $"เปลี่ยน DNS ไม่สำเร็จ (ต้องเปิดแบบ Admin): {r.msg}");
            }
            else
            {
                var r1 = RunCmd($"netsh interface ipv4 set dnsservers name=\"{iface}\" static {preset.Primary} primary validate=no");
                if (!r1.ok)
                    return (false, $"เปลี่ยน DNS ไม่สำเร็จ (ต้องเปิดแบบ Admin): {r1.msg}");
                if (!string.IsNullOrWhiteSpace(preset.Secondary))
                    RunCmd($"netsh interface ipv4 add dnsservers name=\"{iface}\" {preset.Secondary} index=2 validate=no");
                RunCmd("ipconfig /flushdns");
                return (true, $"เปลี่ยน DNS ของ {iface} เป็น {preset.Label} แล้ว");
            }
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public (bool ok, string msg) FlushDns()
    {
        var r = RunCmd("ipconfig /flushdns");
        return r.ok
            ? (true, "ล้าง DNS Cache (Flush DNS) สำเร็จ")
            : (false, $"Flush DNS ไม่สำเร็จ: {r.msg}");
    }

    public async Task<PingTestResult> PingTestAsync(string host = "1.1.1.1", int count = 5)
    {
        return await Task.Run(async () =>
        {
            var rtts = new List<long>();
            using var ping = new Ping();
            for (int i = 0; i < count; i++)
            {
                try
                {
                    var reply = await ping.SendPingAsync(host, 1500);
                    if (reply.Status == IPStatus.Success)
                        rtts.Add(reply.RoundtripTime);
                }
                catch { }
                if (i < count - 1) await Task.Delay(120);
            }

            if (rtts.Count == 0)
                return new PingTestResult { Success = false, Target = host, LossPercent = 100 };

            double avg = rtts.Average();
            double jitter = 0;
            if (rtts.Count >= 2)
            {
                double diffSum = 0;
                for (int i = 1; i < rtts.Count; i++)
                    diffSum += Math.Abs(rtts[i] - rtts[i - 1]);
                jitter = diffSum / (rtts.Count - 1);
            }
            int loss = (int)Math.Round((count - rtts.Count) * 100.0 / count);
            return new PingTestResult
            {
                Success = true,
                Target = host,
                AvgMs = Math.Round(avg, 1),
                JitterMs = Math.Round(jitter, 1),
                LossPercent = loss
            };
        });
    }

    private static (bool ok, string msg) RunCmd(string cmd)
    {
        try
        {
            var psi = new ProcessStartInfo("cmd.exe", $"/c {cmd}")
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
            p.WaitForExit(8000);
            return p.ExitCode == 0
                ? (true, stdout.Trim())
                : (false, string.IsNullOrWhiteSpace(stderr) ? stdout.Trim() : stderr.Trim());
        }
        catch (Exception ex) { return (false, ex.Message); }
    }
}
