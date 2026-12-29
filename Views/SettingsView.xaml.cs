using System.IO;
using System.Windows;
using System.Windows.Controls;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class SettingsView : UserControl
{
    private bool _initializing = true;
    private readonly StartupTaskService _startupTask = new();

    public event Action? ExportRequested;
    public event Action? ImportRequested;
    public event Action? OpenBackupsRequested;
    public event Action<bool>? CpuSensorToggled;
    public event Action<string>? LogMessage;

    public SettingsView()
    {
        InitializeComponent();
        RefreshSelectionVisuals();
        _initializing = false;
    }

    public void RefreshSelectionVisuals()
    {
        _initializing = true;
        var cur = AppSettingsService.Current;

        string themeId = AppSettingsService.CurrentTheme.Id;
        BtnThemeMono.Style = (Style)FindResource(themeId == "mono" ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnThemeAmber.Style = (Style)FindResource(themeId == "amber" ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnThemeAmd.Style = (Style)FindResource(themeId == "amd" ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnThemeNvidia.Style = (Style)FindResource(themeId == "nvidia" ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnThemeBlue.Style = (Style)FindResource(themeId == "blue" ? "PrimaryAmberButton" : "DarkGlassButton");

        bool en = AppSettingsService.IsEnglish;
        BtnLangTh.Style = (Style)FindResource(en ? "DarkGlassButton" : "PrimaryAmberButton");
        BtnLangEn.Style = (Style)FindResource(en ? "PrimaryAmberButton" : "DarkGlassButton");

        string fontId = AppSettingsService.CurrentFont.Id;
        BtnFontPrompt.Style = (Style)FindResource(fontId == "prompt" ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnFontChakra.Style = (Style)FindResource(fontId == "chakra" ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnFontMitr.Style = (Style)FindResource(fontId == "mitr" ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnFontIbm.Style = (Style)FindResource(fontId == "ibm" ? "PrimaryAmberButton" : "DarkGlassButton");

        // Glass & Background controls
        TglGlassMode.IsChecked = cur.GlassModeEnabled;
        TglKeepInTray.IsChecked = cur.KeepRunningInTray;
        TglAutoStart.IsChecked = _startupTask.IsEnabled();
        TglRestoreTimer.IsChecked = cur.AutoRestoreTimerOnStart;
        TglCpuSensor.IsChecked = cur.EnableCpuHardwareSensor;
        BtnInstallPawnIo.Visibility = CpuHardwareTempService.IsPawnIoInstalled() ? Visibility.Collapsed : Visibility.Visible;
        string bs = cur.GlassBlurStyle ?? "blur";
        BtnBlurNone.Style = (Style)FindResource(bs == "none" ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnBlurGlass.Style = (Style)FindResource(bs == "blur" ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnBlurAcrylic.Style = (Style)FindResource(bs == "acrylic" ? "PrimaryAmberButton" : "DarkGlassButton");

        int winPct = (int)Math.Clamp(Math.Round(cur.WindowOpacity * 100), 65, 100);
        SldWinOpacity.Value = winPct;
        TxtWinOpacityVal.Text = $"{winPct}%";

        int bgPct = (int)Math.Clamp(Math.Round(cur.CustomBgOpacity * 100), 5, 100);
        SldBgOpacity.Value = bgPct;
        TxtBgOpacityVal.Text = $"{bgPct}%";

        int bgBlur = (int)Math.Clamp(Math.Round(cur.CustomBgBlurRadius), 0, 30);
        SldBgBlur.Value = bgBlur;
        TxtBgBlurVal.Text = $"{bgBlur} px";

        bool fill = (cur.CustomBgStretch ?? "fill") == "fill";
        BtnStretchFill.Style = (Style)FindResource(fill ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnStretchFit.Style = (Style)FindResource(fill ? "DarkGlassButton" : "PrimaryAmberButton");

        TxtBgFile.Text = !string.IsNullOrWhiteSpace(cur.CustomBgPath) && File.Exists(cur.CustomBgPath)
            ? $"ไฟล์ปัจจุบัน: {Path.GetFileName(cur.CustomBgPath)}"
            : AppSettingsService.T("ยังไม่ได้เลือกภาพ (ใช้พื้นหลังสีธีมเริ่มต้น)", "No custom image selected (using theme gradient)");

        // Localized headers
        TxtTitle.Text = AppSettingsService.T("ตั้งค่า & พรีเซ็ต", "Settings & Presets");
        TxtThemeHdr.Text = AppSettingsService.T("สีธีมโปรแกรม (Theme Accent)", "Theme Accent Color");
        TxtThemeSub.Text = AppSettingsService.T("เลือกสีธีมหลักของโปรแกรม (เปลี่ยนทันทีทั้งหน้าจอ)", "Choose the primary accent color (applies instantly)");
        TxtGlassHdr.Text = AppSettingsService.T("Glass Mode & ภาพพื้นหลังส่วนตัว", "Glass Mode & Custom Background");
        TxtGlassSub.Text = AppSettingsService.T("ปรับความโปร่งใส / เบลอพื้นหลังหน้าต่าง หรือใส่ภาพพื้นหลังส่วนตัวให้ดูไม่ซ้ำใคร", "Adjust window transparency / blur or apply your own background image");
        TxtBlurStyleLbl.Text = AppSettingsService.T("เอฟเฟกต์เบลอ:", "Blur style:");
        TxtWinOpLbl.Text = AppSettingsService.T("ความทึบหน้าต่าง", "Window opacity");
        TxtBgHdr.Text = AppSettingsService.T("ภาพพื้นหลังส่วนตัว (Custom Background)", "Custom Background Image");
        TxtBgOpLbl.Text = AppSettingsService.T("ความชัดรูป", "Image opacity");
        TxtBgBlurLbl.Text = AppSettingsService.T("ความเบลอรูป", "Image blur");
        BtnStretchFill.Content = AppSettingsService.T("เต็มจอ", "Cover");
        BtnStretchFit.Content = AppSettingsService.T("พอดีกรอบ", "Fit");
        BtnPickBg.Content = AppSettingsService.T("เลือกรูป...", "Browse...");
        BtnClearBg.Content = AppSettingsService.T("ล้างรูป", "Clear");
        TxtFontHdr.Text = AppSettingsService.T("ฟอนต์ภาษาไทย (Thai Font)", "Thai Font Style");
        TxtFontSub.Text = AppSettingsService.T("เลือกฟอนต์ไทยที่ชอบ — เปลี่ยนสดทันทีทั้งโปรแกรมโดยไม่ต้องรีสตาร์ต", "Pick your preferred Thai font — switches live across the app");
        TxtLangHdr.Text = AppSettingsService.T("ภาษา (Language)", "Language");
        TxtLangSub.Text = AppSettingsService.T("สลับภาษาเมนูและปุ่มควบคุมระหว่างไทยและอังกฤษ", "Switch UI menus and button labels between Thai and English");
        TxtBgRunHdr.Text = AppSettingsService.T("ทำงานเบื้องหลัง & บังคับ Run as Administrator", "Background Tray & Forced Admin");
        TxtBgRunSub.Text = AppSettingsService.T(
            "แสดงไอคอน KingPaswel ใน System Tray ตลอดเวลา และย่อลงเบื้องหลังเมื่อกดปิด (X) · คลิกขวาที่ไอคอนเพื่อ Exit",
            "Keep KingPaswel icon in System Tray and minimize to background on close (X) · Right-click tray icon to Exit");
        TxtAutoStartHdr.Text = AppSettingsService.T(
            "รันพร้อม Windows อัตโนมัติ (แบบเงียบลง Tray)",
            "Start with Windows (Silent to System Tray)");
        TxtAutoStartSub.Text = AppSettingsService.T(
            "สร้าง Task Scheduler (High Privileges) เปิด KingPaswel อัตโนมัติตอนเข้าสู่ระบบโดยไม่เด้ง UAC",
            "Creates an elevated Task Scheduler logon entry (--minimized) with no UAC nag");
        TxtRestoreTimerHdr.Text = AppSettingsService.T(
            "คืนค่า Timer Resolution 0.5 ms อัตโนมัติเมื่อเปิดโปรแกรม",
            "Restore Timer Resolution 0.5 ms on Launch");
        TxtRestoreTimerSub.Text = AppSettingsService.T(
            "คงความแม่นยำ Timer 0.5 ms + ISLC Auto Purge ทำงานทันทีหลังรีสตาร์ตเครื่อง",
            "Automatically keeps 0.5 ms Timer & ISLC Auto Purge active after reboot");
        TxtCpuSensorHdr.Text = AppSettingsService.T("เซ็นเซอร์อุณหภูมิ CPU ในตัว (LibreHardwareMonitor)", "Embedded CPU Temp Sensor (LibreHardwareMonitor)");
        TxtCpuSensorSub.Text = AppSettingsService.T(
            "อ่านอุณหภูมิ CPU จริงมาแสดงตรงกลางวงล้อ · แนะนำปิดเมื่อเล่นเกมที่มี Anti-Cheat เข้ม (เช่น Valorant Vanguard)",
            "Reads real CPU Package/Core temp into the Radar center · Turn off when playing strict kernel anti-cheat games");
        BtnInstallPawnIo.Content = AppSettingsService.T("ติดตั้ง PawnIO", "Get PawnIO");
        TxtPresetHdr.Text = AppSettingsService.T("ส่งออก / นำเข้าพรีเซ็ต (.json)", "Export / Import Preset (.json)");
        TxtPresetSub.Text = AppSettingsService.T("บันทึกชุดการตั้งค่าทั้งหมดของคุณเก็บไว้ หรือนำเข้าไฟล์ .json เพื่อแชร์กับเพื่อนได้ทันที", "Save all active tweak selections as JSON or import a shared preset");
        BtnExport.Content = AppSettingsService.T("Export Preset (.json)", "Export Preset (.json)");
        BtnImport.Content = AppSettingsService.T("Import Preset (.json)", "Import Preset (.json)");
        BtnOpenBackups.Content = AppSettingsService.T("Backup & Restore Points →", "Backup & Restore Points →");
        _initializing = false;
    }

    public void ShowPresetStatus(string msg) => TxtPresetStatus.Text = msg;

    private void ThemeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string id) return;
        AppSettingsService.ApplyTheme(id);
        RefreshSelectionVisuals();
        LogMessage?.Invoke($"เปลี่ยนสีธีมเป็น {AppSettingsService.CurrentTheme.NameEn} แล้ว");
    }

    private void FontBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string id) return;
        AppSettingsService.ApplyFont(id);
        RefreshSelectionVisuals();
        LogMessage?.Invoke($"เปลี่ยนฟอนต์ภาษาไทยเป็น {AppSettingsService.CurrentFont.Label} แล้ว");
    }

    private void LangBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string lang) return;
        AppSettingsService.SetLanguage(lang);
        RefreshSelectionVisuals();
        LogMessage?.Invoke($"Language changed to {(lang == "en" ? "English" : "ภาษาไทย")}");
    }

    private void TglGlassMode_Click(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool on = TglGlassMode.IsChecked == true;
        AppSettingsService.Current.GlassModeEnabled = on;
        AppSettingsService.NotifyAppearanceChanged(true);
        LogMessage?.Invoke(on ? "เปิด Glass Mode (โปร่งใส/เบลอ) แล้ว" : "ปิด Glass Mode แล้ว");
    }

    private void BlurStyle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string style) return;
        AppSettingsService.Current.GlassBlurStyle = style;
        if (!AppSettingsService.Current.GlassModeEnabled && style != "none")
            AppSettingsService.Current.GlassModeEnabled = true;
        AppSettingsService.NotifyAppearanceChanged(true);
        RefreshSelectionVisuals();
        LogMessage?.Invoke($"เปลี่ยนเอฟเฟกต์เบลอหน้าต่างเป็น {style.ToUpperInvariant()}");
    }

    private void SldWinOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing || TxtWinOpacityVal == null) return;
        int pct = (int)Math.Round(e.NewValue);
        TxtWinOpacityVal.Text = $"{pct}%";
        AppSettingsService.Current.WindowOpacity = pct / 100.0;
        AppSettingsService.NotifyAppearanceChanged(true);
    }

    private void SldBgOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing || TxtBgOpacityVal == null) return;
        int pct = (int)Math.Round(e.NewValue);
        TxtBgOpacityVal.Text = $"{pct}%";
        AppSettingsService.Current.CustomBgOpacity = pct / 100.0;
        AppSettingsService.NotifyAppearanceChanged(true);
    }

    private void SldBgBlur_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing || TxtBgBlurVal == null) return;
        int px = (int)Math.Round(e.NewValue);
        TxtBgBlurVal.Text = $"{px} px";
        AppSettingsService.Current.CustomBgBlurRadius = px;
        AppSettingsService.NotifyAppearanceChanged(true);
    }

    private void StretchBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string st) return;
        AppSettingsService.Current.CustomBgStretch = st;
        AppSettingsService.NotifyAppearanceChanged(true);
        RefreshSelectionVisuals();
    }

    private void BtnPickBg_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "เลือกภาพพื้นหลัง (Custom Background)",
            Filter = "Images (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            string saved = AppSettingsService.SaveCustomBackgroundCopy(dlg.FileName);
            RefreshSelectionVisuals();
            LogMessage?.Invoke($"ตั้งภาพพื้นหลังแล้ว: {Path.GetFileName(saved)}");
        }
        catch (Exception ex)
        {
            LogMessage?.Invoke($"โหลดภาพพื้นหลังไม่สำเร็จ: {ex.Message}");
        }
    }

    private void BtnClearBg_Click(object sender, RoutedEventArgs e)
    {
        AppSettingsService.ClearCustomBackground();
        RefreshSelectionVisuals();
        LogMessage?.Invoke("ล้างภาพพื้นหลังแล้ว (กลับใช้สีธีมเริ่มต้น)");
    }

    private void TglKeepInTray_Click(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool on = TglKeepInTray.IsChecked == true;
        AppSettingsService.Current.KeepRunningInTray = on;
        AppSettingsService.Save();
        LogMessage?.Invoke(on
            ? "เปิดโหมดทำงานเบื้องหลังใน System Tray เมื่อกดปิด (X)"
            : "ปิดโหมดย่อลง Tray (กด X จะปิดโปรแกรมทันที)");
    }

    private void TglAutoStart_Click(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool want = TglAutoStart.IsChecked == true;
        var (ok, msg) = _startupTask.SetEnabled(want);
        if (!ok) TglAutoStart.IsChecked = !want;
        LogMessage?.Invoke(msg);
    }

    private void TglRestoreTimer_Click(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool on = TglRestoreTimer.IsChecked == true;
        AppSettingsService.Current.AutoRestoreTimerOnStart = on;
        AppSettingsService.Save();
        LogMessage?.Invoke(on
            ? "เปิดคืนค่า Timer Resolution 0.5 ms อัตโนมัติเมื่อเปิดโปรแกรมแล้ว"
            : "ปิดคืนค่า Timer Resolution อัตโนมัติเมื่อเปิดโปรแกรมแล้ว");
    }

    public void SetCpuSensorStatus(string status) => TxtCpuSensorStatus.Text = status;

    private void TglCpuSensor_Click(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool on = TglCpuSensor.IsChecked == true;
        AppSettingsService.Current.EnableCpuHardwareSensor = on;
        AppSettingsService.Save();
        CpuSensorToggled?.Invoke(on);
        LogMessage?.Invoke(on
            ? AppSettingsService.T("เปิดเซ็นเซอร์อุณหภูมิ CPU (LibreHardwareMonitor) แล้ว", "Enabled embedded CPU temp sensor")
            : AppSettingsService.T("ปิดเซ็นเซอร์อุณหภูมิ CPU แล้ว (ปลอดภัยสูงสุดสำหรับ Anti-Cheat)", "Disabled embedded CPU temp sensor"));
    }

    private void BtnInstallPawnIo_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://pawnio.eu/") { UseShellExecute = true });
            LogMessage?.Invoke("เปิดหน้าดาวน์โหลด PawnIO (https://pawnio.eu/) แล้ว");
        }
        catch (Exception ex)
        {
            LogMessage?.Invoke($"เปิดหน้าดาวน์โหลด PawnIO ไม่สำเร็จ: {ex.Message}");
        }
    }

    private void BtnExport_Click(object sender, RoutedEventArgs e) => ExportRequested?.Invoke();
    private void BtnImport_Click(object sender, RoutedEventArgs e) => ImportRequested?.Invoke();
    private void BtnOpenBackups_Click(object sender, RoutedEventArgs e) => OpenBackupsRequested?.Invoke();
}
