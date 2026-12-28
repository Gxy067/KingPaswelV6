using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace KingPaswel.Services;

public record AccentTheme(string Id, string NameTh, string NameEn, Color Main, Color Light, Color Dark, Color CardTint, Color BorderTint);

public class AppSettingsData
{
    public string ThemeId { get; set; } = "amber";
    public string Language { get; set; } = "th";
    public bool AutoGameBoost { get; set; } = true;
}

public class PresetFile
{
    public string App { get; set; } = "KingPaswel";
    public string Version { get; set; } = "2.3.0";
    public string CreatedAt { get; set; } = "";
    public string ThemeId { get; set; } = "amber";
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
        new("amber", "ทองอำพัน (ค่าเริ่มต้น)", "Amber Gold (Default)",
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

    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KingPaswel", "settings.json");

    public static AppSettingsData Current { get; private set; } = Load();
    public static AccentTheme CurrentTheme { get; private set; } = Themes[0];
    public static bool IsEnglish => string.Equals(Current.Language, "en", StringComparison.OrdinalIgnoreCase);

    public static event Action? ThemeOrLanguageChanged;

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
            res["AmberBrush"] = new SolidColorBrush(theme.Main);
            res["AmberSoftBrush"] = new SolidColorBrush(Color.FromArgb(0x26, theme.Main.R, theme.Main.G, theme.Main.B));
            res["AmberGradient"] = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new(theme.Light, 0.0),
                    new(theme.Main, 0.55),
                    new(theme.Dark, 1.0)
                },
                new Point(0, 0), new Point(1, 1));
            res["AmberCardGlow"] = new LinearGradientBrush(
                theme.CardTint,
                Color.FromRgb(0x12, 0x12, 0x18),
                new Point(0, 0), new Point(1, 0));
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
