using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace KingPaswel.Services;

public class BenchmarkSnapshot
{
    public string Timestamp { get; set; } = "";
    public long FreeRamMb { get; set; }
    public double TimerAvgMs { get; set; }
    public double TimerJitterMs { get; set; }
    public double DnsPingMs { get; set; }
    public double DnsJitterMs { get; set; }
    public int BackgroundProcs { get; set; }
    public bool DnsReachable { get; set; }
}

public class BenchmarkStore
{
    public BenchmarkSnapshot? Before { get; set; }
    public BenchmarkSnapshot? After { get; set; }
}

/// <summary>
/// Runs a fast, non-destructive Before / After Quick Benchmark measuring:
/// Free RAM, Timer Resolution Jitter, DNS Ping/Jitter, and Background Process Count.
/// </summary>
public sealed class BenchmarkService
{
    private readonly string _storePath;
    private readonly StandbyMemoryService _standby;
    private readonly DnsService _dns;

    public BenchmarkStore Store { get; private set; }

    public BenchmarkService(StandbyMemoryService standby, DnsService dns)
    {
        _standby = standby;
        _dns = dns;
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KingPaswel");
        Directory.CreateDirectory(dir);
        _storePath = Path.Combine(dir, "benchmarks.json");
        Store = Load();
    }

    private BenchmarkStore Load()
    {
        try
        {
            if (File.Exists(_storePath))
                return JsonSerializer.Deserialize<BenchmarkStore>(File.ReadAllText(_storePath)) ?? new();
        }
        catch { }
        return new BenchmarkStore();
    }

    private void Save()
    {
        try
        {
            File.WriteAllText(_storePath, JsonSerializer.Serialize(Store, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public async Task<BenchmarkSnapshot> RunAsync(bool saveAsBefore = false, bool persist = true)
    {
        var snap = new BenchmarkSnapshot
        {
            Timestamp = DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss")
        };

        // 1. Free RAM (MB)
        var mem = _standby.QueryMemory();
        snap.FreeRamMb = mem.PhysicalAvailableMb;

        // 2. Background process count
        snap.BackgroundProcs = await Task.Run(() =>
        {
            try { return Process.GetProcesses().Length; } catch { return 0; }
        });

        // 3. Timer Jitter test (30 samples of 1ms sleep delta on background thread)
        var (avgMs, jitterMs) = await Task.Run(() =>
        {
            var deltas = new List<double>(30);
            var sw = new Stopwatch();
            for (int i = 0; i < 30; i++)
            {
                sw.Restart();
                Thread.Sleep(1);
                sw.Stop();
                deltas.Add(sw.Elapsed.TotalMilliseconds);
            }
            double avg = deltas.Average();
            double jit = Math.Sqrt(deltas.Select(d => Math.Pow(d - avg, 2)).Average());
            return (Math.Round(avg, 2), Math.Round(jit, 2));
        });
        snap.TimerAvgMs = avgMs;
        snap.TimerJitterMs = jitterMs;

        // 4. DNS Ping (Cloudflare 1.1.1.1, 4 probes)
        var pingRes = await _dns.PingTestAsync("1.1.1.1", 4);
        snap.DnsReachable = pingRes.Success;
        snap.DnsPingMs = pingRes.Success ? Math.Round(pingRes.AvgMs, 1) : 0;
        snap.DnsJitterMs = pingRes.Success ? Math.Round(pingRes.JitterMs, 1) : 0;

        if (persist)
        {
            if (saveAsBefore || Store.Before == null)
                Store.Before = snap;
            else
                Store.After = snap;
            Save();
        }
        return snap;
    }

    public void PromoteAfterToBefore()
    {
        if (Store.After != null)
        {
            Store.Before = Store.After;
            Store.After = null;
            Save();
        }
    }

    public void Reset()
    {
        Store = new BenchmarkStore();
        Save();
    }
}
