using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace KingPaswel.Services;

public record AccentTheme(string Id, string NameTh, string NameEn, Color Main, Color Light, Color Dark, Color CardTint, Color BorderTint);
public record ThaiFontPreset(string Id, string Label, string FamilySpec, string DisplaySpec);

public class SavedGameServer
{
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
}

public class AppSettingsData
{
    public string ThemeId { get; set; } = "mono";
    public string ActiveProfile { get; set; } = "esports";
    public string Language { get; set; } = "th";
    public string FontId { get; set; } = "prompt";
    public bool AutoGameBoost { get; set; } = true;
    public string FiveMPriority { get; set; } = "High";
    public long FiveMAffinityMask { get; set; } = 0; // 0 = All cores
    public bool FiveMAutoApply { get; set; } = false;
    public bool FiveMIncludeSubProcs { get; set; } = false;
    public bool StandbyAutoPurge { get; set; } = false;
    public int StandbyThresholdMb { get; set; } = 2048;
    // Scheduled Auto-Clean & Low Disk Alert (v3.7.0)
    public bool AutoCleanEnabled { get; set; } = false;
    public bool AutoCleanSilent { get; set; } = true;
    public int AutoCleanIntervalDays { get; set; } = 7;
    public string LastAutoCleanUtc { get; set; } = "";
    public bool LowDiskAlertEnabled { get; set; } = true;
    public int LowDiskThresholdGb { get; set; } = 10;
    public bool KeepRunningInTray { get; set; } = true;
    public bool AutoRestoreTimerOnStart { get; set; } = false;
    public bool PerGameProfilesEnabled { get; set; } = true;
    public bool EnableCpuHardwareSensor { get; set; } = true;
    public List<GameProfileRule> GameProfiles { get; set; } = GameProfileService.CreateDefaultRules();
    // Glass Mode & Custom Background (v2.7.0)
    public bool GlassModeEnabled { get; set; } = false;
    public double WindowOpacity { get; set; } = 0.94;
    public string GlassBlurStyle { get; set; } = "blur"; // none | blur | acrylic
    public string CustomBgPath { get; set; } = "";
    public double CustomBgOpacity { get; set; } = 0.32;
    public double CustomBgBlurRadius { get; set; } = 6.0;
    public string CustomBgStretch { get; set; } = "fill"; // fill | uniform
    public List<SavedGameServer> SavedServers { get; set; } = new()
    {
        new() { Name = "Cloudflare DNS (Ref)", Address = "1.1.1.1" },
        new() { Name = "Google DNS (Ref)", Address = "8.8.8.8" }
    };
}

public class PresetFile
{
    public string App { get; set; } = "KingPaswel";
    public string Version { get; set; } = "2.3.0";
    public string CreatedAt { get; set; } = "";
    public string ThemeId { get; set; } = "mono";
    public string Language { get; set; } = "th";
    public List<string> EnabledTweakIds { get; set; } = new();
}

