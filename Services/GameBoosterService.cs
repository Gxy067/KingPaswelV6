using System.Diagnostics;

namespace KingPaswel.Services;

public class DetectedGame
{
    public int Pid { get; set; }
    public string ProcessName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public double MemoryMb { get; set; }
    public bool IsBoosted { get; set; }
}

/// <summary>
/// Detects running games (FiveM, Valorant, CS2, GTA V, Apex, PUBG, etc.)
/// and applies High Priority + optional Affinity tuning + auto RAM trim on launch.
/// </summary>
public sealed class GameBoosterService
{
    private static readonly (string match, string display, bool isPrefix)[] KnownGames =
    {
        ("FiveM_GTAProcess", "FiveM", true),
        ("FiveM_b", "FiveM", true),
        ("GTA5", "GTA V", false),
        ("VALORANT-Win64-Shipping", "Valorant", false),
        ("cs2", "CS2", false),
        ("csgo", "CS:GO", false),
        ("TslGame", "PUBG", false),
        ("r5apex", "Apex Legends", false),
        ("FortniteClient-Win64-Shipping", "Fortnite", false),
        ("Overwatch", "Overwatch 2", false),
        ("League of Legends", "League of Legends", false),
        ("dota2", "Dota 2", false),
        ("RustClient", "Rust", false),
        ("cod", "Call of Duty", false),
        ("cod22-cod", "Call of Duty", false),
        ("ModernWarfare", "Call of Duty", false),
        ("BlackOpsColdWar", "Call of Duty", false),
        ("RobloxPlayerBeta", "Roblox", false),
        ("javaw", "Minecraft (Java)", false),
        ("RainbowSix", "Rainbow Six Siege", false),
        ("EscapeFromTarkov", "Escape from Tarkov", false)
    };

    private readonly HashSet<int> _boostedPids = new();

    public bool AutoBoostEnabled { get; set; } = true;
    public bool AvoidCpu0 { get; set; } = false;

    public List<DetectedGame> ScanRunningGames()
    {
        var found = new List<DetectedGame>();
        var alivePids = new HashSet<int>();

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                int pid = proc.Id;
                string name = proc.ProcessName;
                string? label = MatchGameName(name);
                if (label == null) continue;

                alivePids.Add(pid);
                found.Add(new DetectedGame
                {
                    Pid = pid,
                    ProcessName = name,
                    DisplayName = label,
                    MemoryMb = Math.Round(proc.WorkingSet64 / 1048576.0, 0),
                    IsBoosted = _boostedPids.Contains(pid)
                });
            }
            catch { }
            finally { proc.Dispose(); }
        }

        // Clean up exited games
        _boostedPids.RemoveWhere(p => !alivePids.Contains(p));
        return found.OrderByDescending(g => g.MemoryMb).ToList();
    }

    public (int boosted, List<string> messages) BoostGames(IEnumerable<DetectedGame> games, CleanupService? cleanup = null)
    {
        var msgs = new List<string>();
        int boosted = 0;
        int cores = Environment.ProcessorCount;

        foreach (var g in games)
        {
            try
            {
                using var proc = Process.GetProcessById(g.Pid);
                proc.PriorityClass = ProcessPriorityClass.High;

                if (AvoidCpu0 && cores >= 4)
                {
                    // Avoid core 0 (handles OS interrupts) so game threads run smoother
                    long mask = ((1L << Math.Min(cores, 62)) - 1L) & ~1L;
                    proc.ProcessorAffinity = (IntPtr)mask;
                }

                _boostedPids.Add(g.Pid);
                g.IsBoosted = true;
                boosted++;
                msgs.Add($"Game Boost: {g.DisplayName} (PID {g.Pid}) -> High Priority{(AvoidCpu0 && cores >= 4 ? " + No CPU0" : "")}");
            }
            catch (Exception ex)
            {
                msgs.Add($"Game Boost ไม่สำเร็จ ({g.DisplayName}): {ex.Message}");
            }
        }

        if (boosted > 0 && cleanup != null)
        {
            var (freedMb, trimmed) = cleanup.ReduceMemory();
            msgs.Add($"Auto RAM Trim ตอนเข้าเกม: คืนแรม {freedMb} MB จาก {trimmed} โปรเซส");
        }

        return (boosted, msgs);
    }

    public static string? MatchGameName(string processName)
    {
        foreach (var (match, display, isPrefix) in KnownGames)
        {
            if (isPrefix)
            {
                if (processName.StartsWith(match, StringComparison.OrdinalIgnoreCase))
                    return display;
            }
            else
            {
                if (processName.Equals(match, StringComparison.OrdinalIgnoreCase))
                    return display;
            }
        }
        return null;
    }
}
