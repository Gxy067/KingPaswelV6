using System.Diagnostics;
using Microsoft.Win32;

namespace KingPaswel.Services;

/// <summary>
/// Quick pause/resume controller for Windows Update and Microsoft Store auto-downloads
/// so background updates don't cause ping spikes or CPU usage while gaming.
/// </summary>
public sealed class UpdatePauseService
{
    private const string WuUxKey = @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
    private const string StorePolKey = @"SOFTWARE\Policies\Microsoft\WindowsStore";

    public bool IsWindowsUpdatePaused()
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            using var key = root.OpenSubKey(WuUxKey, false);
            var expiryStr = key?.GetValue("PauseUpdatesExpiryTime")?.ToString();
            if (!string.IsNullOrWhiteSpace(expiryStr) && DateTime.TryParse(expiryStr, out var dt))
                return dt > DateTime.UtcNow;
        }
        catch { }
        return false;
    }

    public bool IsStoreAutoUpdatePaused()
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            using var key = root.OpenSubKey(StorePolKey, false);
            return key?.GetValue("AutoDownload") is int v && v == 2;
        }
        catch { }
        return false;
    }

    public (bool ok, string msg) SetWindowsUpdatePaused(bool pause)
    {
        if (!TweakEngine.IsAdministrator())
            return (false, AppSettingsService.T(
                "ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่อพัก Windows Update",
                "Please run KingPaswel as Administrator to pause Windows Update"));

        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            using var key = root.CreateSubKey(WuUxKey, true);
            if (key == null) return (false, "เปิด Registry UX\\Settings ไม่ได้");

            if (pause)
            {
                string start = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
                string expiry = DateTime.UtcNow.AddDays(7).ToString("yyyy-MM-ddTHH:mm:ssZ");
                key.SetValue("PauseUpdatesStartTime", start, RegistryValueKind.String);
                key.SetValue("PauseUpdatesExpiryTime", expiry, RegistryValueKind.String);
                key.SetValue("PauseFeatureUpdatesStartTime", start, RegistryValueKind.String);
                key.SetValue("PauseFeatureUpdatesEndTime", expiry, RegistryValueKind.String);
                key.SetValue("PauseQualityUpdatesStartTime", start, RegistryValueKind.String);
                key.SetValue("PauseQualityUpdatesEndTime", expiry, RegistryValueKind.String);

                RunCmd("sc stop wuauserv");
                RunCmd("sc stop BITS");
                RunCmd("sc stop DoSvc");
                return (true, AppSettingsService.T(
                    "พัก Windows Update ชั่วคราว 7 วันแล้ว (กันดึงเน็ต/CPU ตอนเล่นเกม)",
                    "Paused Windows Update for 7 days (prevents background bandwidth & CPU spikes)"));
            }
            else
            {
                foreach (var name in new[]
                {
                    "PauseUpdatesStartTime", "PauseUpdatesExpiryTime",
                    "PauseFeatureUpdatesStartTime", "PauseFeatureUpdatesEndTime",
                    "PauseQualityUpdatesStartTime", "PauseQualityUpdatesEndTime"
                })
                {
                    key.DeleteValue(name, false);
                }
                RunCmd("sc start wuauserv");
                return (true, AppSettingsService.T(
                    "เปิดใช้งาน Windows Update ตามปกติแล้ว",
                    "Resumed Windows Update back to normal"));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
        {
            return (false, AppSettingsService.T(
                "ต้องเปิดโปรแกรมแบบ Run as Administrator",
                "Run as Administrator required"));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public (bool ok, string msg) SetStoreAutoUpdatePaused(bool pause)
    {
        if (!TweakEngine.IsAdministrator())
            return (false, AppSettingsService.T(
                "ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่อพัก Microsoft Store",
                "Please run KingPaswel as Administrator to pause Microsoft Store"));

        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            using var key = root.CreateSubKey(StorePolKey, true);
            if (key == null) return (false, "เปิด Registry WindowsStore ไม่ได้");

            if (pause)
            {
                key.SetValue("AutoDownload", 2, RegistryValueKind.DWord); // 2 = Disable auto download/updates
                return (true, AppSettingsService.T(
                    "ปิดการอัปเดต Microsoft Store อัตโนมัติแล้ว",
                    "Paused Microsoft Store automatic app updates"));
            }
            else
            {
                key.DeleteValue("AutoDownload", false);
                return (true, AppSettingsService.T(
                    "เปิดการอัปเดต Microsoft Store ตามปกติแล้ว",
                    "Resumed Microsoft Store automatic app updates"));
            }
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static void RunCmd(string cmd)
    {
        try
        {
            var psi = new ProcessStartInfo("cmd.exe", $"/c {cmd}")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(5000);
        }
        catch { }
    }
}
