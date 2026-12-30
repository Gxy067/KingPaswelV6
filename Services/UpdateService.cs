using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace KingPaswel.Services;

public class UpdateCheckResult
{
    public bool Success { get; set; }
    public bool UpdateAvailable { get; set; }
    public int HttpStatusCode { get; set; }
    public string CurrentVersion { get; set; } = "3.7.3";
    public string LatestVersion { get; set; } = "";
    public string ReleaseUrl { get; set; } = "https://github.com/Gxy067/KingPaswelV6/releases";
    public string ReleaseNotes { get; set; } = "";
    public string? AssetUrl { get; set; }
    public string? AssetName { get; set; }
    public long AssetSizeBytes { get; set; }
    public string? ChecksumsUrl { get; set; }
    public string Message { get; set; } = "";
}

/// <summary>
/// Checks GitHub Releases API (Gxy067/KingPaswelV6) for new versions, streams downloads safely
/// with SHA256 verification, and performs clean in-place self-update &amp; restart.
/// </summary>
public sealed class UpdateService
{
    public const string RepoOwner = "Gxy067";
    public const string RepoName = "KingPaswelV6";
    public const string CurrentVersion = "3.7.3";
    public const string ReleasesPageUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases";

    private static readonly HttpClient ApiHttp = CreateClient(TimeSpan.FromSeconds(15), forApi: true);
    private static readonly HttpClient DownloadHttp = CreateClient(TimeSpan.FromMinutes(10), forApi: false);

