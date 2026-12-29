using System.IO;
using System.Net.NetworkInformation;
using System.Xml.Linq;
using KingPaswel.Models;

namespace KingPaswel.Services;

public class FiveMCacheItem : ObservableObject
{
    private bool _isEnabled = true;
    private long _sizeBytes;
    private string _sizeText = "0 B";
    private bool _exists;

    public string Id { get; set; } = "";
    public string FolderName { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string FullPath { get; set; } = "";

    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetProperty(ref _isEnabled, value);
    }

    public bool Exists
    {
        get => _exists;
        set => SetProperty(ref _exists, value);
    }

    public long SizeBytes
    {
        get => _sizeBytes;
        set
        {
            if (SetProperty(ref _sizeBytes, value))
                SizeText = CleanupItem.FormatBytes(value);
        }
    }

    public string SizeText
    {
        get => _sizeText;
        set => SetProperty(ref _sizeText, value);
    }
}

public class ServerPingEntry : ObservableObject
{
    private string _statusText = "—";
    private string _qualityColorHex = "#8E96B0";
    private bool _isTesting;

    public string Name { get; set; } = "";
    public string Address { get; set; } = "";

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    public string QualityColorHex
    {
        get => _qualityColorHex;
        set => SetProperty(ref _qualityColorHex, value);
    }

    public bool IsTesting
    {
        get => _isTesting;
        set => SetProperty(ref _isTesting, value);
    }
}

public record FiveMGraphicsPreset(string Id, string Title, string Subtitle, Dictionary<string, string> GraphicsValues);

/// <summary>
/// Provides FiveM Cache &amp; Citizen Cleaner, gta5_settings.xml Graphics Preset Switcher
/// (with automatic original backup &amp; restore), and Game Server Ping/Jitter/Loss checker.
/// </summary>
public sealed class FiveMExtrasService
{
    public string FiveMDataPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FiveM", "FiveM.app", "data");

