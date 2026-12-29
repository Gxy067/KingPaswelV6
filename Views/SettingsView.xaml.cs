using System.Windows;
using System.Windows.Controls;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class SettingsView : UserControl
{
    public event Action? ExportRequested;
    public event Action? ImportRequested;
    public event Action<string>? LogMessage;

    public SettingsView()
    {
        InitializeComponent();
        RefreshSelectionVisuals();
    }

    public void RefreshSelectionVisuals()
    {
        string themeId = AppSettingsService.CurrentTheme.Id;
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

        TxtTitle.Text = AppSettingsService.T("ตั้งค่า & พรีเซ็ต", "Settings & Presets");
        TxtThemeHdr.Text = AppSettingsService.T("สีธีมโปรแกรม (Theme Accent)", "Theme Accent Color");
        TxtThemeSub.Text = AppSettingsService.T("เลือกสีธีมหลักของโปรแกรม (เปลี่ยนทันทีทั้งหน้าจอ)", "Choose the primary accent color (applies instantly)");
        TxtFontHdr.Text = AppSettingsService.T("ฟอนต์ภาษาไทย (Thai Font)", "Thai Font Style");
        TxtFontSub.Text = AppSettingsService.T("เลือกฟอนต์ไทยที่ชอบ — เปลี่ยนสดทันทีทั้งโปรแกรมโดยไม่ต้องรีสตาร์ต", "Pick your preferred Thai font — switches live across the app");
        TxtLangHdr.Text = AppSettingsService.T("ภาษา (Language)", "Language");
        TxtLangSub.Text = AppSettingsService.T("สลับภาษาเมนูและปุ่มควบคุมระหว่างไทยและอังกฤษ", "Switch UI menus and button labels between Thai and English");
        TxtPresetHdr.Text = AppSettingsService.T("ส่งออก / นำเข้าพรีเซ็ต (.json)", "Export / Import Preset (.json)");
        TxtPresetSub.Text = AppSettingsService.T("บันทึกชุดการตั้งค่าทั้งหมดของคุณเก็บไว้ หรือนำเข้าไฟล์ .json เพื่อแชร์กับเพื่อนได้ทันที", "Save all active tweak selections as JSON or import a shared preset");
        BtnExport.Content = AppSettingsService.T("Export Preset (.json)", "Export Preset (.json)");
        BtnImport.Content = AppSettingsService.T("Import Preset (.json)", "Import Preset (.json)");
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

    private void BtnExport_Click(object sender, RoutedEventArgs e) => ExportRequested?.Invoke();
    private void BtnImport_Click(object sender, RoutedEventArgs e) => ImportRequested?.Invoke();
}