    private static HttpClient CreateClient(TimeSpan timeout, bool forApi)
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        var c = new HttpClient(handler) { Timeout = timeout };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"KingPaswel/{CurrentVersion}");
        c.DefaultRequestHeaders.Accept.ParseAdd(forApi ? "application/vnd.github+json" : "*/*");
        if (forApi)
            c.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");

        // Optional token via environment variable for private repositories
        string? envToken = Environment.GetEnvironmentVariable("KINGPASWEL_GITHUB_TOKEN")
                        ?? Environment.GetEnvironmentVariable("GITHUB_TOKEN");
        if (!string.IsNullOrWhiteSpace(envToken))
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", envToken.Trim());

        return c;
    }

    public static bool IsCurrentBuildStandalone()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe) && File.Exists(exe))
                return new FileInfo(exe).Length > 50L * 1024 * 1024;
        }
        catch { }
        return true;
    }

    public async Task<UpdateCheckResult> CheckLatestAsync()
    {
        var res = new UpdateCheckResult { CurrentVersion = CurrentVersion };
        try
        {
            // 1. Primary endpoint: latest published non-draft, non-prerelease release
            string latestUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
            using var resp = await ApiHttp.GetAsync(latestUrl);
            res.HttpStatusCode = (int)resp.StatusCode;

            string? json = null;
            if (resp.IsSuccessStatusCode)
            {
                json = await resp.Content.ReadAsStringAsync();
            }
            else if (resp.StatusCode == HttpStatusCode.NotFound)
            {
                // Fallback: check releases list (in case only prerelease exists)
                string listUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases?per_page=1";
                using var listResp = await ApiHttp.GetAsync(listUrl);
                res.HttpStatusCode = (int)listResp.StatusCode;
                if (listResp.IsSuccessStatusCode)
                {
                    string arrJson = await listResp.Content.ReadAsStringAsync();
                    using var arrDoc = JsonDocument.Parse(arrJson);
                    if (arrDoc.RootElement.ValueKind == JsonValueKind.Array && arrDoc.RootElement.GetArrayLength() > 0)
                        json = arrDoc.RootElement[0].GetRawText();
                    else
                    {
                        res.Message = "ยังไม่มี Release บน GitHub";
                        return res;
                    }
                }
            }

            if (json == null)
            {
                res.Message = res.HttpStatusCode switch
                {
                    404 => "เข้าถึง API ไม่ได้ (HTTP 404 — Repo อาจเป็น Private หรือยังไม่มี Release) · กดเพื่อเปิดหน้า Releases ในเบราว์เซอร์",
                    403 => "ติด Rate Limit หรือไม่มีสิทธิ์ (HTTP 403) · กดเพื่อเปิดหน้า Releases ในเบราว์เซอร์",
                    401 => "ต้องยืนยันตัวตน (HTTP 401) · กดเพื่อเปิดหน้า Releases ในเบราว์เซอร์",
                    _ => $"เช็กอัปเดตไม่สำเร็จ (HTTP {res.HttpStatusCode})"
                };
                return res;
            }

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var tn) ? (tn.GetString() ?? "") : "";
            string htmlUrl = root.TryGetProperty("html_url", out var hu) ? (hu.GetString() ?? ReleasesPageUrl) : ReleasesPageUrl;
            string body = root.TryGetProperty("body", out var bd) ? (bd.GetString() ?? "") : "";

            res.LatestVersion = tag.TrimStart('v', 'V');
            res.ReleaseUrl = htmlUrl;
            res.ReleaseNotes = body;
            res.Success = true;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                string? liteUrl = null, liteName = null;
                long liteSize = 0;
                string? standaloneUrl = null, standaloneName = null;
                long standaloneSize = 0;
                string? checksumsUrl = null;

                foreach (var a in assets.EnumerateArray())
                {
                    string name = a.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "";
                    string dl = a.TryGetProperty("browser_download_url", out var d) ? (d.GetString() ?? "") : "";
                    long sz = a.TryGetProperty("size", out var s) && s.TryGetInt64(out var sv) ? sv : 0;

                    if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        checksumsUrl = dl;
                    }
                    else if (name.Contains("standalone", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        standaloneUrl = dl; standaloneName = name; standaloneSize = sz;
                    }
                    else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        liteUrl = dl; liteName = name; liteSize = sz;
                    }
                }

                res.ChecksumsUrl = checksumsUrl;

                // Match the edition the user is currently running (Lite = 17x faster download if already Lite!)
                bool isStandalone = IsCurrentBuildStandalone();
                if (isStandalone)
                {
                    res.AssetUrl = standaloneUrl ?? liteUrl;
                    res.AssetName = standaloneName ?? liteName;
                    res.AssetSizeBytes = standaloneUrl != null ? standaloneSize : liteSize;
                }
                else
                {
                    res.AssetUrl = liteUrl ?? standaloneUrl;
                    res.AssetName = liteName ?? standaloneName;
                    res.AssetSizeBytes = liteUrl != null ? liteSize : standaloneSize;
                }
            }

            res.UpdateAvailable = IsNewerVersion(res.LatestVersion, CurrentVersion);
            res.Message = res.UpdateAvailable
                ? $"พบเวอร์ชันใหม่ v{res.LatestVersion} (ปัจจุบัน v{CurrentVersion})"
                : $"คุณใช้เวอร์ชันล่าสุดแล้ว (v{CurrentVersion})";
        }
        catch (TaskCanceledException)
        {
            res.Message = "หมดเวลาเชื่อมต่อ GitHub — ตรวจสอบอินเทอร์เน็ตแล้วลองใหม่";
        }
        catch (Exception ex)
        {
            res.Message = $"เช็กอัปเดตไม่สำเร็จ: {ex.Message}";
        }
        return res;
    }

    public async Task<string?> DownloadUpdateAsync(UpdateCheckResult update, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.AssetUrl)) return null;

        string fileName = update.AssetName ?? $"KingPaswel-v{update.LatestVersion}.exe";
        string updateDir = Path.Combine(Path.GetTempPath(), "KingPaswelUpdate");
        Directory.CreateDirectory(updateDir);

        string partPath = Path.Combine(updateDir, fileName + ".part");
        string destPath = Path.Combine(updateDir, fileName);

        using var resp = await DownloadHttp.GetAsync(update.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        long? total = resp.Content.Headers.ContentLength ?? (update.AssetSizeBytes > 0 ? update.AssetSizeBytes : null);

        await using (var stream = await resp.Content.ReadAsStreamAsync(ct))
        await using (var fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            var buffer = new byte[81920];
            long read = 0;
            int lastReported = -1;
            int n;
            while ((n = await stream.ReadAsync(buffer, ct)) > 0)
            {
                await fs.WriteAsync(buffer.AsMemory(0, n), ct);
                read += n;
                if (total.HasValue && total.Value > 0)
                {
                    int pct = (int)Math.Clamp(read * 100 / total.Value, 0, 100);
                    if (pct != lastReported)
                    {
                        lastReported = pct;
                        progress?.Report(pct);
                    }
                }
            }
        }

        // Verify downloaded file isn't empty/truncated
        var fi = new FileInfo(partPath);
        if (!fi.Exists || fi.Length < 100_000)
        {
            try { File.Delete(partPath); } catch { }
            throw new IOException("ไฟล์อัปเดตที่ดาวน์โหลดไม่สมบูรณ์");
        }

        // Optional SHA256 verification against SHA256SUMS.txt if published with release
        if (!string.IsNullOrWhiteSpace(update.ChecksumsUrl))
        {
            string? expectedHash = await FetchExpectedSha256Async(update.ChecksumsUrl, fileName, ct);
            if (!string.IsNullOrWhiteSpace(expectedHash))
            {
                string actualHash = await ComputeSha256HexAsync(partPath, ct);
                if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(partPath); } catch { }
                    throw new InvalidDataException($"ตรวจสอบ SHA256 ไม่ตรงกัน (ไฟล์อาจเสียหายระหว่างดาวน์โหลด)");
                }
            }
        }

        File.Move(partPath, destPath, overwrite: true);
        progress?.Report(100);
        return destPath;
    }

    private static async Task<string?> FetchExpectedSha256Async(string checksumsUrl, string assetName, CancellationToken ct)
    {
        try
        {
            string txt = await ApiHttp.GetStringAsync(checksumsUrl, ct);
            foreach (var rawLine in txt.Split('\n'))
            {
                var line = rawLine.Trim().TrimStart('\uFEFF');
                if (string.IsNullOrWhiteSpace(line)) continue;
                var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && parts[1].TrimStart('*').Equals(assetName, StringComparison.OrdinalIgnoreCase))
                    return parts[0].Trim();
            }
        }
        catch { }
        return null;
    }

    private static async Task<string> ComputeSha256HexAsync(string filePath, CancellationToken ct)
    {
        await using var fs = File.OpenRead(filePath);
        byte[] hash = await SHA256.HashDataAsync(fs, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// Replaces the currently running executable cleanly after this process exits,
    /// then restarts the updated KingPaswel with --updated so the single-instance guard waits smoothly.
    /// Falls back to launching the downloaded exe directly if current directory is read-only.
    /// </summary>
    public static bool LaunchSelfUpdateAndRestart(string downloadedExe, string fallbackUrl)
    {
        if (string.IsNullOrWhiteSpace(downloadedExe) || !File.Exists(downloadedExe))
        {
            OpenUrl(fallbackUrl);
            return false;
        }

        string? currentExe = Environment.ProcessPath;
        int currentPid = Environment.ProcessId;
        bool canReplace = !string.IsNullOrWhiteSpace(currentExe)
                       && currentExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                       && !Path.GetFileName(currentExe).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase)
                       && IsDirectoryWritable(Path.GetDirectoryName(currentExe));

        string scriptPath = Path.Combine(Path.GetTempPath(), "KingPaswelUpdate", "apply_update.cmd");
        Directory.CreateDirectory(Path.GetDirectoryName(scriptPath)!);

        string script;
        if (canReplace && currentExe != null)
        {
            script = $@"@echo off
chcp 65001 >NUL
setlocal
set ""PID={currentPid}""
set ""SRC={downloadedExe}""
set ""DST={currentExe}""
:waitloop
tasklist /FI ""PID eq %PID%"" /NH 2>NUL | findstr /R /C:""\<%PID%\>"" >NUL
if not errorlevel 1 (
    timeout /t 1 /nobreak >NUL
    goto waitloop
)
for /l %%i in (1,1,10) do (
    copy /Y ""%SRC%"" ""%DST%"" >NUL 2>&1
    if not errorlevel 1 goto launched
    timeout /t 1 /nobreak >NUL
)
start """" ""%SRC%"" --updated
exit /b 0
:launched
del /F /Q ""%SRC%"" >NUL 2>&1
start """" ""%DST%"" --updated
del /F /Q ""%~f0"" >NUL 2>&1
exit /b 0
";
        }
        else
        {
            script = $@"@echo off
chcp 65001 >NUL
setlocal
set ""PID={currentPid}""
set ""SRC={downloadedExe}""
:waitloop
tasklist /FI ""PID eq %PID%"" /NH 2>NUL | findstr /R /C:""\<%PID%\>"" >NUL
if not errorlevel 1 (
    timeout /t 1 /nobreak >NUL
    goto waitloop
)
start """" ""%SRC%"" --updated
del /F /Q ""%~f0"" >NUL 2>&1
exit /b 0
";
        }

        File.WriteAllText(scriptPath, script, new System.Text.UTF8Encoding(false));
        Process.Start(new ProcessStartInfo("cmd.exe", $"/C \"{scriptPath}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        });
        return true;
    }

    private static bool IsDirectoryWritable(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
        try
        {
            string probe = Path.Combine(dir, $".kp_write_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { }
    }

    public static void LaunchInstallerOrOpenPage(string? downloadedExe, string fallbackUrl)
    {
        if (!string.IsNullOrWhiteSpace(downloadedExe) && File.Exists(downloadedExe))
            LaunchSelfUpdateAndRestart(downloadedExe, fallbackUrl);
        else
            OpenUrl(fallbackUrl);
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