    public string CitizenFxDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "CitizenFX");

    public string SettingsXmlPath => Path.Combine(CitizenFxDir, "gta5_settings.xml");
    public string BackupXmlPath => Path.Combine(CitizenFxDir, "gta5_settings.kingpaswel.bak");

    public bool IsFiveMInstalled => Directory.Exists(FiveMDataPath);
    public bool HasOriginalBackup => File.Exists(BackupXmlPath);

    public static readonly IReadOnlyList<FiveMGraphicsPreset> GraphicsPresets = new List<FiveMGraphicsPreset>
    {
        new("fpsmax", "FPS Max", "เน้นเฟรมเรตสูงสุด · เงา/หญ้า/FXAA ต่ำสุด สำหรับคอมสเปกเบาหรือเข้าเมืองใหญ่", new()
        {
            ["Tessellation"] = "0",
            ["LodScale"] = "0.000000",
            ["PedLodBias"] = "0.000000",
            ["VehicleLodBias"] = "0.000000",
            ["ShadowQuality"] = "0",
            ["ReflectionQuality"] = "0",
            ["ReflectionMSAA"] = "0",
            ["SSAO"] = "0",
            ["AnisotropicFiltering"] = "0",
            ["MSAA"] = "0",
            ["MSAAFragments"] = "0",
            ["MSAAQuality"] = "0",
            ["TextureQuality"] = "0",
            ["ParticleQuality"] = "0",
            ["WaterQuality"] = "0",
            ["GrassQuality"] = "0",
            ["ShaderQuality"] = "0",
            ["Shadow_SoftShadows"] = "0",
            ["UltraShadows_Enabled"] = "false",
            ["Shadow_ParticleShadows"] = "false",
            ["Shadow_Distance"] = "1.000000",
            ["Shadow_LongShadows"] = "false",
            ["Shadow_SplitZStart"] = "0.930000",
            ["Shadow_SplitZEnd"] = "0.890000",
            ["Shadow_aircraftExpWeight"] = "0.990000",
            ["Shadow_DisableScreenSizeCheck"] = "false",
            ["Reflection_MipBlur"] = "false",
            ["FXAA_Enabled"] = "false",
            ["TXAA_Enabled"] = "false",
            ["Lighting_FogVolumes"] = "false",
            ["Shader_SSA"] = "false",
            ["DX_Version"] = "2",
            ["CityDensity"] = "0.000000",
            ["PedVarietyMultiplier"] = "0.000000",
            ["VehicleVarietyMultiplier"] = "0.000000",
            ["PostFX"] = "0",
            ["DoF"] = "false",
            ["HdStreamingInFlight"] = "false",
            ["MaxLodScale"] = "0.000000",
            ["MotionBlurStrength"] = "0.000000"
        }),
        new("balanced", "Balanced", "ลื่น + ภาพสวยกำลังดี · เหมาะกับเล่นทั่วไปและเข้าเมือง RP", new()
        {
            ["Tessellation"] = "0",
            ["LodScale"] = "0.500000",
            ["ShadowQuality"] = "1",
            ["ReflectionQuality"] = "1",
            ["SSAO"] = "1",
            ["AnisotropicFiltering"] = "4",
            ["MSAA"] = "0",
            ["TextureQuality"] = "1",
            ["ParticleQuality"] = "1",
            ["WaterQuality"] = "1",
            ["GrassQuality"] = "0",
            ["ShaderQuality"] = "1",
            ["Shadow_SoftShadows"] = "1",
            ["FXAA_Enabled"] = "true",
            ["TXAA_Enabled"] = "false",
            ["Lighting_FogVolumes"] = "false",
            ["Shader_SSA"] = "true",
            ["CityDensity"] = "0.400000",
            ["PedVarietyMultiplier"] = "0.400000",
            ["VehicleVarietyMultiplier"] = "0.400000",
            ["PostFX"] = "1",
            ["DoF"] = "false",
            ["MotionBlurStrength"] = "0.000000"
        }),
        new("sharprp", "Sharp RP", "ภาพคมชัดสีสดสำหรับ Roleplay / แคปภาพ · Texture สูง ปิด Motion Blur", new()
        {
            ["Tessellation"] = "1",
            ["LodScale"] = "1.000000",
            ["ShadowQuality"] = "2",
            ["ReflectionQuality"] = "2",
            ["SSAO"] = "2",
            ["AnisotropicFiltering"] = "16",
            ["MSAA"] = "2",
            ["TextureQuality"] = "2",
            ["ParticleQuality"] = "2",
            ["WaterQuality"] = "2",
            ["GrassQuality"] = "1",
            ["ShaderQuality"] = "2",
            ["Shadow_SoftShadows"] = "3",
            ["FXAA_Enabled"] = "true",
            ["TXAA_Enabled"] = "false",
            ["Lighting_FogVolumes"] = "true",
            ["Shader_SSA"] = "true",
            ["CityDensity"] = "0.800000",
            ["PedVarietyMultiplier"] = "0.800000",
            ["VehicleVarietyMultiplier"] = "0.800000",
            ["PostFX"] = "2",
            ["DoF"] = "false",
            ["MotionBlurStrength"] = "0.000000"
        })
    };

    public List<FiveMCacheItem> CreateCacheItems()
    {
        return new List<FiveMCacheItem>
        {
            new()
            {
                Id = "cache",
                FolderName = "cache",
                Title = "cache (ไฟล์แคชหลัก)",
                Description = "FiveM\\FiveM.app\\data\\cache · แก้บัค UI / เฟรมดรอป (ข้ามไฟล์ game/unconfirmed อัตโนมัติ)",
                FullPath = Path.Combine(FiveMDataPath, "cache"),
                IsEnabled = true
            },
            new()
            {
                Id = "server-cache",
                FolderName = "server-cache",
                Title = "server-cache (ไฟล์แมพ/สคริปต์เซิร์ฟ)",
                Description = "FiveM\\FiveM.app\\data\\server-cache · แก้แมพโหลดไม่ขึ้น / Texture หาย",
                FullPath = Path.Combine(FiveMDataPath, "server-cache"),
                IsEnabled = true
            },
            new()
            {
                Id = "server-cache-priv",
                FolderName = "server-cache-priv",
                Title = "server-cache-priv (แคชส่วนตัวเซิร์ฟ)",
                Description = "FiveM\\FiveM.app\\data\\server-cache-priv · ช่วยคืนพื้นที่ไดรฟ์ C: ได้มากที่สุด",
                FullPath = Path.Combine(FiveMDataPath, "server-cache-priv"),
                IsEnabled = true
            },
            new()
            {
                Id = "nui-storage",
                FolderName = "nui-storage",
                Title = "nui-storage (แคชเบราว์เซอร์/เมนูในเกม)",
                Description = "FiveM\\FiveM.app\\data\\nui-storage · แก้บัคเมนู/โทรศัพท์ในเมืองค้างหรือโหลดช้า",
                FullPath = Path.Combine(FiveMDataPath, "nui-storage"),
                IsEnabled = false
            }
        };
    }

    public async Task ScanCachesAsync(IEnumerable<FiveMCacheItem> items)
    {
        await Task.Run(() =>
        {
            foreach (var item in items)
            {
                item.Exists = Directory.Exists(item.FullPath);
                if (!item.Exists)
                {
                    item.SizeBytes = 0;
                    continue;
                }
                item.SizeBytes = ComputeCacheSize(item);
            }
        });
    }

    private static long ComputeCacheSize(FiveMCacheItem item)
    {
        long total = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(item.FullPath, "*", SearchOption.AllDirectories))
            {
                if (item.Id == "cache" && IsProtectedGameFile(item.FullPath, f))
                    continue;
                try { total += new FileInfo(f).Length; } catch { }
            }
        }
        catch { }
        return total;
    }

    public async Task<(long freedBytes, int skippedFiles)> CleanCachesAsync(IEnumerable<FiveMCacheItem> items)
    {
        return await Task.Run(() =>
        {
            long freed = 0;
            int skipped = 0;
            foreach (var item in items.Where(i => i.IsEnabled && Directory.Exists(i.FullPath)))
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(item.FullPath, "*", SearchOption.AllDirectories))
                    {
                        if (item.Id == "cache" && IsProtectedGameFile(item.FullPath, f))
                            continue;
                        try
                        {
                            long len = new FileInfo(f).Length;
                            File.Delete(f);
                            freed += len;
                        }
                        catch { skipped++; }
                    }
                    foreach (var d in Directory.EnumerateDirectories(item.FullPath, "*", SearchOption.AllDirectories)
                        .OrderByDescending(s => s.Length))
                    {
                        try
                        {
                            if (!Directory.EnumerateFileSystemEntries(d).Any())
                                Directory.Delete(d, false);
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return (freed, skipped);
        });
    }

    // Never touch FiveM's critical `game` folder inside `data\cache`
    private static bool IsProtectedGameFile(string root, string filePath)
    {
        string rel = Path.GetRelativePath(root, filePath);
        return rel.StartsWith("game" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public (bool ok, string msg) ApplyGraphicsPreset(FiveMGraphicsPreset preset, string? overridePath = null)
    {
        string xmlPath = overridePath ?? SettingsXmlPath;
        string bakPath = overridePath != null ? overridePath + ".kingpaswel.bak" : BackupXmlPath;
        try
        {
            string? dir = Path.GetDirectoryName(xmlPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            if (File.Exists(xmlPath) && !File.Exists(bakPath))
            {
                File.Copy(xmlPath, bakPath, overwrite: false);
            }

            XDocument doc;
            if (File.Exists(xmlPath))
            {
                doc = XDocument.Load(xmlPath);
            }
            else
            {
                doc = new XDocument(
                    new XDeclaration("1.0", "UTF-8", null),
                    new XElement("Settings",
                        new XElement("version", new XAttribute("value", "27")),
                        new XElement("graphics"),
                        new XElement("system")
                    ));
            }

            var settingsEl = doc.Root ?? new XElement("Settings");
            if (doc.Root == null) doc.Add(settingsEl);
            var gfxEl = settingsEl.Element("graphics");
            if (gfxEl == null)
            {
                gfxEl = new XElement("graphics");
                settingsEl.Add(gfxEl);
            }

            foreach (var kv in preset.GraphicsValues)
            {
                var node = gfxEl.Element(kv.Key);
                if (node == null)
                    gfxEl.Add(new XElement(kv.Key, new XAttribute("value", kv.Value)));
                else
                    node.SetAttributeValue("value", kv.Value);
            }

            doc.Save(xmlPath);
            return (true, AppSettingsService.T(
                $"ใช้พรีเซ็ตกราฟิก [{preset.Title}] เรียบร้อยแล้ว (สำรองไฟล์เดิมไว้ที่ .kingpaswel.bak)",
                $"Applied graphics preset [{preset.Title}] (original backed up as .kingpaswel.bak)"));
        }
        catch (Exception ex)
        {
            return (false, $"เปลี่ยนพรีเซ็ตไม่สำเร็จ: {ex.Message}");
        }
    }

    public (bool ok, string msg) RestoreGraphicsBackup(string? overridePath = null)
    {
        string xmlPath = overridePath ?? SettingsXmlPath;
        string bakPath = overridePath != null ? overridePath + ".kingpaswel.bak" : BackupXmlPath;
        try
        {
            if (!File.Exists(bakPath))
            {
                return (false, AppSettingsService.T(
                    "ยังไม่มีไฟล์สำรอง gta5_settings.kingpaswel.bak",
                    "No backup file (gta5_settings.kingpaswel.bak) found yet"));
            }
            File.Copy(bakPath, xmlPath, overwrite: true);
            return (true, AppSettingsService.T(
                "คืนค่า gta5_settings.xml เดิมจากไฟล์สำรองสำเร็จ",
                "Restored original gta5_settings.xml from backup"));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static string ExtractHost(string input)
    {
        string s = input.Trim();
        if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) s = s[7..];
        if (s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) s = s[8..];
        int slash = s.IndexOf('/');
        if (slash > 0) s = s[..slash];
        int colon = s.LastIndexOf(':');
        if (colon > 0 && int.TryParse(s[(colon + 1)..], out _))
            s = s[..colon];
        return s.Trim();
    }

    public async Task PingServerAsync(ServerPingEntry entry, int count = 4)
    {
        string host = ExtractHost(entry.Address);
        entry.IsTesting = true;
        entry.StatusText = "Testing...";
        entry.QualityColorHex = "#CBD5E1";

        await Task.Run(async () =>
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
                if (i < count - 1) await Task.Delay(100);
            }

            if (rtts.Count == 0)
            {
                entry.StatusText = "Timeout / Blocked ICMP";
                entry.QualityColorHex = "#EF4444";
            }
            else
            {
                double avg = rtts.Average();
                double jitter = 0;
                if (rtts.Count >= 2)
                {
                    double diff = 0;
                    for (int i = 1; i < rtts.Count; i++) diff += Math.Abs(rtts[i] - rtts[i - 1]);
                    jitter = diff / (rtts.Count - 1);
                }
                int loss = (int)Math.Round((count - rtts.Count) * 100.0 / count);
                entry.StatusText = $"{avg:0.0} ms · Jitter {jitter:0.0} ms · Loss {loss}%";
                entry.QualityColorHex = avg < 35 && loss == 0 ? "#4ADE80"
                    : avg < 85 && loss < 25 ? "#FFC14D"
                    : "#F87171";
            }
            entry.IsTesting = false;
        });
    }
}
