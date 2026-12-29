using System.Windows;
using System.Windows.Input;
using KingPaswel.Services;

namespace KingPaswel.Views;

/// <summary>
/// Themed confirmation modal shown before QUICK BOOST applies all safe tweaks.
/// </summary>
public partial class QuickBoostConfirmDialog : Window
{
    public string SummaryTitle => TxtTitle.Text;
    public string SummaryTweaks => TxtItemTweaks.Text;
    public bool ShowsAdminWarning => AdminWarnBorder.Visibility == Visibility.Visible;
    public bool ShouldCreateRestorePoint => ChkRestorePoint.IsChecked == true;
    public bool ShowsLowSpaceWarning => TxtLowSpaceWarn.Visibility == Visibility.Visible;

    public QuickBoostConfirmDialog(int pendingCount, int alreadyOnCount, int riskySkippedCount, int restartCount, bool isAdmin, double? systemFreeGb = null)
    {
        InitializeComponent();

        TxtTitle.Text = AppSettingsService.T(
            "ยืนยันการใช้งาน QUICK BOOST?",
            "Confirm QUICK BOOST?");

        TxtSubtitle.Text = AppSettingsService.T(
            "ระบบจะปรับตั้งค่าที่เหมาะสมและปลอดภัยทั้งหมดในคลิกเดียว",
            "Applies all recommended safe performance tweaks in one click");

        TxtSectionHeader.Text = AppSettingsService.T(
            "รายการที่จะดำเนินการ",
            "WHAT WILL BE APPLIED");

        TxtItemRestore.Text = AppSettingsService.T(
            isAdmin
                ? "System Restore Point — สร้างจุดย้อนคืนระบบอัตโนมัติก่อนปรับค่า"
                : "System Restore Point — ต้องใช้สิทธิ์ Admin เพื่อสร้างจุดย้อนคืน",
            isAdmin
                ? "System Restore Point — Create a safety restore point first"
                : "System Restore Point — Requires Admin rights to create");

        ChkRestorePoint.Content = AppSettingsService.T(
            "เตือนและสร้าง System Restore Point ก่อนเริ่มปรับค่า (แนะนำ)",
            "Create a System Restore Point before boosting (Recommended)");
        ChkRestorePoint.IsChecked = isAdmin;
        ChkRestorePoint.IsEnabled = isAdmin;

        if (systemFreeGb.HasValue && systemFreeGb.Value < 2.0)
        {
            TxtLowSpaceWarn.Text = AppSettingsService.T(
                $"⚠ พื้นที่ไดรฟ์ระบบ (C:) เหลือน้อย ({systemFreeGb.Value:0.00} GB) — Windows อาจสร้าง Restore Point ไม่สำเร็จ (ควรมีอย่างน้อย ~2 GB)",
                $"⚠ System drive (C:) is low on space ({systemFreeGb.Value:0.00} GB free) — Windows may fail to create a Restore Point (~2 GB recommended).");
            TxtLowSpaceWarn.Visibility = Visibility.Visible;
        }

        TxtItemTimer.Text = AppSettingsService.T(
            "Timer Resolution — ตั้งค่าความแม่นยำ 0.5 ms",
            "Timer Resolution — Force 0.5 ms precision");

        TxtItemTweaks.Text = AppSettingsService.T(
            $"ทวีคแนะนำที่ปลอดภัย — เปิดใหม่ {pendingCount} ค่า (เปิดอยู่แล้ว {alreadyOnCount} ค่า)",
            $"Safe recommended tweaks — {pendingCount} new ({alreadyOnCount} already ON)");

        TxtItemDns.Text = AppSettingsService.T(
            isAdmin
                ? "Multi-DNS Race — ทดสอบและสลับไป DNS ที่ Ping ต่ำสุด"
                : "Multi-DNS Race — ทดสอบและแนะนำ DNS ที่ Ping ต่ำสุด",
            isAdmin
                ? "Multi-DNS Race — Benchmark & switch to fastest DNS"
                : "Multi-DNS Race — Benchmark & recommend fastest DNS");

        TxtItemGame.Text = AppSettingsService.T(
            "Game Booster — เปิด Auto Boost และบูสต์เกมที่กำลังเปิดอยู่",
            "Game Booster — Enable Auto Boost & boost running games");

        TxtItemRam.Text = AppSettingsService.T(
            isAdmin
                ? "RAM Trim & Standby Purge — คืนแรมว่างและลด Micro-stutter"
                : "RAM Trim — คืนแรมว่างทันที (Standby Purge ต้องใช้ Admin)",
            isAdmin
                ? "RAM Trim & Standby Purge — Free RAM & cut micro-stutter"
                : "RAM Trim — Free memory now (Standby Purge needs Admin)");

        TxtSafetyNote.Text = AppSettingsService.T(
            $"ข้ามรายการที่มีความเสี่ยง (RISKY) จำนวน {riskySkippedCount} ค่า และสำรองค่าเดิมลง backup.json อัตโนมัติ — ย้อนกลับได้ทุกเมื่อด้วย SAFE RESET",
            $"Skips {riskySkippedCount} risky tweaks (RISKY) and backs up originals to backup.json automatically — revert anytime via SAFE RESET.");

        if (restartCount > 0)
        {
            TxtRestartNote.Text = AppSettingsService.T(
                $"• มี {restartCount} รายการที่อาจต้องรีสตาร์ตเครื่องเพื่อให้มีผลเต็มที่ (เช่น bcdedit / ไดรเวอร์ GPU)",
                $"• {restartCount} tweak(s) may require a restart for full effect (e.g. bcdedit / GPU driver).");
            TxtRestartNote.Visibility = Visibility.Visible;
        }

        if (!isAdmin)
        {
            TxtAdminWarn.Text = AppSettingsService.T(
                "⚠ ขณะนี้ไม่ได้เปิดด้วยสิทธิ์ Administrator — บางค่า HKLM / DNS / Standby Purge อาจถูกข้ามไป",
                "⚠ Running without Administrator rights — some HKLM / DNS / Standby Purge steps may be skipped.");
            AdminWarnBorder.Visibility = Visibility.Visible;
        }

        TxtHint.Text = AppSettingsService.T("กด Esc เพื่อยกเลิก", "Press Esc to cancel");
        BtnCancel.Content = AppSettingsService.T("ยกเลิก", "Cancel");
        BtnConfirm.Content = AppSettingsService.T("⚡ ยืนยันบูสต์", "⚡ Boost Now");
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void BtnConfirm_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
