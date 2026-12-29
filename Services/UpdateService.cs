using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace KingPaswel.Services;

public class UpdateCheckResult
{
    public bool Success { get; set; }
    public bool UpdateAvailable { get; set; }
    public string CurrentVersion { get; set; } = "3.1.0";
    public string LatestVersion { get; set; } = "";
    public string ReleaseUrl { get; set; } = "https://github.com/Gxy067/KingPaswelV6/releases";
    public string? AssetUrl { get; set; }
    public string? AssetName { get; set; }
    public string Message { get; set; } = "";
}

/// <summary>
/// Checks GitHub Releases API (Gxy067/KingPaswelV6) for new versions and downloads updates.
/// </summary>
public sealed class UpdateService
{
    public const string RepoOwner = "Gxy067";
    public const string RepoName = "KingPaswelV6";
    public const string CurrentVersion = "3.1.0";
    public const string ReleasesPageUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"KingPaswel/{CurrentVersion}");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public async Task<UpdateCheckResult> CheckLatestAsync()
    {
        var res = new UpdateCheckResult { CurrentVersion = CurrentVersion };
        try
        {
            string url = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
            using var resp = await Http.GetAsync(url);
            if (!resp.IsSuccessStatusCode)
            {
                res.Message = $"ไม่พบ Release ล่าสุด (HTTP {(int)resp.StatusCode})";
                return res;
            }

            string json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var tn) ? (tn.GetString() ?? "") : "";
            string htmlUrl = root.TryGetProperty("html_url", out var hu) ? (hu.GetString() ?? ReleasesPageUrl) : ReleasesPageUrl;

            res.LatestVersion = tag.TrimStart('v', 'V');
            res.ReleaseUrl = htmlUrl;
            res.Success = true;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                string? liteUrl = null, liteName = null;
                string? standaloneUrl = null, standaloneName = null;
                foreach (var a in assets.EnumerateArray())
                {
                    string name = a.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "";
                    string dl = a.TryGetProperty("browser_download_url", out var d) ? (d.GetString() ?? "") : "";
                    if (name.Contains("standalone", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        standaloneUrl = dl; standaloneName = name;
                    }
                    else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        liteUrl = dl; liteName = name;
                    }
                }
                // Prefer standalone executable so downloaded update always launches on any PC
                res.AssetUrl = standaloneUrl ?? liteUrl;
                res.AssetName = standaloneName ?? liteName;
            }

            res.UpdateAvailable = IsNewerVersion(res.LatestVersion, CurrentVersion);
            res.Message = res.UpdateAvailable
                ? $"พบเวอร์ชันใหม่ v{res.LatestVersion} (ปัจจุบัน v{CurrentVersion})"
                : $"คุณใช้เวอร์ชันล่าสุดแล้ว (v{CurrentVersion})";
        }
        catch (Exception ex)
        {
            res.Message = $"เช็กอัปเดตไม่สำเร็จ: {ex.Message}";
        }
        return res;
    }

    public async Task<string?> DownloadUpdateAsync(UpdateCheckResult update, IProgress<int>? progress = null)
    {
        if (string.IsNullOrWhiteSpace(update.AssetUrl)) return null;
        string fileName = update.AssetName ?? $"KingPaswel-v{update.LatestVersion}.exe";
        string dest = Path.Combine(Path.GetTempPath(), fileName);

        using var resp = await Http.GetAsync(update.AssetUrl, HttpCompletionOption.ResponseHeadersRead);
        resp.EnsureSuccessStatusCode();
        long? total = resp.Content.Headers.ContentLength;

        await using var stream = await resp.Content.ReadAsStreamAsync();
        await using var fs = File.Create(dest);
        var buffer = new byte[65536];
        long read = 0;
        int n;
        while ((n = await stream.ReadAsync(buffer)) > 0)
        {
            await fs.WriteAsync(buffer.AsMemory(0, n));
            read += n;
            if (total.HasValue && total.Value > 0)
                progress?.Report((int)Math.Clamp(read * 100 / total.Value, 0, 100));
        }
        return dest;
    }

    public static void LaunchInstallerOrOpenPage(string? downloadedExe, string fallbackUrl)
    {
        if (!string.IsNullOrWhiteSpace(downloadedExe) && File.Exists(downloadedExe))
        {
            Process.Start(new ProcessStartInfo(downloadedExe) { UseShellExecute = true });
        }
        else
        {
            Process.Start(new ProcessStartInfo(fallbackUrl) { UseShellExecute = true });
        }
    }

    public static bool IsNewerVersion(string latest, string current)
    {
        if (Version.TryParse(Normalize(latest), out var vLatest) &&
            Version.TryParse(Normalize(current), out var vCurrent))
        {
            return vLatest > vCurrent;
        }
        return false;
    }

    private static string Normalize(string v)
    {
        var clean = v.Trim().TrimStart('v', 'V').Split('-')[0];
        var parts = clean.Split('.');
        if (parts.Length == 2) return $"{clean}.0";
        if (parts.Length == 1) return $"{clean}.0.0";
        return clean;
    }
}