/// <summary>
/// Persists user Theme Accent &amp; Language (TH/EN), updates WPF resource brushes live,
/// and handles Export / Import of tweak presets (.json).
/// </summary>
public static class AppSettingsService
{
    public static readonly IReadOnlyList<AccentTheme> Themes = new List<AccentTheme>
    {
        new("mono", "ขาวดำ (Monochrome)", "Mono B&W (Default)",
            Color.FromRgb(0xF1, 0xF5, 0xF9), Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0x94, 0xA3, 0xB8),
            Color.FromRgb(0x16, 0x17, 0x1C), Color.FromRgb(0x52, 0x58, 0x66)),
        new("amber", "ทองอำพัน", "Amber Gold",
            Color.FromRgb(0xFF, 0x9F, 0x1A), Color.FromRgb(0xFF, 0xC1, 0x4D), Color.FromRgb(0xE6, 0x7E, 0x00),
            Color.FromRgb(0x22, 0x19, 0x0B), Color.FromRgb(0x76, 0x50, 0x16)),
        new("amd", "แดง AMD Radeon", "AMD Radeon Red",
            Color.FromRgb(0xEF, 0x44, 0x44), Color.FromRgb(0xF8, 0x71, 0x71), Color.FromRgb(0xB9, 0x1C, 0x1C),
            Color.FromRgb(0x24, 0x10, 0x12), Color.FromRgb(0x7F, 0x22, 0x22)),
        new("nvidia", "เขียว NVIDIA GeForce", "NVIDIA GeForce Green",
            Color.FromRgb(0x76, 0xB9, 0x00), Color.FromRgb(0xA3, 0xE6, 0x35), Color.FromRgb(0x4D, 0x7C, 0x0F),
            Color.FromRgb(0x16, 0x22, 0x0A), Color.FromRgb(0x4A, 0x72, 0x12)),
        new("blue", "ฟ้า Cyber Blue", "Cyber Blue",
            Color.FromRgb(0x38, 0xBD, 0xF8), Color.FromRgb(0x7D, 0xD3, 0xFC), Color.FromRgb(0x02, 0x84, 0xC7),
            Color.FromRgb(0x0D, 0x1E, 0x2B), Color.FromRgb(0x1D, 0x5C, 0x7D))
    };

    public static readonly IReadOnlyList<ThaiFontPreset> Fonts = new List<ThaiFontPreset>
    {
        new("prompt", "Prompt (แนะนำ · สวยทันสมัย)",
            "/KingPaswel;component/Assets/Fonts/#Prompt, Segoe UI",
            "/KingPaswel;component/Assets/Fonts/#Prompt, /KingPaswel;component/Assets/Fonts/#Kanit, Segoe UI"),
        new("chakra", "Chakra Petch (เกมมิ่งเท่ๆ)",
            "/KingPaswel;component/Assets/Fonts/#Chakra Petch, Segoe UI",
            "/KingPaswel;component/Assets/Fonts/#Chakra Petch, Segoe UI"),
        new("mitr", "Mitr (โค้งมนละมุน)",
            "/KingPaswel;component/Assets/Fonts/#Mitr, Segoe UI",
            "/KingPaswel;component/Assets/Fonts/#Mitr, Segoe UI"),
        new("ibm", "IBM Plex Sans Thai (คลีน)",
            "/KingPaswel;component/Assets/Fonts/#IBM Plex Sans Thai, Segoe UI",
            "/KingPaswel;component/Assets/Fonts/#Kanit, /KingPaswel;component/Assets/Fonts/#IBM Plex Sans Thai, Segoe UI")
    };

    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KingPaswel", "settings.json");

    public static AppSettingsData Current { get; private set; } = Load();
    public static AccentTheme CurrentTheme { get; private set; } = Themes[0];
    public static ThaiFontPreset CurrentFont { get; private set; } = Fonts[0];
    public static bool IsEnglish => string.Equals(Current.Language, "en", StringComparison.OrdinalIgnoreCase);

    public static event Action? ThemeOrLanguageChanged;
    public static event Action? AppearanceChanged;

    public static void NotifyAppearanceChanged(bool save = true)
    {
        if (save) Save();
        AppearanceChanged?.Invoke();
    }

    public static string SaveCustomBackgroundCopy(string sourcePath)
    {
        var dir = Path.GetDirectoryName(SettingsPath)!;
        Directory.CreateDirectory(dir);
        string ext = Path.GetExtension(sourcePath);
        if (string.IsNullOrWhiteSpace(ext)) ext = ".png";
        foreach (var old in Directory.GetFiles(dir, "custom_bg.*"))
        {
            try { File.Delete(old); } catch { }
        }
        string dest = Path.Combine(dir, "custom_bg" + ext.ToLowerInvariant());
        File.Copy(sourcePath, dest, overwrite: true);
        Current.CustomBgPath = dest;
        NotifyAppearanceChanged(true);
        return dest;
    }

    public static void ClearCustomBackground()
    {
        var dir = Path.GetDirectoryName(SettingsPath)!;
        if (Directory.Exists(dir))
        {
            foreach (var old in Directory.GetFiles(dir, "custom_bg.*"))
            {
                try { File.Delete(old); } catch { }
            }
        }
        Current.CustomBgPath = "";
        NotifyAppearanceChanged(true);
    }

    public static string T(string th, string en) => IsEnglish ? en : th;

    public static AppSettingsData Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var data = JsonSerializer.Deserialize<AppSettingsData>(json);
                if (data != null) return data;
            }
        }
        catch { }
        return new AppSettingsData();
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static void ApplyTheme(string themeId, bool save = true, bool raiseEvent = true)
    {
        var theme = Themes.FirstOrDefault(t => t.Id.Equals(themeId, StringComparison.OrdinalIgnoreCase)) ?? Themes[0];
        CurrentTheme = theme;
        Current.ThemeId = theme.Id;

        var res = Application.Current?.Resources;
        if (res != null)
        {
            var m = theme.Main;
            var l = theme.Light;
            var d = theme.Dark;
            var ct = theme.CardTint;
            var bt = theme.BorderTint;

            // Core accent color & solid brushes
            res["AmberColor"] = m;
            res["AmberLightColor"] = l;
            res["AmberBrush"] = new SolidColorBrush(m);
            res["AmberLightBrush"] = new SolidColorBrush(l);
            res["AmberSoftBrush"] = new SolidColorBrush(Color.FromArgb(0x26, m.R, m.G, m.B));
            res["AmberHaloBrush"] = new SolidColorBrush(Color.FromArgb(0x2E, m.R, m.G, m.B));

            // Tinted dark card / badge backgrounds & borders
            res["AmberTintBgBrush"] = new SolidColorBrush(ct);
            res["AmberTintBorderBrush"] = new SolidColorBrush(bt);
            res["AmberSubtleBorderBrush"] = new SolidColorBrush(Color.FromArgb(0x66, m.R, m.G, m.B));

            // Main gradient (buttons, toggles, progress bars, indicators)
            res["AmberGradient"] = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new(l, 0.0),
                    new(m, 0.55),
                    new(d, 1.0)
                },
                new Point(0, 0), new Point(1, 1));

            // Active card subtle glow gradient
            res["AmberCardGlow"] = new LinearGradientBrush(
                ct,
                Color.FromRgb(0x12, 0x12, 0x18),
                new Point(0, 0), new Point(1, 0));

            // Hero banner / Discord / Reduce Memory card gradient
            res["AmberHeroBg"] = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new(Color.FromArgb(0xD8, ct.R, ct.G, ct.B), 0.0),
                    new(Color.FromRgb(0x10, 0x11, 0x18), 0.50),
                    new(Color.FromRgb(0x0D, 0x0E, 0x14), 1.0)
                },
                new Point(0, 0), new Point(1, 0.4));

            // Outer window ambient top gradient
            res["TopShellBg"] = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new(Color.FromRgb((byte)(ct.R * 0.72), (byte)(ct.G * 0.72), (byte)(ct.B * 0.72)), 0.0),
                    new(Color.FromRgb(0x0B, 0x0C, 0x11), 0.28),
                    new(Color.FromRgb(0x07, 0x07, 0x09), 1.0)
                },
                new Point(0.5, 0), new Point(0.5, 1));

            // Spotlight radial brush
            res["SpotlightBrush"] = new RadialGradientBrush(
                new GradientStopCollection
                {
                    new(Color.FromArgb(0x22, m.R, m.G, m.B), 0.0),
                    new(Color.FromArgb(0x0C, m.R, m.G, m.B), 0.45),
                    new(Color.FromArgb(0x00, m.R, m.G, m.B), 1.0)
                });
        }

        if (save) Save();
        if (raiseEvent) ThemeOrLanguageChanged?.Invoke();
    }

    public static void ApplyFont(string fontId, bool save = true, bool raiseEvent = true)
    {
        var preset = Fonts.FirstOrDefault(f => f.Id.Equals(fontId, StringComparison.OrdinalIgnoreCase)) ?? Fonts[0];
        CurrentFont = preset;
        Current.FontId = preset.Id;

        var res = Application.Current?.Resources;
        if (res != null)
        {
            // Prefer XAML-parsed FontFamily objects from Theme.xaml (guaranteed pack:// BaseUri)
            if (res[$"UiFont_{preset.Id}"] is FontFamily uiFf)
                res["UiFont"] = uiFf;
            else
                res["UiFont"] = new FontFamily(new Uri("pack://application:,,,/KingPaswel;component/"), preset.FamilySpec.Replace("/KingPaswel;component/", ""));

            if (res[$"DisplayFont_{preset.Id}"] is FontFamily dispFf)
                res["DisplayFont"] = dispFf;
            else
                res["DisplayFont"] = new FontFamily(new Uri("pack://application:,,,/KingPaswel;component/"), preset.DisplaySpec.Replace("/KingPaswel;component/", ""));
        }

        if (save) Save();
        if (raiseEvent) ThemeOrLanguageChanged?.Invoke();
    }

    public static void SetLanguage(string lang, bool save = true, bool raiseEvent = true)
    {
        Current.Language = lang.Equals("en", StringComparison.OrdinalIgnoreCase) ? "en" : "th";
        if (save) Save();
        if (raiseEvent) ThemeOrLanguageChanged?.Invoke();
    }

    public static void ExportPreset(string filePath, IEnumerable<string> enabledTweakIds)
    {
        var preset = new PresetFile
        {
            CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            ThemeId = Current.ThemeId,
            Language = Current.Language,
            EnabledTweakIds = enabledTweakIds.Distinct().OrderBy(s => s).ToList()
        };
        File.WriteAllText(filePath, JsonSerializer.Serialize(preset, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static PresetFile? ImportPreset(string filePath)
    {
        var json = File.ReadAllText(filePath);
        return JsonSerializer.Deserialize<PresetFile>(json);
    }
}
