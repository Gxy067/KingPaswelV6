using System.IO;

namespace KingPaswel.Services;

/// <summary>
/// Manages Scheduled Auto-Clean (periodic safe temp cleanup or reminder)
/// and Low System Drive (C:) Free Space Alerts via Windows System Tray.
/// </summary>
public class AutoMaintenanceService
{
    private DateTime _lastLowDiskAlertUtc = DateTime.MinValue;
    private DateTime _lastCleanReminderUtc = DateTime.MinValue;

    public static double? GetSystemDriveFreeGb()
    {
        try
        {
            string root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var di = new DriveInfo(root);
            if (di.IsReady) return di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
        }
        catch { }
        return null;
    }

    public bool IsLowDisk(out double freeGb, out int thresholdGb)
    {
        thresholdGb = Math.Clamp(AppSettingsService.Current.LowDiskThresholdGb, 2, 100);
        freeGb = GetSystemDriveFreeGb() ?? 999.0;
        return AppSettingsService.Current.LowDiskAlertEnabled && freeGb < thresholdGb;
    }

    public bool ShouldFireLowDiskBalloon(out double freeGb, out int thresholdGb)
    {
        if (!IsLowDisk(out freeGb, out thresholdGb)) return false;
        if ((DateTime.UtcNow - _lastLowDiskAlertUtc).TotalMinutes < 30) return false;
        _lastLowDiskAlertUtc = DateTime.UtcNow;
        return true;
    }

    public bool IsAutoCleanDue(out double daysSinceLast, out int intervalDays)
    {
        intervalDays = Math.Clamp(AppSettingsService.Current.AutoCleanIntervalDays, 1, 90);
        daysSinceLast = 999.0;

        if (!AppSettingsService.Current.AutoCleanEnabled) return false;
        var raw = AppSettingsService.Current.LastAutoCleanUtc;
        if (string.IsNullOrWhiteSpace(raw)) return true;

        if (DateTime.TryParse(raw, null, System.Globalization.DateTimeStyles.RoundtripKind, out var lastDt))
        {
            daysSinceLast = Math.Max(0, (DateTime.UtcNow - lastDt.ToUniversalTime()).TotalDays);
            return daysSinceLast >= intervalDays;
        }
        return true;
    }

    public bool ShouldFireCleanReminder()
    {
        if (!IsAutoCleanDue(out _, out _)) return false;
        if ((DateTime.UtcNow - _lastCleanReminderUtc).TotalHours < 6) return false;
        _lastCleanReminderUtc = DateTime.UtcNow;
        return true;
    }

    public async Task<long> RunSafeScheduledCleanAsync(CleanupService cleanup)
    {
        var items = cleanup.CreateItems();
        foreach (var it in items)
            it.IsEnabled = it.Id is "temp" or "crash" or "thumb";

        long freed = await cleanup.CleanSelectedAsync(items);
        MarkCleanedNow();
        return freed;
    }

    public static void MarkCleanedNow()
    {
        AppSettingsService.Current.LastAutoCleanUtc = DateTime.UtcNow.ToString("O");
        AppSettingsService.Save();
    }

    public static string GetScheduleSummary()
    {
        var cfg = AppSettingsService.Current;
        if (!cfg.AutoCleanEnabled)
            return AppSettingsService.T("ปิดอยู่ — เปิดเพื่อตั้งเตือน/ล้าง Temp อัตโนมัติ", "Disabled — enable for periodic Temp cleanup");

        string mode = cfg.AutoCleanSilent
            ? AppSettingsService.T("ล้าง Temp อัตโนมัติ", "Auto-clean Temp")
            : AppSettingsService.T("แจ้งเตือนอย่างเดียว", "Reminder only");

        if (DateTime.TryParse(cfg.LastAutoCleanUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var lastDt))
        {
            var nextDt = lastDt.ToLocalTime().AddDays(Math.Clamp(cfg.AutoCleanIntervalDays, 1, 90));
            return AppSettingsService.T(
                $"{mode} ทุก {cfg.AutoCleanIntervalDays} วัน · ล่าสุด {lastDt.ToLocalTime():dd/MM HH:mm} · รอบถัดไป {nextDt:dd/MM HH:mm}",
                $"{mode} every {cfg.AutoCleanIntervalDays}d · Last {lastDt.ToLocalTime():dd/MM HH:mm} · Next {nextDt:dd/MM HH:mm}");
        }

        return AppSettingsService.T(
            $"{mode} ทุก {cfg.AutoCleanIntervalDays} วัน · ยังไม่เคยรันรอบแรก",
            $"{mode} every {cfg.AutoCleanIntervalDays}d · Never run yet");
    }
}
