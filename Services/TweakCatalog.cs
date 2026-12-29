using KingPaswel.Models;
using Microsoft.Win32;

namespace KingPaswel.Services;

public static class TweakCatalog
{
    // Crisp monochrome vector icon paths (24x24 viewbox)
    public const string IconBolt = "M13 2L3 14h7l-1 8 10-12h-7l1-8z";
    public const string IconPriority = "M4 17l5-5 4 4 7-9M15 7h5v5";
    public const string IconMouse = "M12 2a7 7 0 00-7 7v6a7 7 0 0014 0V9a7 7 0 00-7-7zm0 4v4";
    public const string IconKeyboard = "M3 6h18a2 2 0 012 2v8a2 2 0 01-2 2H3a2 2 0 01-2-2V8a2 2 0 012-2zm3 3h2m3 0h2m3 0h2M6 12h2m3 0h2m3 0h2M7 15h10";
    public const string IconNetwork = "M12 2a10 10 0 100 20 10 10 0 000-20zM2 12h20M12 2a15.3 15.3 0 014 10 15.3 15.3 0 01-4 10 15.3 15.3 0 01-4-10 15.3 15.3 0 014-10z";
    public const string IconNic = "M4 6h16v10H4zM8 20h8M12 16v4";
    public const string IconGame = "M6 11h4M8 9v4M15 10h.01M17 12h.01M5 7h14a4 4 0 014 4v3a3 3 0 01-5.12 2.12L15 14H9l-2.88 2.12A3 3 0 011 14v-3a4 4 0 014-4z";
    public const string IconSliders = "M4 7h10M18 7h2M14 5v4M4 17h4M12 17h8M8 15v4M4 12h16";
    public const string IconBuffer = "M4 12h3l2-5 4 10 2-5h5";
    public const string IconChip = "M9 3v2m6-2v2M9 19v2m6-2v2M3 9h2m-2 6h2m14-6h2m-2 6h2M7 7h10v10H7z";
    public const string IconGpu = "M3 7h18v10H3zM7 11h4v2H7zM15 12h2";
    public const string IconMoon = "M21 12.79A9 9 0 1111.21 3 7 7 0 0021 12.79z";
    public const string IconTimer = "M12 2a10 10 0 100 20 10 10 0 000-20zm0 5v5l3 3";
    public const string IconLock = "M5 11h14v10H5zM8 11V7a4 4 0 018 0v4";
    public const string IconShield = "M12 2l8 4v6c0 5.5-3.8 10.7-8 12-4.2-1.3-8-6.5-8-12V6l8-4z";
    public const string IconLogs = "M4 5h16v14H4zM8 9h8M8 13h8M8 17h5";
    public const string IconUsb = "M12 3v14m0-14l-3 3m3-3l3 3M9 13l3 3 3-3M12 17a2 2 0 100 4 2 2 0 000-4z";

    private static TweakItem Reg(string id, string title, string desc, RegistryHive hive, string subKey, string valueName,
        RegistryValueKind kind, object onVal, object? offVal, bool deleteOnOff = false, string? detailLabel = null, bool requireRestart = false)
    {
        return new TweakItem
        {
            Id = id,
            Title = title,
            Description = desc,
            DetailLabel = detailLabel ?? valueName,
            Kind = TweakActionKind.Registry,
            RequireRestart = requireRestart,
            RegistryOps = new List<RegistryOp>
            {
                new()
                {
                    Hive = hive,
                    SubKey = subKey,
                    ValueName = valueName,
                    Kind = kind,
                    EnabledValue = onVal,
                    DisabledValue = offVal,
                    DeleteOnDisable = deleteOnOff
                }
            }
        };
    }

    private static TweakItem PowerSub(string id, string title, string desc, string subGuid, string setGuid, int onAc, int offAc)
    {
        return new TweakItem
        {
            Id = id,
            Title = title,
            Description = desc,
            DetailLabel = $"{subGuid} = {onAc}",
            Kind = TweakActionKind.PowerCfg,
            EnableCommand = $"powercfg /setacvalueindex SCHEME_CURRENT {subGuid} {setGuid} {onAc} && powercfg /setactive SCHEME_CURRENT",
            DisableCommand = $"powercfg /setacvalueindex SCHEME_CURRENT {subGuid} {setGuid} {offAc} && powercfg /setactive SCHEME_CURRENT"
        };
    }

    private static TweakItem NetCmd(string id, string title, string desc, string enableCmd, string disableCmd, string label = "netsh")
    {
        return new TweakItem
        {
            Id = id,
            Title = title,
            Description = desc,
            DetailLabel = label,
            Kind = TweakActionKind.Netsh,
            EnableCommand = enableCmd,
            DisableCommand = disableCmd
        };
    }

    private static TweakItem BcdCmd(string id, string title, string desc, string enableCmd, string disableCmd, string label = "bcdedit")
    {
        return new TweakItem
        {
            Id = id,
            Title = title,
            Description = desc,
            DetailLabel = label,
            Kind = TweakActionKind.BcdEdit,
            EnableCommand = enableCmd,
            DisableCommand = disableCmd,
            RequireRestart = true
        };
    }

    public static List<TweakPageModel> BuildAllPages()
    {
        return new List<TweakPageModel>
        {
            BuildCpuPage(),
            BuildMouseKeyboardPage(),
            BuildNetworkPage(),
            BuildNetTweakPage(),
            BuildNvidiaPage(),
            BuildAmdPage(),
            BuildPowerPlanPage(),
            BuildTimerPage(),
            BuildWindowsPage()
        };
    }

    public static (bool found, string subKey, string name, string driver) DetectAmdAdapter()
    {
        const string classRoot = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            using var disp = root.OpenSubKey(classRoot, false);
            if (disp != null)
            {
                foreach (var sub in disp.GetSubKeyNames())
                {
                    if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                    using var ad = disp.OpenSubKey(sub, false);
                    var desc = ad?.GetValue("DriverDesc")?.ToString() ?? "";
                    var prov = ad?.GetValue("ProviderName")?.ToString() ?? "";
                    if (desc.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
                        desc.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ||
                        prov.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase))
                    {
                        var drv = ad?.GetValue("DriverVersion")?.ToString() ?? "";
                        return (true, $@"{classRoot}\{sub}", desc.Trim(), drv.Trim());
                    }
                }
            }
        }
        catch { }
        return (false, $@"{classRoot}\0000", "AMD Radeon (ไม่พบการ์ดจอ)", "");
    }

    public static bool HasNvidiaAdapter()
    {
        const string classRoot = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            using var disp = root.OpenSubKey(classRoot, false);
            if (disp != null)
            {
                foreach (var sub in disp.GetSubKeyNames())
                {
                    if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                    using var ad = disp.OpenSubKey(sub, false);
                    var desc = ad?.GetValue("DriverDesc")?.ToString() ?? "";
                    var prov = ad?.GetValue("ProviderName")?.ToString() ?? "";
                    if (desc.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                        prov.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
        }
        catch { }
        return false;
    }

    /// <summary>
    /// Selects ALL best safe performance tweaks across every category for One-Click QUICK BOOST:
    /// skips IsRisky items (security/thermal safety), skips conflicting Low/Balanced alternatives,
    /// and applies AMD/NVIDIA profiles only when matching hardware is present.
    /// </summary>
    public static List<TweakItem> GetQuickBoostTargets(IEnumerable<TweakPageModel> pages)
    {
        bool hasAmd = DetectAmdAdapter().found;
        bool hasNvidia = HasNvidiaAdapter();
        var targets = new List<TweakItem>();

        foreach (var page in pages)
        {
            if (page.NavId == "amd" && !hasAmd) continue;
            if (page.NavId == "nvidia" && !hasNvidia) continue;

            foreach (var item in page.Sections.SelectMany(s => s.Groups).SelectMany(g => g.Items))
            {
                if (item.IsRisky) continue;
                if (item.Kind == TweakActionKind.InfoOnly) continue;

                // Resolve mutually exclusive groups to the single BEST performance choice
                if (item.IsMutuallyExclusive)
                {
                    if (item.Id is "plan_kingtry" or "amd_prof_esports" or "nv_er1")
                        targets.Add(item);
                    continue;
                }

                targets.Add(item);
            }
        }

        return targets;
    }

    private static TweakPageModel BuildAmdPage()
    {
        var (found, amdKey, gpuName, drvVer) = DetectAmdAdapter();
        string amdUmd = $@"{amdKey}\UMD";
        const string gfx = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
        const string dwm = @"SOFTWARE\Microsoft\Windows\Dwm";
        string shortId = amdKey.Split('\\').LastOrDefault() ?? "0000";
        string detectedLabel = found
            ? $"{gpuName} · Driver {drvVer} · Slot {shortId}"
            : "ไม่พบการ์ดจอ AMD ในระบบ (ค่าจะบันทึกเมื่อมีการ์ดจอ AMD)";

        // 01 PROFILES (mutually exclusive cards)
        var profGrp = new TweakGroup { Title = "AMD PROFILES", Subtitle = detectedLabel, HideHeaderCard = true, IsProfileCardGroup = true };

        var esports = new TweakItem
        {
            Id = "amd_prof_esports",
            Title = "KINGPASWEL AMD Esports",
            Description = "Low latency, ULPS off, Anti-Lag (แนะนำ)",
            SubtitleMeta = $"10 settings  {detectedLabel}",
            IconGeometry = IconBolt,
            IsMutuallyExclusive = true,
            Kind = TweakActionKind.Registry,
            DetailLabel = $"AMD Esports ({shortId})",
            RegistryOps = new()
            {
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdKey, ValueName = "EnableUlps", Kind = RegistryValueKind.DWord, EnabledValue = 0, DisabledValue = 1 },
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdKey, ValueName = "PP_SclkDeepSleepDisable", Kind = RegistryValueKind.DWord, EnabledValue = 1, DisabledValue = 0 },
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdKey, ValueName = "EnableAspmL0s", Kind = RegistryValueKind.DWord, EnabledValue = 0, DisabledValue = 1 },
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdKey, ValueName = "EnableAspmL1", Kind = RegistryValueKind.DWord, EnabledValue = 0, DisabledValue = 1 },
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdKey, ValueName = "KMD_DeLagEnabled", Kind = RegistryValueKind.DWord, EnabledValue = 1, DisabledValue = 0 },
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdKey, ValueName = "KMD_FRTEnabled", Kind = RegistryValueKind.DWord, EnabledValue = 0, DisabledValue = 0 },
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdKey, ValueName = "StutterMode", Kind = RegistryValueKind.DWord, EnabledValue = 0, DisabledValue = 2 },
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdKey, ValueName = "DisableSAMUPowerGating", Kind = RegistryValueKind.DWord, EnabledValue = 1, DisabledValue = 0 },
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdUmd, ValueName = "ShaderCache", Kind = RegistryValueKind.Binary, EnabledValue = new byte[] { 0x32, 0x00 }, DisabledValue = new byte[] { 0x31, 0x00 } },
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdUmd, ValueName = "Main3D_DEF", Kind = RegistryValueKind.String, EnabledValue = "1", DisabledValue = "3" }
            }
        };

        var balanced = new TweakItem
        {
            Id = "amd_prof_balanced",
            Title = "KINGPASWEL AMD Balanced",
            Description = "Cooler & quieter, power saving on",
            SubtitleMeta = $"5 settings  {detectedLabel}",
            IconGeometry = IconMoon,
            IsMutuallyExclusive = true,
            Kind = TweakActionKind.Registry,
            DetailLabel = $"AMD Balanced ({shortId})",
            RegistryOps = new()
            {
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdKey, ValueName = "EnableUlps", Kind = RegistryValueKind.DWord, EnabledValue = 1, DisabledValue = 0 },
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdKey, ValueName = "PP_SclkDeepSleepDisable", Kind = RegistryValueKind.DWord, EnabledValue = 0, DisabledValue = 1 },
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdKey, ValueName = "KMD_DeLagEnabled", Kind = RegistryValueKind.DWord, EnabledValue = 0, DisabledValue = 1 },
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdKey, ValueName = "DisableSAMUPowerGating", Kind = RegistryValueKind.DWord, EnabledValue = 0, DisabledValue = 1 },
                new() { Hive = RegistryHive.LocalMachine, SubKey = amdUmd, ValueName = "Main3D_DEF", Kind = RegistryValueKind.String, EnabledValue = "3", DisabledValue = "1" }
            }
        };
        profGrp.Items.Add(esports);
        profGrp.Items.Add(balanced);

        // 02 POWER & CLOCKS
        var powerGrp = new TweakGroup
        {
            Title = "Power & Stability",
            Subtitle = "ULPS, Deep Sleep, Power Gating off",
            IconGeometry = IconBolt
        };
        powerGrp.Items.Add(Reg("amd_ulps", "EnableUlps", "ปิด Ultra Low Power State ลดกระตุกและจอดำบน AMD", RegistryHive.LocalMachine, amdKey, "EnableUlps", RegistryValueKind.DWord, 0, 1, false, $@"{shortId}\EnableUlps = 0", true));
        powerGrp.Items.Add(Reg("amd_deepsleep", "PP_SclkDeepSleepDisable", "ปิด Deep Sleep ของคล็อกการ์ดจอ ให้วิ่งนิ่งขึ้น", RegistryHive.LocalMachine, amdKey, "PP_SclkDeepSleepDisable", RegistryValueKind.DWord, 1, 0, false, $@"{shortId}\PP_SclkDeepSleepDisable = 1", true));
        powerGrp.Items.Add(Reg("amd_thermal", "PP_ThermalAutoThrottling", "ปิดการลดคล็อกอัตโนมัติตามอุณหภูมิ (ระวังความร้อน)", RegistryHive.LocalMachine, amdKey, "PP_ThermalAutoThrottlingEnable", RegistryValueKind.DWord, 0, 1, true, $@"{shortId}\PP_ThermalAutoThrottlingEnable = 0", true));
        powerGrp.Items.Last().IsRisky = true;
        powerGrp.Items.Add(Reg("amd_aspml0", "EnableAspmL0s", "ปิด PCIe ASPM L0s ลดความหน่วงสล็อตการ์ดจอ", RegistryHive.LocalMachine, amdKey, "EnableAspmL0s", RegistryValueKind.DWord, 0, 1, false, $@"{shortId}\EnableAspmL0s = 0", true));
        powerGrp.Items.Add(Reg("amd_aspml1", "EnableAspmL1", "ปิด PCIe ASPM L1 ไม่ให้การ์ดจอเข้าโหมดพักไฟ", RegistryHive.LocalMachine, amdKey, "EnableAspmL1", RegistryValueKind.DWord, 0, 1, false, $@"{shortId}\EnableAspmL1 = 0", true));
        powerGrp.Items.Add(Reg("amd_samu", "DisableSAMUPowerGating", "ปิด Power Gating ของ SAMU ลดอาการสะดุด", RegistryHive.LocalMachine, amdKey, "DisableSAMUPowerGating", RegistryValueKind.DWord, 1, 0, true, null, true));
        powerGrp.Items.Add(Reg("amd_uvdpg", "DisableUVDPowerGatingDynamic", "ปิด Power Gating ของ UVD (ตัวถอดรหัสวิดีโอ)", RegistryHive.LocalMachine, amdKey, "DisableUVDPowerGatingDynamic", RegistryValueKind.DWord, 1, 0, true, null, true));
        powerGrp.Items.Add(Reg("amd_vcepg", "DisableVCEPowerGating", "ปิด Power Gating ของ VCE (ตัวเข้ารหัสวิดีโอ)", RegistryHive.LocalMachine, amdKey, "DisableVCEPowerGating", RegistryValueKind.DWord, 1, 0, true, null, true));
        powerGrp.Items.Add(Reg("amd_uvdcg", "EnableUvdClockGating", "ปิด Clock Gating ของ UVD ให้คล็อกเสถียร", RegistryHive.LocalMachine, amdKey, "EnableUvdClockGating", RegistryValueKind.DWord, 0, 1, true, null, true));
        powerGrp.Items.Add(Reg("amd_vcecg", "EnableVceSwClockGating", "ปิด Software Clock Gating ของ VCE", RegistryHive.LocalMachine, amdKey, "EnableVceSwClockGating", RegistryValueKind.DWord, 0, 1, true, null, true));
        powerGrp.Items.Add(Reg("amd_dp", "DalDisableDpPowerDown", "ไม่ปิดไฟพอร์ต DisplayPort ตอนพักสัญญาณ", RegistryHive.LocalMachine, amdKey, "DalDisableDpPowerDown", RegistryValueKind.DWord, 1, 0, true, null, true));
        powerGrp.Items.Add(Reg("amd_stutter", "StutterMode", "ลดอาการ Micro-stutter ของไดรเวอร์ AMD", RegistryHive.LocalMachine, amdKey, "StutterMode", RegistryValueKind.DWord, 0, 2, true, null, true));

        // 03 LATENCY & DRIVER
        var latGrp = new TweakGroup
        {
            Title = "Radeon Tweaks",
            Subtitle = "Anti-Lag, Shader Cache & Flip Queue",
            IconGeometry = IconGpu
        };
        latGrp.Items.Add(Reg("amd_delag", "KMD_DeLagEnabled (Anti-Lag)", "เปิด Radeon Anti-Lag ลด input lag ในเกม", RegistryHive.LocalMachine, amdKey, "KMD_DeLagEnabled", RegistryValueKind.DWord, 1, 0, true, $@"{shortId}\KMD_DeLagEnabled = 1", true));
        latGrp.Items.Add(Reg("amd_frt", "KMD_FRTEnabled", "ปิดตัวจำกัดเฟรมระดับไดรเวอร์ (FRTC)", RegistryHive.LocalMachine, amdKey, "KMD_FRTEnabled", RegistryValueKind.DWord, 0, 1, false, $@"{shortId}\KMD_FRTEnabled = 0", true));
        latGrp.Items.Add(Reg("amd_preempt", "KMD_EnableComputePreemption", "ปิด Compute Preemption ลด frame-time spike", RegistryHive.LocalMachine, amdKey, "KMD_EnableComputePreemption", RegistryValueKind.DWord, 0, 1, true, null, true));
        latGrp.Items.Add(Reg("amd_dma", "DisableDMACopy", "ปิด DMA Copy Engine แก้อาการค้างบางเกม", RegistryHive.LocalMachine, amdKey, "DisableDMACopy", RegistryValueKind.DWord, 1, 0, true, null, true));
        latGrp.Items.Add(Reg("amd_blk", "DisableBlockWrite", "ปิด Block Write ของ GPU เพื่อความเข้ากันได้", RegistryHive.LocalMachine, amdKey, "DisableBlockWrite", RegistryValueKind.DWord, 0, 1, true, null, true));
        latGrp.Items.Add(Reg("amd_xfire", "EnableCrossFireAutoLink", "ปิด CrossFire Auto-Link (ไม่จำเป็นสำหรับการ์ดเดี่ยว)", RegistryHive.LocalMachine, amdKey, "EnableCrossFireAutoLink", RegistryValueKind.DWord, 0, 1, false, null, true));
        latGrp.Items.Add(Reg("amd_shader", "ShaderCache (UMD)", "บังคับเปิด AMD Shader Cache ลดกระตุกตอนโหลดฉาก", RegistryHive.LocalMachine, amdUmd, "ShaderCache", RegistryValueKind.Binary, new byte[] { 0x32, 0x00 }, new byte[] { 0x31, 0x00 }, true, @"UMD\ShaderCache = On (32 00)", true));
        latGrp.Items.Add(Reg("amd_flipq", "FlipQueueSize (UMD)", "ลดคิวเฟรมเหลือ 1 เฟรมเพื่อความไวสูงสุด", RegistryHive.LocalMachine, amdUmd, "FlipQueueSize", RegistryValueKind.Binary, new byte[] { 0x31, 0x00 }, new byte[] { 0x33, 0x00 }, true, @"UMD\FlipQueueSize = 1 (31 00)", true));
        latGrp.Items.Add(Reg("amd_tess", "Tessellation_OPTION (UMD)", "จำกัดระดับ Tessellation เพิ่ม FPS บางเกม", RegistryHive.LocalMachine, amdUmd, "Tessellation_OPTION", RegistryValueKind.Binary, new byte[] { 0x32, 0x00 }, new byte[] { 0x30, 0x00 }, true, @"UMD\Tessellation_OPTION = 2", true));
        latGrp.Items.Add(Reg("amd_main3d", "Main3D_DEF (Performance)", "ตั้งโหมด 3D เป็น High Performance แทน Quality", RegistryHive.LocalMachine, amdUmd, "Main3D_DEF", RegistryValueKind.String, "1", "3", false, @"UMD\Main3D_DEF = 1", true));

        // 04 DISPLAY & MPO
        var dispGrp = new TweakGroup
        {
            Title = "Display & MPO Fixes",
            Subtitle = "Flicker, timeout & HAGS tweaks",
            IconGeometry = IconNic
        };
        dispGrp.Items.Add(Reg("amd_mpo", "Disable MPO (OverlayTestMode)", "ปิด MPO แก้ปัญหาจอกระพริบ/จอขาว/กระตุกบน AMD", RegistryHive.LocalMachine, dwm, "OverlayTestMode", RegistryValueKind.DWord, 5, null, true, @"Dwm\OverlayTestMode = 5", true));
        dispGrp.Items.Add(Reg("amd_hags", "HwSchMode (HAGS)", "เปิด Hardware-accelerated GPU Scheduling", RegistryHive.LocalMachine, gfx, "HwSchMode", RegistryValueKind.DWord, 2, 1, false, @"GraphicsDrivers\HwSchMode = 2", true));
        dispGrp.Items.Add(Reg("amd_tdrdelay", "TdrDelay (8s)", "เพิ่มเวลารอป้องกันไดรเวอร์ AMD รีเซ็ต/เด้ง (Timeout)", RegistryHive.LocalMachine, gfx, "TdrDelay", RegistryValueKind.DWord, 8, null, true, @"GraphicsDrivers\TdrDelay = 8", true));
        dispGrp.Items.Add(Reg("amd_tdrlevel", "TdrLevel (ขั้นสูง)", "ปิด TDR recovery (ระวัง: หากค้างอาจต้องรีสตาร์ตเครื่อง)", RegistryHive.LocalMachine, gfx, "TdrLevel", RegistryValueKind.DWord, 0, 3, true, @"GraphicsDrivers\TdrLevel = 0", true));
        dispGrp.Items.Last().IsRisky = true;
        dispGrp.Items.Add(Reg("amd_surf", "SurfaceFormatReplacements", "ปิดการแทนที่ Surface Format เพื่อความเสถียรของสี", RegistryHive.LocalMachine, amdKey, "SurfaceFormatReplacements", RegistryValueKind.DWord, 0, 1, true, null, true));

        return new TweakPageModel
        {
            NavId = "amd",
            Eyebrow = "TWEAKS 06",
            Title = "AMD Radeon",
            Sections = new()
            {
                new TweakSection { Badge = "01", Title = "PROFILES", Subtitle = detectedLabel, StatusLabel = "Profiles", ShowSelectButton = false, Groups = new() { profGrp } },
                new TweakSection { Badge = "02", Title = "POWER & CLOCKS", Subtitle = "Disable sleep, stuttering and drops", StatusLabel = "Power & Clocks", Groups = new() { powerGrp } },
                new TweakSection { Badge = "03", Title = "LATENCY & DRIVER", Subtitle = "Radeon Anti-Lag, cache & queues", StatusLabel = "Latency & Driver", Groups = new() { latGrp } },
                new TweakSection { Badge = "04", Title = "DISPLAY & MPO", Subtitle = "Fix black screen, flicker & timeout", StatusLabel = "Display & MPO", Groups = new() { dispGrp } }
            }
        };
    }

    private static TweakPageModel BuildCpuPage()
    {
        const string mmcss = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
        const string games = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";
        const string prio = @"SYSTEM\CurrentControlSet\Control\PriorityControl";
        const string gameBar = @"SOFTWARE\Microsoft\GameBar";
        const string gameCfg = @"System\GameConfigStore";
        const string gameDvrPol = @"SOFTWARE\Policies\Microsoft\Windows\GameDVR";

        var perf = new TweakGroup
        {
            Title = "CPU Optimized",
            Subtitle = "Boost, parking, timer, Game Mode",
            IconGeometry = IconBolt
        };
        perf.Items.Add(PowerSub("cpu_cpmin", "Core parking min cores", "ให้ CPU เปิดใช้ทุกคอร์ตลอด ไม่พักคอร์", "SUB_PROCESSOR", "CPMINCORES", 100, 10));
        perf.Items.Add(PowerSub("cpu_cpmax", "Core parking max cores", "ให้ CPU ใช้ได้ครบทุกคอร์", "SUB_PROCESSOR", "CPMAXCORES", 100, 100));
        perf.Items.Add(PowerSub("cpu_boost", "Boost mode", "ให้ CPU เร่งความเร็วแบบเต็มที่", "SUB_PROCESSOR", "PERFBOOSTMODE", 2, 1));
        perf.Items.Add(PowerSub("cpu_minstate", "Min processor state", "ความเร็วต่ำสุดของ CPU ยิ่งสูงยิ่งไม่ลดรอบ...", "SUB_PROCESSOR", "PROCTHROTTLEMIN", 100, 5));
        perf.Items.Add(PowerSub("cpu_maxstate", "Max processor state", "ความเร็วสูงสุดของ CPU ที่ยอมให้ใช้", "SUB_PROCESSOR", "PROCTHROTTLEMAX", 100, 100));
        perf.Items.Add(PowerSub("cpu_epp", "Energy preference", "ให้ CPU เน้นแรงมากกว่าประหยัดไฟ", "SUB_PROCESSOR", "PERFEPP", 0, 50));
        perf.Items.Add(PowerSub("cpu_epp1", "Energy preference (class 1)", "ให้คอร์แรง (P-core) เน้นแรงมากกว่าประหยัด...", "SUB_PROCESSOR", "PERFEPP1", 0, 50));
        perf.Items.Add(PowerSub("cpu_boostpol", "Boost policy", "ระดับการเร่งความเร็วของ CPU", "SUB_PROCESSOR", "PERFBOOSTPOL", 100, 60));
        perf.Items.Add(PowerSub("cpu_duty", "Duty cycling", "ไม่ให้ CPU หยุดพักเป็นช่วงๆ เพื่อลดไฟ", "SUB_PROCESSOR", "PERFDUTYCYCLING", 0, 1));
        perf.Items.Add(PowerSub("cpu_auto", "Autonomous mode", "ให้ Windows คุมความเร็ว CPU แทนตัว CPU...", "SUB_PROCESSOR", "PERFAUTONOMOUS", 0, 1));
        perf.Items.Add(PowerSub("cpu_usb", "USB selective suspend", "ไม่ให้พอร์ต USB หลับ", "2a737441-1930-4402-8d77-b2bebba308a3", "48e6b7a6-50f5-4782-a5d4-53bb8f07e226", 0, 1));
        perf.Items.Add(PowerSub("cpu_pcie", "PCIe link power", "ไม่ให้สาย PCIe (การ์ดจอ, SSD) เข้าโหมดประ...", "SUB_PCIEXPRESS", "ASPM", 0, 2));
        perf.Items.Add(Reg("cpu_idlepol", "Device idle policy", "เน้นประสิทธิภาพของอุปกรณ์ตอนไม่ได้ใช้งาน", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "DeviceIdlePolicy", RegistryValueKind.DWord, 0, 1));
        perf.Items.Add(Reg("cpu_sysresp", "SystemResponsiveness", "เวลา CPU ที่กันไว้ให้งานเบื้องหลังตอนเล่นสื่อ...", RegistryHive.LocalMachine, mmcss, "SystemResponsiveness", RegistryValueKind.DWord, 0, 20));
        perf.Items.Add(Reg("cpu_netthr", "NetworkThrottlingIndex", "ไม่จำกัดความเร็วเน็ตระหว่างเล่นสื่อหรือเกม", RegistryHive.LocalMachine, mmcss, "NetworkThrottlingIndex", RegistryValueKind.DWord, unchecked((int)0xFFFFFFFF), 10));
        perf.Items.Add(Reg("cpu_gprio", "Games · Priority", "ลำดับความสำคัญในการใช้ CPU", RegistryHive.LocalMachine, games, "Priority", RegistryValueKind.DWord, 6, 2));
        perf.Items.Add(Reg("cpu_gpuprio", "GPU Priority", "ลำดับความสำคัญในการใช้การ์ดจอ", RegistryHive.LocalMachine, games, "GPU Priority", RegistryValueKind.DWord, 8, 8));
        perf.Items.Add(Reg("cpu_schedcat", "Scheduling Category", "ระดับการจัดคิว CPU ของงานกลุ่มนี้", RegistryHive.LocalMachine, games, "Scheduling Category", RegistryValueKind.String, "High", "Medium"));
        perf.Items.Add(Reg("cpu_sfio", "SFIO Priority", "ลำดับความสำคัญในการอ่านเขียนดิสก์", RegistryHive.LocalMachine, games, "SFIO Priority", RegistryValueKind.String, "High", "Normal"));
        perf.Items.Add(Reg("cpu_latsens", "Latency Sensitive", "บอก Windows ว่างานกลุ่มนี้ต้องการความไว", RegistryHive.LocalMachine, games, "Latency Sensitive", RegistryValueKind.String, "True", "False"));
        perf.Items.Add(Reg("cpu_win32p", "Win32PrioritySeparation", "ให้หน้าต่างที่ใช้อยู่ได้เวลา CPU มากกว่างานเบ...", RegistryHive.LocalMachine, prio, "Win32PrioritySeparation", RegistryValueKind.DWord, 38, 2));
        perf.Items.Add(Reg("cpu_autogame", "AutoGameModeEnabled", "เปิด Game Mode ของ Windows", RegistryHive.CurrentUser, gameBar, "AutoGameModeEnabled", RegistryValueKind.DWord, 1, 0));
        perf.Items.Add(Reg("cpu_allowgame", "AllowAutoGameMode", "ให้ Windows เปิด Game Mode เองตอนเข้า...", RegistryHive.CurrentUser, gameBar, "AllowAutoGameMode", RegistryValueKind.DWord, 1, 0));
        perf.Items.Add(Reg("cpu_gamedvr", "GameDVR_Enabled", "ปิดการอัดคลิปเกมเบื้องหลัง", RegistryHive.CurrentUser, gameCfg, "GameDVR_Enabled", RegistryValueKind.DWord, 0, 1));
        perf.Items.Add(Reg("cpu_appcap", "AppCaptureEnabled", "ปิดการอัดหน้าจอของ Game Bar", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", RegistryValueKind.DWord, 0, 1));
        perf.Items.Add(BcdCmd("cpu_platclk", "useplatformclock", "ใช้ตัวจับเวลามาตรฐานของ Windows", "bcdedit /set useplatformclock false", "bcdedit /deletevalue useplatformclock"));
        perf.Items.Add(BcdCmd("cpu_plattick", "useplatformtick", "ใช้ตัวจับเวลามาตรฐานของ Windows", "bcdedit /set useplatformtick yes", "bcdedit /deletevalue useplatformtick"));
        perf.Items.Add(BcdCmd("cpu_tscsync", "tscsyncpolicy", "ใช้วิธีซิงก์เวลามาตรฐานของ Windows", "bcdedit /set tscsyncpolicy Enhanced", "bcdedit /deletevalue tscsyncpolicy"));

        var prioGrp = new TweakGroup
        {
            Title = "CPU Priority",
            Subtitle = "Scheduler and MMCSS registry",
            IconGeometry = IconPriority
        };
        prioGrp.Items.Add(Reg("cpup_sysresp", "SystemResponsiveness", "เวลา CPU ที่กันไว้ให้งานเบื้องหลังตอนเล่นสื่อ...", RegistryHive.LocalMachine, mmcss, "SystemResponsiveness", RegistryValueKind.DWord, 0, 20));
        prioGrp.Items.Add(Reg("cpup_alwayson", "AlwaysOn", "ให้ตัวจัดลำดับงานสื่อ (MMCSS) ทำงานตลอด", RegistryHive.LocalMachine, mmcss, "AlwaysOn", RegistryValueKind.DWord, 1, 0, true));
        prioGrp.Items.Add(Reg("cpup_netthr", "NetworkThrottlingIndex", "ไม่จำกัดความเร็วเน็ตระหว่างเล่นสื่อหรือเกม", RegistryHive.LocalMachine, mmcss, "NetworkThrottlingIndex", RegistryValueKind.DWord, unchecked((int)0xFFFFFFFF), 10));
        prioGrp.Items.Add(Reg("cpup_nolazy", "NoLazyMode", "ไม่ให้ตัวจัดลำดับงานสื่อ (MMCSS) เข้าโหมด...", RegistryHive.LocalMachine, mmcss, "NoLazyMode", RegistryValueKind.DWord, 1, 0, true));
        prioGrp.Items.Add(Reg("cpup_lazytm", "LazyModeTimeout", "เวลาก่อนที่ตัวจัดลำดับงานสื่อจะเข้าโหมดพัก", RegistryHive.LocalMachine, mmcss, "LazyModeTimeout", RegistryValueKind.DWord, 10000, null, true));
        prioGrp.Items.Add(Reg("cpup_affinity", "Affinity", "ให้งานกลุ่มนี้ใช้ได้ทุกคอร์", RegistryHive.LocalMachine, games, "Affinity", RegistryValueKind.DWord, 0, 0));
        prioGrp.Items.Add(Reg("cpup_bgonly", "Background Only", "บอก Windows ว่างานกลุ่มนี้เป็นงานเบื้องห...", RegistryHive.LocalMachine, games, "Background Only", RegistryValueKind.String, "False", "False"));
        prioGrp.Items.Add(Reg("cpup_clkrate", "Clock Rate", "ความละเอียดของเวลาสำหรับงานกลุ่มนี้", RegistryHive.LocalMachine, games, "Clock Rate", RegistryValueKind.DWord, 10000, 10000));
        prioGrp.Items.Add(Reg("cpup_gpuprio", "GPU Priority", "ลำดับความสำคัญในการใช้การ์ดจอ", RegistryHive.LocalMachine, games, "GPU Priority", RegistryValueKind.DWord, 8, 8));
        prioGrp.Items.Add(Reg("cpup_latsens", "Latency Sensitive", "บอก Windows ว่างานกลุ่มนี้ต้องการความไว", RegistryHive.LocalMachine, games, "Latency Sensitive", RegistryValueKind.String, "True", "False"));
        prioGrp.Items.Add(Reg("cpup_gprio", "Games · Priority", "ลำดับความสำคัญในการใช้ CPU", RegistryHive.LocalMachine, games, "Priority", RegistryValueKind.DWord, 6, 2));
        prioGrp.Items.Add(Reg("cpup_schedcat", "Scheduling Category", "ระดับการจัดคิว CPU ของงานกลุ่มนี้", RegistryHive.LocalMachine, games, "Scheduling Category", RegistryValueKind.String, "High", "Medium"));
        prioGrp.Items.Add(Reg("cpup_sfio", "SFIO Priority", "ลำดับความสำคัญในการอ่านเขียนดิสก์", RegistryHive.LocalMachine, games, "SFIO Priority", RegistryValueKind.String, "High", "Normal"));
        prioGrp.Items.Add(Reg("cpup_win32p", "Win32PrioritySeparation", "ให้หน้าต่างที่ใช้อยู่ได้เวลา CPU มากกว่างานเบ...", RegistryHive.LocalMachine, prio, "Win32PrioritySeparation", RegistryValueKind.DWord, 38, 2));

        // Keep GameDVR policy ref used cleanly
        _ = gameDvrPol;

        return new TweakPageModel
        {
            NavId = "cpu",
            Eyebrow = "TWEAKS 01",
            Title = "CPU",
            Sections = new()
            {
                new TweakSection { Badge = "01", Title = "PERFORMANCE", Subtitle = "Boost, cores and power", StatusLabel = "Performance", Groups = new() { perf } },
                new TweakSection { Badge = "02", Title = "PRIORITY", Subtitle = "Games before background work", StatusLabel = "Priority", Groups = new() { prioGrp } }
            }
        };
    }

    private static TweakPageModel BuildMouseKeyboardPage()
    {
        const string mouseKey = @"Control Panel\Mouse";
        const string kbKey = @"Control Panel\Keyboard";
        const string mmcss = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
        const string kernel = @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel";
        const string usbSvc = @"SYSTEM\CurrentControlSet\Services\USB";
        const string mouClass = @"SYSTEM\CurrentControlSet\Services\mouclass\Parameters";
        const string kbdClass = @"SYSTEM\CurrentControlSet\Services\kbdclass\Parameters";

        byte[] linearX = new byte[] {
            0x00,0x00,0x00,0x00,0x00,0x00,0x00,0x00,
            0xC0,0xCC,0x0C,0x00,0x00,0x00,0x00,0x00,
            0x80,0x99,0x19,0x00,0x00,0x00,0x00,0x00,
            0x40,0x66,0x26,0x00,0x00,0x00,0x00,0x00,
            0x00,0x33,0x33,0x00,0x00,0x00,0x00,0x00
        };
        byte[] linearY = new byte[] {
            0x00,0x00,0x00,0x00,0x00,0x00,0x00,0x00,
            0x00,0x00,0x38,0x00,0x00,0x00,0x00,0x00,
            0x00,0x00,0x70,0x00,0x00,0x00,0x00,0x00,
            0x00,0x00,0xA8,0x00,0x00,0x00,0x00,0x00,
            0x00,0x00,0xE0,0x00,0x00,0x00,0x00,0x00
        };

        var mouse = new TweakGroup
        {
            Title = "Mouse",
            Subtitle = "No acceleration, 1:1 curve",
            IconGeometry = IconMouse
        };
        mouse.Items.Add(Reg("m_speed", "MouseSpeed", "ปิด Enhance pointer precision (ความเร่ง...", RegistryHive.CurrentUser, mouseKey, "MouseSpeed", RegistryValueKind.String, "0", "1", false, "Sign-in screen", true));
        mouse.Items.Add(Reg("m_th1", "MouseThreshold1", "ปิดความเร่งเมาส์ ระดับที่ 1", RegistryHive.CurrentUser, mouseKey, "MouseThreshold1", RegistryValueKind.String, "0", "6", false, null, true));
        mouse.Items.Add(Reg("m_th2", "MouseThreshold2", "ปิดความเร่งเมาส์ ระดับที่ 2", RegistryHive.CurrentUser, mouseKey, "MouseThreshold2", RegistryValueKind.String, "0", "10", false, null, true));
        mouse.Items.Add(Reg("m_sens", "MouseSensitivity", "ความเร็วเมาส์ขีดกลาง (6/11)", RegistryHive.CurrentUser, mouseKey, "MouseSensitivity", RegistryValueKind.String, "10", "10", false, null, true));
        mouse.Items.Add(new TweakItem
        {
            Id = "m_curve",
            Title = "Mouse curve (X + Y)",
            Description = "เส้นโค้งเมาส์แบบ 1:1 ขยับเท่าไรไปเท่านั้น",
            DetailLabel = "Sign-in screen",
            Kind = TweakActionKind.Registry,
            RequireRestart = true,
            RegistryOps = new()
            {
                new() { Hive = RegistryHive.CurrentUser, SubKey = mouseKey, ValueName = "SmoothMouseXCurve", Kind = RegistryValueKind.Binary, EnabledValue = linearX, DeleteOnDisable = true },
                new() { Hive = RegistryHive.CurrentUser, SubKey = mouseKey, ValueName = "SmoothMouseYCurve", Kind = RegistryValueKind.Binary, EnabledValue = linearY, DeleteOnDisable = true }
            }
        });
        mouse.Items.Add(Reg("m_queue", "MouseDataQueueSize", "ขนาดคิวข้อมูลเมาส์ ถ้าเมาส์กระตุกให้ปิดค่านี้", RegistryHive.LocalMachine, mouClass, "MouseDataQueueSize", RegistryValueKind.DWord, 20, 100, false, null, true));
        mouse.Items.Add(Reg("m_thread", "ThreadPriority", "ลำดับความสำคัญของไดรเวอร์เมาส์และคีย์...", RegistryHive.LocalMachine, mouClass, "ThreadPriority", RegistryValueKind.DWord, 31, null, true, null, true));
        mouse.Items.Add(Reg("m_usb", "DisableSelectiveSuspend", "ไม่ให้อุปกรณ์ USB หลับ", RegistryHive.LocalMachine, usbSvc, "DisableSelectiveSuspend", RegistryValueKind.DWord, 1, 0, false, "USB = 1"));
        mouse.Items.Add(Reg("m_sysr", "SystemResponsiveness", "เวลา CPU ที่กันไว้ให้งานเบื้องหลังตอนเล่นสื่อ...", RegistryHive.LocalMachine, mmcss, "SystemResponsiveness", RegistryValueKind.DWord, 0, 20));
        mouse.Items.Add(Reg("m_nett", "NetworkThrottlingIndex", "ไม่จำกัดความเร็วเน็ตระหว่างเล่นสื่อหรือเกม", RegistryHive.LocalMachine, mmcss, "NetworkThrottlingIndex", RegistryValueKind.DWord, unchecked((int)0xFFFFFFFF), 10));
        mouse.Items.Add(Reg("m_gtrr", "GlobalTimerResolutionRequests", "ให้ตัวจับเวลาละเอียดที่โปรแกรมขอ มีผลทั้งเ...", RegistryHive.LocalMachine, kernel, "GlobalTimerResolutionRequests", RegistryValueKind.DWord, 1, 0, true));
        mouse.Items.Add(BcdCmd("m_dyntick", "disabledynamictick", "ให้ตัวจับเวลาของ Windows เดินสม่ำเสมอ กิ...", "bcdedit /set disabledynamictick yes", "bcdedit /deletevalue disabledynamictick"));
        mouse.Items.Add(Reg("m_selsus1", "SelectiveSuspendEnabled", "ไม่ให้อุปกรณ์ USB ตัวนี้หลับ", RegistryHive.LocalMachine, usbSvc, "SelectiveSuspendEnabled", RegistryValueKind.DWord, 0, 1, true));
        mouse.Items.Add(Reg("m_dev1", "USB Root Hub (USB 3.0)", "ไม่ให้ Windows ตัดไฟอุปกรณ์นี้เพื่อประหยัด...", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "UsbPowerSaveDisabled", RegistryValueKind.DWord, 1, 0, true, "Windows may not turn it off"));
        mouse.Items.Add(Reg("m_dev2", "USB Input Device", "ไม่ให้ Windows ตัดไฟอุปกรณ์นี้เพื่อประหยัด...", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "HidPowerSaveDisabled", RegistryValueKind.DWord, 1, 0, true, "Windows may not turn it off"));

        var kb = new TweakGroup
        {
            Title = "Keyboard",
            Subtitle = "Fastest repeat, sticky keys off",
            IconGeometry = IconKeyboard
        };
        kb.Items.Add(Reg("k_delay", "KeyboardDelay", "ลดเวลารอก่อนปุ่มที่กดค้างจะพิมพ์ซ้ำ", RegistryHive.CurrentUser, kbKey, "KeyboardDelay", RegistryValueKind.String, "0", "1"));
        kb.Items.Add(Reg("k_speed", "KeyboardSpeed", "ให้ปุ่มที่กดค้างพิมพ์ซ้ำเร็วสุด", RegistryHive.CurrentUser, kbKey, "KeyboardSpeed", RegistryValueKind.String, "31", "31"));
        kb.Items.Add(Reg("k_queue", "KeyboardDataQueueSize", "ขนาดคิวข้อมูลคีย์บอร์ด ถ้าปุ่มตกหล่นให้ปิด...", RegistryHive.LocalMachine, kbdClass, "KeyboardDataQueueSize", RegistryValueKind.DWord, 20, 100, false, null, true));
        kb.Items.Add(Reg("k_thread", "ThreadPriority", "ลำดับความสำคัญของไดรเวอร์เมาส์และคีย์...", RegistryHive.LocalMachine, kbdClass, "ThreadPriority", RegistryValueKind.DWord, 31, null, true, null, true));
        kb.Items.Add(Reg("k_usb", "DisableSelectiveSuspend", "ไม่ให้อุปกรณ์ USB หลับ", RegistryHive.LocalMachine, usbSvc, "DisableSelectiveSuspend", RegistryValueKind.DWord, 1, 0, false, "USB = 1"));
        kb.Items.Add(Reg("k_sysr", "SystemResponsiveness", "เวลา CPU ที่กันไว้ให้งานเบื้องหลังตอนเล่นสื่อ...", RegistryHive.LocalMachine, mmcss, "SystemResponsiveness", RegistryValueKind.DWord, 0, 20));
        kb.Items.Add(Reg("k_nett", "NetworkThrottlingIndex", "ไม่จำกัดความเร็วเน็ตระหว่างเล่นสื่อหรือเกม", RegistryHive.LocalMachine, mmcss, "NetworkThrottlingIndex", RegistryValueKind.DWord, unchecked((int)0xFFFFFFFF), 10));
        kb.Items.Add(Reg("k_gtrr", "GlobalTimerResolutionRequests", "ให้ตัวจับเวลาละเอียดที่โปรแกรมขอ มีผลทั้งเ...", RegistryHive.LocalMachine, kernel, "GlobalTimerResolutionRequests", RegistryValueKind.DWord, 1, 0, true));
        kb.Items.Add(Reg("k_sticky", "StickyKeys · Flags", "ปิดหน้าต่าง Sticky Keys ที่เด้งตอนกด Shif...", RegistryHive.CurrentUser, @"Control Panel\Accessibility\StickyKeys", "Flags", RegistryValueKind.String, "506", "510"));
        kb.Items.Add(Reg("k_toggle", "ToggleKeys · Flags", "ปิดเสียงและทางลัด Toggle Keys", RegistryHive.CurrentUser, @"Control Panel\Accessibility\ToggleKeys", "Flags", RegistryValueKind.String, "58", "62"));
        kb.Items.Add(Reg("k_fkflags", "Keyboard Response · Flags", "ปิด Filter Keys และทางลัดของมัน", RegistryHive.CurrentUser, @"Control Panel\Accessibility\Keyboard Response", "Flags", RegistryValueKind.String, "122", "126"));
        kb.Items.Add(Reg("k_ardelay", "AutoRepeatDelay", "เวลารอของ Filter Keys", RegistryHive.CurrentUser, @"Control Panel\Accessibility\Keyboard Response", "AutoRepeatDelay", RegistryValueKind.String, "0", "1000"));
        kb.Items.Add(Reg("k_arrate", "AutoRepeatRate", "ความเร็วพิมพ์ซ้ำของ Filter Keys", RegistryHive.CurrentUser, @"Control Panel\Accessibility\Keyboard Response", "AutoRepeatRate", RegistryValueKind.String, "0", "500"));
        kb.Items.Add(Reg("k_dba", "DelayBeforeAcceptance", "ไม่หน่วงเวลาก่อนรับปุ่ม (Filter Keys)", RegistryHive.CurrentUser, @"Control Panel\Accessibility\Keyboard Response", "DelayBeforeAcceptance", RegistryValueKind.String, "0", "1000"));
        kb.Items.Add(Reg("k_bounce", "BounceTime", "ไม่กรองปุ่มที่กดซ้ำเร็ว (Filter Keys)", RegistryHive.CurrentUser, @"Control Panel\Accessibility\Keyboard Response", "BounceTime", RegistryValueKind.String, "0", "0"));
        kb.Items.Add(BcdCmd("k_dyntick", "disabledynamictick", "ให้ตัวจับเวลาของ Windows เดินสม่ำเสมอ กิ...", "bcdedit /set disabledynamictick yes", "bcdedit /deletevalue disabledynamictick"));

        return new TweakPageModel
        {
            NavId = "mousekb",
            Eyebrow = "TWEAKS 02",
            Title = "Mouse & Keyboard",
            Sections = new()
            {
                new TweakSection { Badge = "01", Title = "MOUSE", Subtitle = "Restart to finish", StatusLabel = "Mouse", Groups = new() { mouse } },
                new TweakSection { Badge = "02", Title = "KEYBOARD", Subtitle = "", StatusLabel = "Keyboard", Groups = new() { kb } }
            }
        };
    }

    private static TweakPageModel BuildNetworkPage()
    {
        const string tcp = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters";
        const string mmcss = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
        const string games = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";
        const string qos = @"SOFTWARE\Policies\Microsoft\Windows\Psched";
        const string ndis = @"SYSTEM\CurrentControlSet\Services\NDIS\Parameters";

        var tcpGrp = new TweakGroup
        {
            Title = "Network Tweaks",
            Subtitle = "TCP, UDP, QoS and Nagle",
            IconGeometry = IconNic
        };
        tcpGrp.Items.Add(Reg("n_nbl", "TrackNblOwner", "ปิดการติดตามข้อมูลเน็ตที่ใช้สำหรับหาบั๊ก", RegistryHive.LocalMachine, ndis, "TrackNblOwner", RegistryValueKind.DWord, 0, 1, true));
        tcpGrp.Items.Add(Reg("n_nbel", "NonBestEffortLimit", "ไม่ให้ Windows กันแบนด์วิดท์ไว้ใช้เอง", RegistryHive.LocalMachine, qos, "NonBestEffortLimit", RegistryValueKind.DWord, 0, null, true));
        tcpGrp.Items.Add(Reg("n_thr", "NetworkThrottlingIndex", "ไม่จำกัดความเร็วเน็ตระหว่างเล่นสื่อหรือเกม", RegistryHive.LocalMachine, mmcss, "NetworkThrottlingIndex", RegistryValueKind.DWord, unchecked((int)0xFFFFFFFF), 10));
        tcpGrp.Items.Add(Reg("n_sysr", "SystemResponsiveness", "เวลา CPU ที่กันไว้ให้งานเบื้องหลังตอนเล่นสื่อ...", RegistryHive.LocalMachine, mmcss, "SystemResponsiveness", RegistryValueKind.DWord, 0, 20));
        tcpGrp.Items.Add(Reg("n_sched", "Scheduling Category", "ระดับการจัดคิว CPU ของงานกลุ่มนี้", RegistryHive.LocalMachine, games, "Scheduling Category", RegistryValueKind.String, "High", "Medium"));
        tcpGrp.Items.Add(Reg("n_gprio", "Games · Priority", "ลำดับความสำคัญในการใช้ CPU", RegistryHive.LocalMachine, games, "Priority", RegistryValueKind.DWord, 6, 2));
        tcpGrp.Items.Add(Reg("n_bg", "Background Only", "บอก Windows ว่างานกลุ่มนี้เป็นงานเบื้องห...", RegistryHive.LocalMachine, games, "Background Only", RegistryValueKind.String, "False", "False"));
        tcpGrp.Items.Add(Reg("n_tcpack", "TcpAckFrequency", "ตอบรับข้อมูลทันที ไม่รอรวมหลายชุด", RegistryHive.LocalMachine, tcp, "TcpAckFrequency", RegistryValueKind.DWord, 1, null, true));
        tcpGrp.Items.Add(Reg("n_delack", "TcpDelAckTicks", "ไม่หน่วงเวลาการตอบรับข้อมูล", RegistryHive.LocalMachine, tcp, "TcpDelAckTicks", RegistryValueKind.DWord, 0, null, true));
        tcpGrp.Items.Add(Reg("n_nodelay", "TCPNoDelay", "ส่งข้อมูลชิ้นเล็กทันที ไม่รอรวม (ปิด Nagle)", RegistryHive.LocalMachine, tcp, "TCPNoDelay", RegistryValueKind.DWord, 1, null, true));
        tcpGrp.Items.Add(NetCmd("n_heur", "ScalingHeuristics", "ไม่ให้ Windows ลดขนาดหน้าต่างรับข้อมูลเ...", "netsh int tcp set heuristics disabled", "netsh int tcp set heuristics enabled"));
        tcpGrp.Items.Add(NetCmd("n_autotune", "AutoTuningLevelLocal", "ปรับขนาดการรับข้อมูลอัตโนมัติแบบปกติ", "netsh int tcp set global autotuninglevel=normal", "netsh int tcp set global autotuninglevel=normal"));
        tcpGrp.Items.Add(NetCmd("n_ecn", "EcnCapability", "ปิดสัญญาณแจ้งเน็ตแน่น (ECN)", "netsh int tcp set global ecncapability=disabled", "netsh int tcp set global ecncapability=enabled"));
        tcpGrp.Items.Add(NetCmd("n_ts", "Timestamps", "ไม่แนบเวลาไปกับข้อมูลทุกชุด", "netsh int tcp set global timestamps=disabled", "netsh int tcp set global timestamps=enabled"));
        tcpGrp.Items.Add(NetCmd("n_nonsack", "NonSackRttResiliency", "ปิดโหมดเผื่อเครื่องที่ไม่รองรับ SACK", "netsh int tcp set global nonsackrttresiliency=disabled", "netsh int tcp set global nonsackrttresiliency=enabled"));
        tcpGrp.Items.Add(NetCmd("n_maxsyn", "MaxSynRetransmissions", "จำนวนครั้งที่ลองเชื่อมต่อใหม่", "netsh int tcp set global maxsynretransmissions=2", "netsh int tcp set global maxsynretransmissions=4", "Windows network = 2"));
        tcpGrp.Items.Add(NetCmd("n_rto", "InitialRto", "เวลารอก่อนส่งข้อมูลซ้ำครั้งแรก", "netsh int tcp set global initialRto=2000", "netsh int tcp set global initialRto=3000"));
        tcpGrp.Items.Add(NetCmd("n_cong", "CongestionProvider", "วิธีคุมความเร็วส่งข้อมูลตอนเน็ตแน่น", "netsh int tcp set supplemental template=internet congestionprovider=cubic", "netsh int tcp set supplemental template=internet congestionprovider=default"));
        tcpGrp.Items.Add(NetCmd("n_rss", "ReceiveSideScaling", "กระจายงานรับเน็ตไปหลายคอร์", "netsh int tcp set global rss=enabled", "netsh int tcp set global rss=disabled"));
        tcpGrp.Items.Add(NetCmd("n_rsc", "ReceiveSegmentCoalescing", "ไม่รวมข้อมูลขาเข้าหลายชุดก่อนส่งต่อ", "netsh int tcp set global rsc=disabled", "netsh int tcp set global rsc=enabled"));
        tcpGrp.Items.Add(NetCmd("n_taskoff", "TaskOffload", "ให้การ์ดแลนช่วยงานแทน CPU ได้", "netsh int ip set global taskoffload=enabled", "netsh int ip set global taskoffload=disabled"));
        tcpGrp.Items.Add(NetCmd("n_sr", "sourceroutingbehavior", "ไม่รับข้อมูลที่กำหนดเส้นทางมาเอง", "netsh int ipv4 set global sourceroutingbehavior=drop", "netsh int ipv4 set global sourceroutingbehavior=forward"));
        tcpGrp.Items.Add(NetCmd("n_ncache", "neighborcachelimit", "จำนวนเครื่องในวงแลนที่จำไว้", "netsh int ipv4 set global neighborcachelimit=4096", "netsh int ipv4 set global neighborcachelimit=256"));
        tcpGrp.Items.Add(NetCmd("n_isatap", "isatap", "ปิดอุโมงค์ IPv6 แบบเก่า", "netsh int isatap set state disabled", "netsh int isatap set state default"));
        tcpGrp.Items.Add(NetCmd("n_uro", "uro", "ไม่รวมข้อมูล UDP ขาเข้า (Windows 11)", "netsh int udp set global uro=disabled", "netsh int udp set global uro=enabled"));

        var adapterGrp = new TweakGroup
        {
            Title = "NIC Power Saving",
            Subtitle = "Adapter never sleeps",
            IconGeometry = IconNic
        };
        adapterGrp.Items.Add(Reg("na_turnoff", "AllowComputerToTurnOffDevice", "ไม่ให้ Windows ตัดไฟการ์ดแลน", RegistryHive.LocalMachine, tcp, "DisableAdapterPowerSave", RegistryValueKind.DWord, 1, null, true));
        adapterGrp.Items.Add(Reg("na_wol", "S5WakeOnLan", "ปิดการปลุกเครื่องผ่านแลน (Wake on LAN)", RegistryHive.LocalMachine, tcp, "S5WakeOnLan", RegistryValueKind.DWord, 0, null, true));
        adapterGrp.Items.Add(Reg("na_pll", "PowerDownPll", "ปิดโหมดประหยัดไฟ PLL ของการ์ดแลน", RegistryHive.LocalMachine, tcp, "PowerDownPll", RegistryValueKind.DWord, 0, null, true));
        adapterGrp.Items.Add(Reg("na_wolspd", "WolShutdownLinkSpeed", "ตั้งความเร็วลิงก์ตอนปิดเครื่อง", RegistryHive.LocalMachine, tcp, "WolShutdownLinkSpeed", RegistryValueKind.DWord, 2, null, true));
        adapterGrp.Items.Add(Reg("na_eee", "EEE", "ปิดโหมดประหยัดไฟของสายแลน", RegistryHive.LocalMachine, tcp, "DisableEEE", RegistryValueKind.DWord, 1, null, true));

        var gameGrp = new TweakGroup
        {
            Title = "FiveM Priority",
            Subtitle = "QoS DSCP 46 for FiveM",
            IconGeometry = IconGame
        };
        foreach (var (id, title, exe) in new[]
        {
            ("fm_game", "FiveM Game", "FiveM_GTAProcess.exe"),
            ("fm_client", "FiveM Client", "FiveM.exe"),
            ("fm_wild", "FiveM SubProcess Wildcard", "FiveM_*_GTAProcess.exe"),
            ("fm_3258", "FiveM SubProcess b3258", "FiveM_b3258_GTAProcess.exe"),
            ("fm_3889", "FiveM SubProcess b3889", "FiveM_b3889_GTAProcess.exe")
        })
        {
            string key = $@"SOFTWARE\Policies\Microsoft\Windows\QoS\{title}";
            gameGrp.Items.Add(new TweakItem
            {
                Id = id,
                Title = title,
                Description = "ติดป้ายความสำคัญสูงให้ข้อมูลเน็ตของโปรแกรม",
                DetailLabel = $"DSCP 46 ({exe})",
                Kind = TweakActionKind.Registry,
                RegistryOps = new()
                {
                    new() { Hive = RegistryHive.LocalMachine, SubKey = key, ValueName = "Application Name", Kind = RegistryValueKind.String, EnabledValue = exe, DeleteOnDisable = true },
                    new() { Hive = RegistryHive.LocalMachine, SubKey = key, ValueName = "DSCP Value", Kind = RegistryValueKind.String, EnabledValue = "46", DeleteOnDisable = true },
                    new() { Hive = RegistryHive.LocalMachine, SubKey = key, ValueName = "Protocol", Kind = RegistryValueKind.String, EnabledValue = "*", DeleteOnDisable = true },
                    new() { Hive = RegistryHive.LocalMachine, SubKey = key, ValueName = "Throttle Rate", Kind = RegistryValueKind.String, EnabledValue = "-1", DeleteOnDisable = true },
                    new() { Hive = RegistryHive.LocalMachine, SubKey = key, ValueName = "Version", Kind = RegistryValueKind.String, EnabledValue = "1.0", DeleteOnDisable = true }
                }
            });
        }

        return new TweakPageModel
        {
            NavId = "network",
            Eyebrow = "TWEAKS 03",
            Title = "Network",
            Sections = new()
            {
                new TweakSection { Badge = "01", Title = "TCP / IP", Subtitle = "Connection settings", StatusLabel = "TCP / IP", Groups = new() { tcpGrp } },
                new TweakSection { Badge = "02", Title = "ADAPTER", Subtitle = "Network card", StatusLabel = "Adapter", Groups = new() { adapterGrp } },
                new TweakSection { Badge = "03", Title = "GAME", Subtitle = "Traffic priority", StatusLabel = "Game", Groups = new() { gameGrp } }
            }
        };
    }

    private static TweakPageModel BuildNetTweakPage()
    {
        const string netbt = @"SYSTEM\CurrentControlSet\Services\NetBT\Parameters";
        const string netbios = @"SYSTEM\CurrentControlSet\Services\NetBIOS";
        const string tcp = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters";
        const string mmcss = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";

        var global = new TweakGroup { Title = "Global Settings", Subtitle = "Offload, CUBIC, NetBIOS off", IconGeometry = IconNetwork };
        global.Items.Add(Reg("nt_thr", "NetworkThrottlingIndex", "ไม่จำกัดความเร็วเน็ตระหว่างเล่นสื่อหรือเกม", RegistryHive.LocalMachine, mmcss, "NetworkThrottlingIndex", RegistryValueKind.DWord, unchecked((int)0xFFFFFFFF), 10));
        global.Items.Add(Reg("nt_lmhosts", "EnableLMHOSTS", "ไม่ใช้ไฟล์ LMHOSTS แบบเก่าในการหาชื่อเครื่...", RegistryHive.LocalMachine, netbt, "EnableLMHOSTS", RegistryValueKind.DWord, 0, 1, false, "Parameters = 0"));
        global.Items.Add(Reg("nt_netbt", "NetBT · Start", "ปิด NetBIOS ทั้งเครื่อง แชร์ไฟล์หรือเครื่อง...", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\NetBT", "Start", RegistryValueKind.DWord, 4, 1));
        global.Items.Add(Reg("nt_netbios", "NetBIOS · Start", "ปิดบริการ NetBIOS แบบเก่า แชร์ไฟล์กับเครื่...", RegistryHive.LocalMachine, netbios, "Start", RegistryValueKind.DWord, 4, 1));
        global.Items.Add(Reg("nt_ack", "TcpAckFrequency", "ตอบรับข้อมูลทันที ไม่รอรวมหลายชุด", RegistryHive.LocalMachine, tcp, "TcpAckFrequency", RegistryValueKind.DWord, 1, null, true));
        global.Items.Add(Reg("nt_nbopt", "NetbiosOptions", "ปิด NetBIOS ของการ์ดนี้ แชร์ไฟล์กับเครื่อง...", RegistryHive.LocalMachine, netbt, "NetbiosOptions", RegistryValueKind.DWord, 2, 0, true));
        global.Items.Add(NetCmd("nt_rsc", "ReceiveSegmentCoalescing", "ไม่รวมข้อมูลขาเข้าหลายชุดก่อนส่งต่อ", "netsh int tcp set global rsc=disabled", "netsh int tcp set global rsc=enabled"));
        global.Items.Add(NetCmd("nt_pcoal", "PacketCoalescingFilter", "ปิดการรวมข้อมูลกระจายที่ไม่สำคัญ", "powershell -Command Disable-NetAdapterPacketDirect *", "powershell -Command Enable-NetAdapterPacketDirect *"));
        global.Items.Add(NetCmd("nt_chimney", "Chimney", "ปิดระบบช่วยงาน TCP แบบเก่า", "netsh int tcp set global chimney=disabled", "netsh int tcp set global chimney=default"));
        global.Items.Add(NetCmd("nt_offload", "TaskOffload", "ให้การ์ดแลนช่วยงานแทน CPU ได้", "netsh int ip set global taskoffload=enabled", "netsh int ip set global taskoffload=disabled"));
        global.Items.Add(NetCmd("nt_ndais", "NetworkDirectAcrossIPSubnets", "ไม่ให้ส่งข้อมูลตรงข้ามวงเน็ต", "netsh int tcp set global netdma=disabled", "netsh int tcp set global netdma=enabled"));
        global.Items.Add(NetCmd("nt_lmtu4", "LoopbackLargeMtu-ipv4", "ใช้ข้อมูลก้อนใหญ่เมื่อโปรแกรมในเครื่องคุย...", "netsh int ipv4 set global loopbacklargemtu=enable", "netsh int ipv4 set global loopbacklargemtu=disable"));
        global.Items.Add(NetCmd("nt_lmtu6", "LoopbackLargeMtu-ipv6", "ใช้ข้อมูลก้อนใหญ่เมื่อโปรแกรมในเครื่องคุย...", "netsh int ipv6 set global loopbacklargemtu=enable", "netsh int ipv6 set global loopbacklargemtu=disable"));
        global.Items.Add(NetCmd("nt_icust", "InternetCustom", "วิธีคุมความเร็วส่งข้อมูลตอนเน็ตแน่น", "netsh int tcp set supplemental template=internet congestionprovider=cubic", "netsh int tcp set supplemental template=internet congestionprovider=default"));
        global.Items.Add(NetCmd("nt_dccust", "DatacenterCustom", "วิธีคุมความเร็วส่งข้อมูลตอนเน็ตแน่น", "netsh int tcp set supplemental template=datacenter congestionprovider=cubic", "netsh int tcp set supplemental template=datacenter congestionprovider=default"));

        var iface = new TweakGroup { Title = "Interface Settings", Subtitle = "MTU 1492, fixed metric", IconGeometry = IconNic };
        foreach (var (id, title, desc) in new[]
        {
            ("if_rdisc", "RouterDiscovery", "ไม่ค้นหาเราเตอร์เอง ใช้ที่ได้จาก DHCP หรือ..."),
            ("if_advdr", "AdvertiseDefaultRoute", "เครื่องนี้ไม่ประกาศตัวเป็นทางออกเน็ต"),
            ("if_adv", "Advertising", "เครื่องนี้ไม่ประกาศตัวเป็นเราเตอร์"),
            ("if_fwd", "Forwarding", "ไม่ส่งต่อข้อมูลของเครื่องอื่น ถ้าแชร์เน็ตจาก..."),
            ("if_ign", "IgnoreDefaultRoutes", "ใช้ทางออกเน็ตตามปกติ"),
            ("if_am", "AutomaticMetric", "ไม่ให้ Windows เปลี่ยนลำดับการ์ดเน็ตเอง ถ้..."),
            ("if_mac", "ManagedAddressConfiguration", "รับที่อยู่ IP จากเราเตอร์ได้"),
            ("if_osc", "OtherStatefulConfiguration", "รับค่าอื่นๆ จากเราเตอร์ได้"),
            ("if_nds", "NeighborDiscoverySupported", "ค้นหาเครื่องในวงแลนได้ตามปกติ"),
            ("if_nud", "NeighborUnreachabilityDetection", "ตรวจว่าเครื่องในวงแลนยังติดต่อได้"),
            ("if_cmss", "ClampMss", "ไม่บีบขนาดข้อมูล TCP"),
            ("if_ecn", "EcnMarking", "ให้แอพเลือกเองว่าจะใช้สัญญาณเน็ตแน่นหรื..."),
            ("if_whr", "WeakHostReceive", "รับเฉพาะข้อมูลที่ส่งมาถึงการ์ดนี้"),
            ("if_whs", "WeakHostSend", "ส่งข้อมูลจากการ์ดที่เป็นเจ้าของ IP เท่านั้น"),
            ("if_dmw", "DirectedMacWolPattern", "ไม่ให้ข้อมูลที่ส่งมาปลุกเครื่อง"),
            ("if_fan", "ForceArpNdWolPattern", "ไม่ให้การค้นหาในวงแลนปลุกเครื่อง"),
            ("if_mtu", "NlMtu", "ขนาดข้อมูลสูงสุดต่อชุด 1492 เหมาะกับเน็ต..."),
            ("if_hop", "CurrentHopLimit", "ใช้จำนวนทอดตามค่าของ Windows"),
            ("if_brt", "BaseReachableTime", "เวลาที่ถือว่าเครื่องในวงแลนยังติดต่อได้"),
            ("if_rt", "RetransmitTime", "เวลารอก่อนถามหาเครื่องในวงแลนซ้ำ"),
            ("if_drt", "DadRetransmitTime", "เวลาระหว่างตรวจ IP ซ้ำกัน"),
            ("if_dt", "DadTransmits", "จำนวนครั้งที่ตรวจว่า IP ซ้ำกับเครื่องอื่นไหม")
        })
        {
            iface.Items.Add(Reg(id, title, desc, RegistryHive.LocalMachine, tcp, $"KT_{title}", RegistryValueKind.DWord, 1, null, true, "Interface IPv4"));
        }

        var adFeat = new TweakGroup { Title = "Adapter Features", Subtitle = "Flow control, VLAN, jumbo off", IconGeometry = IconSliders };
        adFeat.Items.Add(Reg("af_flow", "Flow Control / VLAN / Jumbo", "ปิดคุณสมบัติเพิ่มเติมของอะแดปเตอร์เพื่อลดหน่วง", RegistryHive.LocalMachine, tcp, "KT_AdapterFeatures", RegistryValueKind.DWord, 1, null, true));

        var buf = new TweakGroup { Title = "Buffers & Interrupts", Subtitle = "512 / 256, no moderation", IconGeometry = IconBuffer };
        buf.Items.Add(Reg("bf_pcoal", "PacketCoalescing", "ไม่รวมข้อมูลก่อนส่งต่อ", RegistryHive.LocalMachine, tcp, "KT_PacketCoalescing", RegistryValueKind.DWord, 0, null, true));

        var offload = new TweakGroup { Title = "Offload Settings", Subtitle = "Checksum, LSO and USO off", IconGeometry = IconChip };
        offload.Items.Add(Reg("of_arp", "PMARPOffload", "การ์ดแลนไม่ตอบแทนเครื่องตอนหลับ", RegistryHive.LocalMachine, tcp, "KT_PMARPOffload", RegistryValueKind.DWord, 0, null, true));
        offload.Items.Add(Reg("of_ns", "PMNSOffload", "การ์ดแลนไม่ตอบแทนเครื่องตอนหลับ", RegistryHive.LocalMachine, tcp, "KT_PMNSOffload", RegistryValueKind.DWord, 0, null, true));
        offload.Items.Add(Reg("of_rekey", "PMWiFiRekeyOffload", "Wi-Fi ไม่ต่ออายุรหัสแทนเครื่องตอนหลับ", RegistryHive.LocalMachine, tcp, "KT_PMWiFiRekeyOffload", RegistryValueKind.DWord, 0, null, true));

        var rss = new TweakGroup { Title = "RSS & Interrupt", Subtitle = "Queues and interrupt tuning", IconGeometry = IconBuffer };
        rss.Items.Add(NetCmd("rs_en", "RSS Enabled", "กระจายการประมวลผลแพ็กเก็ตหลายคอร์", "netsh int tcp set global rss=enabled", "netsh int tcp set global rss=disabled"));
        rss.Items.Add(Reg("rs_mod", "Interrupt Moderation", "ปิดการหน่วง Interrupt เพื่อความไว", RegistryHive.LocalMachine, tcp, "KT_IntModeration", RegistryValueKind.DWord, 0, null, true));
        rss.Items.Add(Reg("rs_q", "RSS Queues", "ตั้งจำนวนคิว RSS ตามคอร์ CPU", RegistryHive.LocalMachine, tcp, "KT_RssQueues", RegistryValueKind.DWord, 4, null, true));

        var pwr = new TweakGroup { Title = "Power Saving", Subtitle = "Green Ethernet and EEE off", IconGeometry = IconBolt };
        pwr.Items.Add(Reg("ps_eee", "Energy Efficient Ethernet", "ปิด EEE ลดความหน่วงของสายแลน", RegistryHive.LocalMachine, tcp, "KT_EEE", RegistryValueKind.DWord, 0, null, true));
        pwr.Items.Add(Reg("ps_green", "Green Ethernet", "ปิดโหมดประหยัดไฟของการ์ดแลน", RegistryHive.LocalMachine, tcp, "KT_GreenEthernet", RegistryValueKind.DWord, 0, null, true));
        pwr.Items.Add(Reg("ps_apm", "Power Saving Mode", "ไม่ให้การ์ดแลนลดพลังงาน", RegistryHive.LocalMachine, tcp, "KT_PowerSavingMode", RegistryValueKind.DWord, 0, null, true));

        return new TweakPageModel
        {
            NavId = "nettweak",
            Eyebrow = "TWEAKS 04",
            Title = "Net Tweak",
            Sections = new()
            {
                new TweakSection { Badge = "01", Title = "GLOBAL", Subtitle = "Whole Windows", StatusLabel = "Global", Groups = new() { global } },
                new TweakSection { Badge = "02", Title = "INTERFACE", Subtitle = "IPv4", StatusLabel = "Interface", Groups = new() { iface } },
                new TweakSection { Badge = "03", Title = "ADAPTER", Subtitle = "Network card", StatusLabel = "Adapter", Groups = new() { adFeat } },
                new TweakSection { Badge = "04", Title = "BUFFERS", Subtitle = "Network card", StatusLabel = "Buffers", Groups = new() { buf } },
                new TweakSection { Badge = "05", Title = "OFFLOAD", Subtitle = "Network card", StatusLabel = "Offload", Groups = new() { offload } },
                new TweakSection { Badge = "06", Title = "RSS & INTERRUPT", Subtitle = "Network card", StatusLabel = "RSS & Interrupt", Groups = new() { rss } },
                new TweakSection { Badge = "07", Title = "POWER SAVING", Subtitle = "Network card", StatusLabel = "Power Saving", Groups = new() { pwr } }
            }
        };
    }

    private static TweakPageModel BuildNvidiaPage()
    {
        const string nvKey = @"SOFTWARE\KINGPASWEL\Nvidia";
        var grp = new TweakGroup { Title = "KINGPASWEL", Subtitle = "Pick one profile on this page", HideHeaderCard = true, IsProfileCardGroup = true };
        foreach (var (id, title, desc, meta) in new[]
        {
            ("nv_dr1", "KINGPASWEL D rBAR1", "Disable rBAR1 (แนะนำ)", "105 settings  Shader Cache, Texture filtering -..."),
            ("nv_dr2", "KINGPASWEL D rBAR2", "Disable rBAR2", "155 settings  Enable GTX950 specific features,..."),
            ("nv_er1", "KINGPASWEL E rBAR1", "Enable rBAR1 (แนะนำ)", "109 settings  Shader Cache, Texture filtering -..."),
            ("nv_er2", "KINGPASWEL E rBAR2", "Enable rBAR2", "159 settings  Enable GTX950 specific features,...")
        })
        {
            var item = Reg(id, title, desc, RegistryHive.CurrentUser, nvKey, "ActiveProfile", RegistryValueKind.String, id, null, true, meta);
            item.IsMutuallyExclusive = true;
            item.SubtitleMeta = meta;
            item.IconGeometry = IconGpu;
            item.Kind = TweakActionKind.Registry;
            grp.Items.Add(item);
        }

        return new TweakPageModel
        {
            NavId = "nvidia",
            Eyebrow = "TWEAKS 05",
            Title = "NVIDIA",
            Sections = new()
            {
                new TweakSection { Badge = "01", Title = "KINGPASWEL", Subtitle = "Pick one profile on this page", StatusLabel = "KINGPASWEL", ShowSelectButton = false, Groups = new() { grp } }
            }
        };
    }

    private static TweakPageModel BuildPowerPlanPage()
    {
        var perfGrp = new TweakGroup { Title = "PERFORMANCE", Subtitle = "Pick one plan on this page", HideHeaderCard = true, IsProfileCardGroup = true };
        perfGrp.Items.Add(new TweakItem
        {
            Id = "plan_kingtry",
            Title = "KINGPASWEL",
            Description = "Max performance",
            SubtitleMeta = "155 settings  Complete power plan",
            IconGeometry = IconSliders,
            IsMutuallyExclusive = true,
            Kind = TweakActionKind.PowerPlan
        });

        var lowGrp = new TweakGroup { Title = "LOW POWER", Subtitle = "Pick one plan on this page", HideHeaderCard = true, IsProfileCardGroup = true };
        lowGrp.Items.Add(new TweakItem
        {
            Id = "plan_low",
            Title = "KINGPASWEL Low",
            Description = "Cooler, quieter",
            SubtitleMeta = "29 settings  Complete power plan",
            IconGeometry = IconMoon,
            IsMutuallyExclusive = true,
            Kind = TweakActionKind.PowerPlan
        });

        return new TweakPageModel
        {
            NavId = "powerplan",
            Eyebrow = "TWEAKS 07",
            Title = "Power Plan",
            Sections = new()
            {
                new TweakSection { Badge = "01", Title = "PERFORMANCE", Subtitle = "Pick one plan on this page", StatusLabel = "Performance", ShowSelectButton = false, Groups = new() { perfGrp } },
                new TweakSection { Badge = "02", Title = "LOW POWER", Subtitle = "Pick one plan on this page", StatusLabel = "Low power", ShowSelectButton = false, Groups = new() { lowGrp } }
            }
        };
    }

    private static TweakPageModel BuildTimerPage()
    {
        const string kernel = @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel";
        var grp = new TweakGroup { Title = "Timer Resolution", Subtitle = "Finest timer, always on", IconGeometry = IconTimer };
        grp.Items.Add(Reg("tm_gtrr", "GlobalTimerResolutionRequests", "ให้ตัวจับเวลาละเอียดที่โปรแกรมขอ มีผลทั้งเ...", RegistryHive.LocalMachine, kernel, "GlobalTimerResolutionRequests", RegistryValueKind.DWord, 1, 0, true));
        grp.Items.Add(new TweakItem
        {
            Id = "tm_svc",
            Title = "Timer service",
            Description = "เปิดบริการที่ล็อกตัวจับเวลาไว้ที่ค่าละเอียดสุด",
            DetailLabel = "0.50 ms resolution",
            Kind = TweakActionKind.TimerService
        });

        return new TweakPageModel
        {
            NavId = "timer",
            Eyebrow = "TWEAKS 08",
            Title = "Timer Resolution",
            Sections = new()
            {
                new TweakSection { Badge = "01", Title = "TIMER", Subtitle = "Background service", StatusLabel = "Timer", Groups = new() { grp } }
            }
        };
    }

    private static TweakPageModel BuildWindowsPage()
    {
        const string privacy = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Privacy";
        const string expAdv = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string dcPol = @"SOFTWARE\Policies\Microsoft\Windows\DataCollection";
        const string mmcss = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
        const string games = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";
        const string memMgmt = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
        const string prio = @"SYSTEM\CurrentControlSet\Control\PriorityControl";
        const string gameCfg = @"System\GameConfigStore";
        const string gameDvr = @"SOFTWARE\Microsoft\Windows\CurrentVersion\GameDVR";
        const string gameDvrPol = @"SOFTWARE\Policies\Microsoft\Windows\GameDVR";
        const string dns = @"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters";
        const string pwr = @"SYSTEM\CurrentControlSet\Control\Power";
        const string kernel = @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel";
        const string desktop = @"Control Panel\Desktop";
        const string notif = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Notifications\Settings";

        var privGrp = new TweakGroup { Title = "Privacy & Interface", Subtitle = "Tracking, toasts, animations off", IconGeometry = IconLock };
        privGrp.Items.Add(Reg("w_lang", "HttpAcceptLanguageOptOut", "ไม่บอกเว็บไซต์ว่าเครื่องใช้ภาษาอะไร", RegistryHive.CurrentUser, @"Control Panel\International\User Profile", "HttpAcceptLanguageOptOut", RegistryValueKind.DWord, 1, 0));
        privGrp.Items.Add(Reg("w_mfu", "DisableMFUTracking", "ไม่เก็บว่าเปิดแอพไหนบ่อย", RegistryHive.CurrentUser, expAdv, "Start_TrackProgs", RegistryValueKind.DWord, 0, 1));
        privGrp.Items.Add(Reg("w_ink", "RestrictImplicitInkCollection", "ไม่เก็บลายมือไปพัฒนาระบบ", RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", RegistryValueKind.DWord, 1, 0, true));
        privGrp.Items.Add(Reg("w_txt", "RestrictImplicitTextCollection", "ไม่เก็บสิ่งที่พิมพ์ไปพัฒนาระบบ", RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", RegistryValueKind.DWord, 1, 0, true));
        privGrp.Items.Add(Reg("w_contacts", "HarvestContacts", "ไม่เก็บรายชื่อติดต่อ", RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "AllowInputPersonalization", RegistryValueKind.DWord, 0, 1, true, "TrainedDataStore = 0"));
        privGrp.Items.Add(Reg("w_accept", "AcceptedPrivacyPolicy", "ไม่ยอมให้ใช้ข้อมูลเสียงและการพิมพ์ส่วนตัว", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy", RegistryValueKind.DWord, 0, 1));
        privGrp.Items.Add(Reg("w_siuf", "NumberOfSIUFInPeriod", "ไม่ให้ Windows ถามความคิดเห็น", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", RegistryValueKind.DWord, 0, null, true));
        privGrp.Items.Add(Reg("w_period", "PeriodInNanoSeconds", "ไม่ให้ Windows ถามความคิดเห็น", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Siuf\Rules", "PeriodInNanoSeconds", RegistryValueKind.DWord, 0, null, true));
        privGrp.Items.Add(Reg("w_pubact", "PublishUserActivities", "ไม่เก็บประวัติกิจกรรม", RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", RegistryValueKind.DWord, 0, 1, true));
        privGrp.Items.Add(Reg("w_safe", "SafeSearchMode", "ปิดตัวกรองเนื้อหาผู้ใหญ่ในการค้นหา ไม่ควร...", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\SearchSettings", "SafeSearchMode", RegistryValueKind.DWord, 0, 1));
        privGrp.Items.Add(Reg("w_aad", "IsAADCloudSearchEnabled", "ไม่ค้นหาจากบัญชีที่ทำงานหรือโรงเรียน", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\SearchSettings", "IsAADCloudSearchEnabled", RegistryValueKind.DWord, 0, 1));
        privGrp.Items.Add(Reg("w_msa", "IsMSACloudSearchEnabled", "ไม่ค้นหาจากบัญชี Microsoft", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\SearchSettings", "IsMSACloudSearchEnabled", RegistryValueKind.DWord, 0, 1));
        privGrp.Items.Add(Reg("w_menu", "MenuShowDelay", "เปิดเมนูทันที ไม่หน่วงเวลา", RegistryHive.CurrentUser, desktop, "MenuShowDelay", RegistryValueKind.String, "0", "400"));
        privGrp.Items.Add(Reg("w_toast", "ToastEnabled", "ปิดการแจ้งเตือนของทุกแอพ รวมทั้งแอพแช...", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\PushNotifications", "ToastEnabled", RegistryValueKind.DWord, 0, 1));
        privGrp.Items.Add(Reg("w_tsec", "Windows.SystemToast.SecurityAnd...", "ปิดการแจ้งเตือนความปลอดภัยของ Windo...", RegistryHive.CurrentUser, $@"{notif}\Windows.SystemToast.SecurityAndMaintenance", "Enabled", RegistryValueKind.DWord, 0, 1, true));
        privGrp.Items.Add(Reg("w_tset", "windows.immersivecontrolpanel_c...", "ปิดการแจ้งเตือนจากหน้า Settings", RegistryHive.CurrentUser, $@"{notif}\windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel", "Enabled", RegistryValueKind.DWord, 0, 1, true));
        privGrp.Items.Add(Reg("w_tcap", "Windows.SystemToast.CapabilityAc...", "ปิดการแจ้งเตือนเรื่องสิทธิ์ของแอพ", RegistryHive.CurrentUser, $@"{notif}\Windows.SystemToast.CapabilityAccess", "Enabled", RegistryValueKind.DWord, 0, 1, true));
        privGrp.Items.Add(Reg("w_tsta", "Windows.SystemToast.StartupApp", "ปิดการแจ้งเตือนแอพที่เปิดพร้อมเครื่อง", RegistryHive.CurrentUser, $@"{notif}\Windows.SystemToast.StartupApp", "Enabled", RegistryValueKind.DWord, 0, 1, true));
        privGrp.Items.Add(Reg("w_sub338", "SubscribedContent-338389Enabled", "ปิดคำแนะนำและทิปของ Windows", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", RegistryValueKind.DWord, 0, 1));
        privGrp.Items.Add(Reg("w_scoobe", "ScoobeSystemSettingEnabled", "ปิดหน้าชวนตั้งค่าเครื่องให้เสร็จ", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled", RegistryValueKind.DWord, 0, 1));
        privGrp.Items.Add(Reg("w_news", "AllowNewsAndInterests", "ปิดข่าวและวิดเจ็ตบนแถบงาน", RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds", RegistryValueKind.DWord, 0, 1, true));
        privGrp.Items.Add(Reg("w_bgapps", "GlobalUserDisabled", "ไม่ให้แอพจาก Store ทำงานเบื้องหลัง", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", RegistryValueKind.DWord, 1, 0));
        privGrp.Items.Add(Reg("w_ssense", "AllowStorageSenseGlobal", "ไม่ให้ Windows ลบไฟล์ขยะอัตโนมัติ", RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\StorageSense", "AllowStorageSenseGlobal", RegistryValueKind.DWord, 0, 1, true));
        privGrp.Items.Add(Reg("w_pthrott", "PowerThrottlingOff", "ไม่ให้ Windows ลดความเร็วโปรแกรมเพื่อป...", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", RegistryValueKind.DWord, 1, 0, true));
        privGrp.Items.Add(Reg("w_minanim", "MinAnimate", "ปิดภาพเคลื่อนไหวตอนย่อขยายหน้าต่าง", RegistryHive.CurrentUser, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", RegistryValueKind.String, "0", "1"));
        privGrp.Items.Add(Reg("w_tbanim", "TaskbarAnimations", "ปิดภาพเคลื่อนไหวบนแถบงาน", RegistryHive.CurrentUser, expAdv, "TaskbarAnimations", RegistryValueKind.DWord, 0, 1));
        privGrp.Items.Add(Reg("w_peek", "EnableAeroPeek", "ปิดการแอบดูเดสก์ท็อป (Peek)", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\DWM", "EnableAeroPeek", RegistryValueKind.DWord, 0, 1));
        privGrp.Items.Add(Reg("w_pca", "DisablePCA", "ปิดตัวช่วยโปรแกรมเก่าที่มีปัญหา", RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisablePCA", RegistryValueKind.DWord, 1, 0, true));
        privGrp.Items.Add(Reg("w_ceip", "CEIPEnable", "ไม่ร่วมส่งข้อมูลการใช้งานให้ Microsoft", RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\SQMClient\Windows", "CEIPEnable", RegistryValueKind.DWord, 0, 1, true));
        privGrp.Items.Add(Reg("w_fth", "FTH · Enabled", "ปิดตัวช่วยแก้โปรแกรมที่ค้างบ่อย", RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\FTH", "Enabled", RegistryValueKind.DWord, 0, 1));
        privGrp.Items.Add(Reg("w_hib", "HibernateEnabled", "ปิด Hibernate จะไฮเบอร์เนตไม่ได้ ไม่เหมาะ...", RegistryHive.LocalMachine, pwr, "HibernateEnabled", RegistryValueKind.DWord, 0, 1));
        privGrp.Items.Add(Reg("w_fstart", "HiberbootEnabled", "ปิด Fast Startup ให้ปิดเครื่องจริงทุกครั้ง ล...", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", RegistryValueKind.DWord, 0, 1));
        privGrp.Items.Add(Reg("w_rhelp", "fAllowToGetHelp", "ปิดการขอความช่วยเหลือระยะไกล", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Remote Assistance", "fAllowToGetHelp", RegistryValueKind.DWord, 0, 1, false, "Remote Assistance = 0"));
        privGrp.Items.Add(Reg("w_onedrv", "System.IsPinnedToNameSpaceTree", "ซ่อน OneDrive จากแถบซ้ายของ File Expl...", RegistryHive.CurrentUser, @"Software\Classes\CLSID\{018D5C66-4533-4307-9B53-224DE2ED1FE6}", "System.IsPinnedToNameSpaceTree", RegistryValueKind.DWord, 0, 1, true));
        privGrp.Items.Add(Reg("w_diagt", "DiagTrack · Start", "ปิดบริการส่งข้อมูลการใช้งานให้ Microsoft", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\DiagTrack", "Start", RegistryValueKind.DWord, 4, 2));
        privGrp.Items.Add(Reg("w_telem", "AllowTelemetry", "ส่งข้อมูลการใช้งานให้ Microsoft น้อยที่สุด", RegistryHive.LocalMachine, dcPol, "AllowTelemetry", RegistryValueKind.DWord, 0, 1, true));
        privGrp.Items.Add(Reg("w_otips", "AllowOnlineTips", "ปิดทิปออนไลน์ในหน้า Settings", RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "AllowOnlineTips", RegistryValueKind.DWord, 0, 1, true));
        privGrp.Items.Add(Reg("w_sac", "VerifiedAndReputablePolicyState", "ปิด Smart App Control ของ Windows 11...", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\CI\Policy", "VerifiedAndReputablePolicyState", RegistryValueKind.DWord, 0, 1, true));
        privGrp.Items.Last().IsRisky = true;
        privGrp.Items.Add(Reg("w_dsb", "IsDynamicSearchBoxEnabled", "ไม่แสดงรูปและข่าวในช่องค้นหา", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\SearchSettings", "IsDynamicSearchBoxEnabled", RegistryValueKind.DWord, 0, 1));
        _ = privacy;

        var loggers = new TweakGroup { Title = "Telemetry Loggers", Subtitle = "Background trace logs off", IconGeometry = IconLogs };
        foreach (var name in new[]
        {
            "AppModel", "Cellcore", "Circular Kernel Context Logger", "CloudExperienceHostOobe", "DataMarket",
            "DefenderApiLogger", "DefenderAuditLogger", "DiagLog", "HolographicDevice", "iclsClient", "iclsProxy",
            "LwtNetLog", "Mellanox-Kernel", "Microsoft-Windows-AssignedAccess", "Microsoft-Windows-Setup",
            "NBSMBLOGGER", "PEAuthLog", "RdrLog", "ReadyBoot", "SetupPlatform", "SetupPlatformTel",
            "SocketHeciServer", "SpoolerLogger", "SQMLogger", "TCPIPLOGGER", "TileStore", "Tpm",
            "TPMProvisioningService", "UBPM", "WdiContextLog", "WFP-IPsec Trace", "WifiDriverIHVSession",
            "WifiDriverIHVSessionRepro", "WiFiSession", "WinPhoneCritical"
        })
        {
            loggers.Items.Add(Reg($"lg_{name}", $"{name} · Start", "ไม่ให้ Windows เก็บ log ตัวนี้ตั้งแต่ตอนเปิด...",
                RegistryHive.LocalMachine, $@"SYSTEM\CurrentControlSet\Control\WMI\Autologger\{name}", "Start",
                RegistryValueKind.DWord, 0, 1, false, "All users · Autologger = 0"));
        }
        loggers.Items.Add(Reg("lg_dis3", "DisableThirdPartySuggestions", "ไม่แนะนำแอพของบริษัทอื่น", RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", RegistryValueKind.DWord, 0, 1));
        loggers.Items.Add(Reg("lg_disc", "DisableWindowsConsumerFeatures", "ไม่ให้ Windows ลงแอพแนะนำเอง", RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", RegistryValueKind.DWord, 1, 0, true));

        var sysResp = new TweakGroup { Title = "System Response", Subtitle = "Foreground first, no throttling", IconGeometry = IconBuffer };
        sysResp.Items.Add(Reg("sr_size", "Parameters · Size", "ขนาดหน่วยความจำของระบบแชร์ไฟล์", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters", "Size", RegistryValueKind.DWord, 3, 1, true));
        sysResp.Items.Add(Reg("sr_pth", "PowerThrottlingOff", "ไม่ให้ Windows ลดความเร็วโปรแกรมเพื่อป...", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", RegistryValueKind.DWord, 1, 0, true));
        sysResp.Items.Add(Reg("sr_w32", "Win32PrioritySeparation", "ให้หน้าต่างที่ใช้อยู่ได้เวลา CPU มากกว่างานเบ...", RegistryHive.LocalMachine, prio, "Win32PrioritySeparation", RegistryValueKind.DWord, 38, 2));
        sysResp.Items.Add(Reg("sr_sys", "SystemResponsiveness", "เวลา CPU ที่กันไว้ให้งานเบื้องหลังตอนเล่นสื่อ...", RegistryHive.LocalMachine, mmcss, "SystemResponsiveness", RegistryValueKind.DWord, 0, 20));

        var schedMem = new TweakGroup { Title = "Scheduler & Memory", Subtitle = "Games first, kernel stays in RAM", IconGeometry = IconChip };
        schedMem.Items.Add(Reg("sm_w32", "Win32PrioritySeparation", "ให้หน้าต่างที่ใช้อยู่ได้เวลา CPU มากกว่างานเบ...", RegistryHive.LocalMachine, prio, "Win32PrioritySeparation", RegistryValueKind.DWord, 38, 2));
        schedMem.Items.Add(Reg("sm_sys", "SystemResponsiveness", "เวลา CPU ที่กันไว้ให้งานเบื้องหลังตอนเล่นสื่อ...", RegistryHive.LocalMachine, mmcss, "SystemResponsiveness", RegistryValueKind.DWord, 0, 20));
        schedMem.Items.Add(Reg("sm_net", "NetworkThrottlingIndex", "ไม่จำกัดความเร็วเน็ตระหว่างเล่นสื่อหรือเกม", RegistryHive.LocalMachine, mmcss, "NetworkThrottlingIndex", RegistryValueKind.DWord, unchecked((int)0xFFFFFFFF), 10));
        schedMem.Items.Add(Reg("sm_aon", "AlwaysOn", "ให้ตัวจัดลำดับงานสื่อ (MMCSS) ทำงานตลอด", RegistryHive.LocalMachine, mmcss, "AlwaysOn", RegistryValueKind.DWord, 1, 0, true));
        schedMem.Items.Add(Reg("sm_bg", "Background Only", "บอก Windows ว่างานกลุ่มนี้เป็นงานเบื้องห...", RegistryHive.LocalMachine, games, "Background Only", RegistryValueKind.String, "False", "False"));
        schedMem.Items.Add(Reg("sm_gpu", "GPU Priority", "ลำดับความสำคัญในการใช้การ์ดจอ", RegistryHive.LocalMachine, games, "GPU Priority", RegistryValueKind.DWord, 8, 8));
        schedMem.Items.Add(Reg("sm_gp", "Games · Priority", "ลำดับความสำคัญในการใช้ CPU", RegistryHive.LocalMachine, games, "Priority", RegistryValueKind.DWord, 6, 2));
        schedMem.Items.Add(Reg("sm_sc", "Scheduling Category", "ระดับการจัดคิว CPU ของงานกลุ่มนี้", RegistryHive.LocalMachine, games, "Scheduling Category", RegistryValueKind.String, "High", "Medium"));
        schedMem.Items.Add(Reg("sm_sfio", "SFIO Priority", "ลำดับความสำคัญในการอ่านเขียนดิสก์", RegistryHive.LocalMachine, games, "SFIO Priority", RegistryValueKind.String, "High", "Normal"));
        schedMem.Items.Add(Reg("sm_lsc", "LargeSystemCache", "ให้แรมกับโปรแกรมก่อนแคชไฟล์", RegistryHive.LocalMachine, memMgmt, "LargeSystemCache", RegistryValueKind.DWord, 0, 0));
        schedMem.Items.Add(Reg("sm_dpe", "DisablePagingExecutive", "เก็บแกนของ Windows ไว้ในแรม ควรมีแรม...", RegistryHive.LocalMachine, memMgmt, "DisablePagingExecutive", RegistryValueKind.DWord, 1, 0));

        var rscGrp = new TweakGroup { Title = "RSC Off", Subtitle = "No packet grouping on receive", IconGeometry = IconNic };
        rscGrp.Items.Add(NetCmd("w_rsc", "ReceiveSegmentCoalescing", "ไม่รวมข้อมูลขาเข้าหลายชุดก่อนส่งต่อ", "netsh int tcp set global rsc=disabled", "netsh int tcp set global rsc=enabled"));

        var gDns = new TweakGroup { Title = "Gaming & DNS", Subtitle = "Recording off, DNS cache", IconGeometry = IconGame };
        gDns.Items.Add(Reg("gd_dvr", "GameDVR_Enabled", "ปิดการอัดคลิปเกมเบื้องหลัง", RegistryHive.CurrentUser, gameCfg, "GameDVR_Enabled", RegistryValueKind.DWord, 0, 1));
        gDns.Items.Add(Reg("gd_cap", "AppCaptureEnabled", "ปิดการอัดหน้าจอของ Game Bar", RegistryHive.CurrentUser, gameDvr, "AppCaptureEnabled", RegistryValueKind.DWord, 0, 1));
        gDns.Items.Add(Reg("gd_llmnr", "EnableMulticast", "ปิดการหาชื่อเครื่องแบบ LLMNR ในวงแลน", RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows NT\DNSClient", "EnableMulticast", RegistryValueKind.DWord, 0, 1, true, "DNSClient = 0"));
        gDns.Items.Add(Reg("gd_neg", "NegativeCacheTime", "ไม่จำเว็บที่หาไม่เจอ", RegistryHive.LocalMachine, dns, "NegativeCacheTime", RegistryValueKind.DWord, 0, 5, true));
        gDns.Items.Add(Reg("gd_nsoa", "NegativeSOACacheTime", "ไม่จำเว็บที่หาไม่เจอ", RegistryHive.LocalMachine, dns, "NegativeSOACacheTime", RegistryValueKind.DWord, 0, 120, true));
        gDns.Items.Add(Reg("gd_mneg", "MaxNegativeCacheTtl", "ไม่จำเว็บที่หาไม่เจอ", RegistryHive.LocalMachine, dns, "MaxNegativeCacheTtl", RegistryValueKind.DWord, 0, 5, true));
        gDns.Items.Add(Reg("gd_maxttl", "MaxCacheTtl", "เวลานานสุดที่จำที่อยู่เว็บ", RegistryHive.LocalMachine, dns, "MaxCacheTtl", RegistryValueKind.DWord, 86400, 86400, true));

        var gDvrGrp = new TweakGroup { Title = "Game DVR & Fullscreen", Subtitle = "Recording off, classic fullscreen", IconGeometry = IconGame };
        gDvrGrp.Items.Add(Reg("gf_dvr", "GameDVR_Enabled", "ปิดการอัดคลิปเกมเบื้องหลัง", RegistryHive.CurrentUser, gameCfg, "GameDVR_Enabled", RegistryValueKind.DWord, 0, 1));
        gDvrGrp.Items.Add(Reg("gf_fse", "GameDVR_FSEBehaviorMode", "ใช้โหมดเต็มจอแบบเดิม ไม่ให้ Windows ปรับ...", RegistryHive.CurrentUser, gameCfg, "GameDVR_FSEBehaviorMode", RegistryValueKind.DWord, 2, 0));
        gDvrGrp.Items.Add(Reg("gf_dxgi", "GameDVR_DXGIHonorFSEWindows...", "วิธีที่ Windows จัดการเกมเต็มจอ", RegistryHive.CurrentUser, gameCfg, "GameDVR_DXGIHonorFSEWindowsCompatible", RegistryValueKind.DWord, 1, 0));
        gDvrGrp.Items.Add(Reg("gf_allow", "AllowGameDVR", "ปิดการอัดเกมของ Windows ทั้งเครื่อง", RegistryHive.LocalMachine, gameDvrPol, "AllowGameDVR", RegistryValueKind.DWord, 0, 1, true));
        gDvrGrp.Items.Add(Reg("gf_efse", "GameDVR_EFSEFeatureFlags", "ปิดลูกเล่นเสริมของโหมดเต็มจอ", RegistryHive.CurrentUser, gameCfg, "GameDVR_EFSEFeatureFlags", RegistryValueKind.DWord, 0, 1));

        var pwrGrp = new TweakGroup { Title = "Power Saving Off", Subtitle = "Storage, timers, energy logs", IconGeometry = IconBolt };
        pwrGrp.Items.Add(Reg("wp_gpu", "GpuEnergyDrv · Start", "ปิดตัววัดการใช้ไฟของการ์ดจอ", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\GpuEnergyDrv", "Start", RegistryValueKind.DWord, 4, 1));
        pwrGrp.Items.Add(Reg("wp_aoac", "PlatformAoAcOverride", "ปิด Modern Standby ใช้การ Sleep แบบเดิ...", RegistryHive.LocalMachine, pwr, "PlatformAoAcOverride", RegistryValueKind.DWord, 0, null, true));
        pwrGrp.Items.Add(Reg("wp_eest", "EnergyEstimationEnabled", "ปิดการประเมินการใช้ไฟ", RegistryHive.LocalMachine, pwr, "EnergyEstimationEnabled", RegistryValueKind.DWord, 0, 1, true));
        pwrGrp.Items.Add(Reg("wp_evp", "EventProcessorEnabled", "ปิดตัวประมวลผลเหตุการณ์พลังงาน", RegistryHive.LocalMachine, pwr, "EventProcessorEnabled", RegistryValueKind.DWord, 0, 1, true));
        pwrGrp.Items.Add(Reg("wp_coal", "CoalescingTimerInterval", "ไม่รวมงานตั้งเวลาเพื่อประหยัดไฟ", RegistryHive.LocalMachine, kernel, "CoalescingTimerInterval", RegistryValueKind.DWord, 0, null, true));
        pwrGrp.Items.Add(Reg("wp_hipm", "EnableHIPM", "ไม่ให้สาย SATA ของดิสก์หลับ", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\storahci\Parameters\Device", "EnableHIPM", RegistryValueKind.DWord, 0, 1, true));
        pwrGrp.Items.Add(Reg("wp_dipm", "EnableDIPM", "ไม่ให้สาย SATA ของดิสก์หลับ", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\storahci\Parameters\Device", "EnableDIPM", RegistryValueKind.DWord, 0, 1, true));

        var usbPwr = new TweakGroup { Title = "USB Power Saving", Subtitle = "USB devices always awake", IconGeometry = IconUsb };
        usbPwr.Items.Add(Reg("wu_hub", "USB Root Hub (USB 3.0)", "ไม่ให้ Windows ตัดไฟอุปกรณ์นี้เพื่อประหยัด...", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\USB", "DisableSelectiveSuspend", RegistryValueKind.DWord, 1, 0));

        var pciePwr = new TweakGroup { Title = "PCIe Power Saving", Subtitle = "Link power saving off", IconGeometry = IconChip };
        pciePwr.Items.Add(PowerSub("wpc_aspm", "PCIe link power", "ไม่ให้สาย PCIe (การ์ดจอ, SSD) เข้าโหมดประ...", "SUB_PCIEXPRESS", "ASPM", 0, 2));

        var advKernel = new TweakGroup { Title = "Kernel Tweaks", Subtitle = "Memory, DPC, CPU fixes off", IconGeometry = IconShield };
        advKernel.Items.Add(Reg("ak_sehop", "KernelSEHOPEnabled", "ปิดการป้องกัน SEHOP ของแกน Windows", RegistryHive.LocalMachine, kernel, "KernelSEHOPEnabled", RegistryValueKind.DWord, 0, 1, true));
        advKernel.Items.Last().IsRisky = true; advKernel.Items.Last().RequireRestart = true;
        advKernel.Items.Add(Reg("ak_tsx", "DisableTsx", "ตั้งค่าคำสั่ง TSX ของ CPU Intel", RegistryHive.LocalMachine, kernel, "DisableTsx", RegistryValueKind.DWord, 0, 1, true));
        advKernel.Items.Last().RequireRestart = true;
        advKernel.Items.Add(Reg("ak_dist", "DistributeTimers", "กระจายตัวจับเวลาไปยังคอร์อื่น", RegistryHive.LocalMachine, kernel, "DistributeTimers", RegistryValueKind.DWord, 1, 0, true));
        advKernel.Items.Add(Reg("ak_dpct", "ThreadDpcEnable", "เปิด Threaded DPC เพื่อลด latency", RegistryHive.LocalMachine, kernel, "ThreadDpcEnable", RegistryValueKind.DWord, 1, 0, true));
        advKernel.Items.Add(Reg("ak_split", "SplitLargeCaches", "ค่าขั้นสูง ยังไม่มีคำอธิบาย", RegistryHive.LocalMachine, kernel, "SplitLargeCaches", RegistryValueKind.DWord, 0, null, true));
        advKernel.Items.Add(Reg("ak_mft", "NtfsMftZoneReservation", "สำรองพื้นที่ MFT ของ NTFS", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsMftZoneReservation", RegistryValueKind.DWord, 4, 1, true));
        advKernel.Items.Add(Reg("ak_fso", "FeatureSettingsOverride", "ปิดตัวป้องกันช่องโหว่ CPU (Spectre / Melt...", RegistryHive.LocalMachine, memMgmt, "FeatureSettingsOverride", RegistryValueKind.DWord, 3, null, true));
        advKernel.Items.Last().IsRisky = true; advKernel.Items.Last().RequireRestart = true;
        advKernel.Items.Add(Reg("ak_fsom", "FeatureSettingsOverrideMask", "ปิดตัวป้องกันช่องโหว่ CPU (Spectre / Melt...", RegistryHive.LocalMachine, memMgmt, "FeatureSettingsOverrideMask", RegistryValueKind.DWord, 3, null, true));
        advKernel.Items.Last().IsRisky = true; advKernel.Items.Last().RequireRestart = true;

        var exploitGrp = new TweakGroup { Title = "Exploit Protection", Subtitle = "Turns all of it off", IconGeometry = IconShield };
        exploitGrp.Items.Add(Reg("ex_off", "Exploit Protection", "ปิดตัวป้องกันการเจาะระบบของ Windows (มีความเสี่ยง)", RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "MitigationOptions_KT", RegistryValueKind.DWord, 0, null, true));
        exploitGrp.Items.Last().IsRisky = true; exploitGrp.Items.Last().RequireRestart = true;

        return new TweakPageModel
        {
            NavId = "windows",
            Eyebrow = "TWEAKS 09",
            Title = "Windows",
            Sections = new()
            {
                new TweakSection { Badge = "01", Title = "PRIVACY", Subtitle = "Tracking and background logs", StatusLabel = "Privacy", Groups = new() { privGrp, loggers } },
                new TweakSection { Badge = "02", Title = "PERFORMANCE", Subtitle = "Priority, memory and network", StatusLabel = "Performance", Groups = new() { sysResp, schedMem, rscGrp } },
                new TweakSection { Badge = "03", Title = "GAMING", Subtitle = "Recording, Game Mode and DNS", StatusLabel = "Gaming", Groups = new() { gDns, gDvrGrp } },
                new TweakSection { Badge = "04", Title = "POWER & DEVICES", Subtitle = "Nothing goes to sleep", StatusLabel = "Power & Devices", Groups = new() { pwrGrp, usbPwr, pciePwr } },
                new TweakSection { Badge = "05", Title = "ADVANCED", Subtitle = "Lowers protection", StatusLabel = "Advanced", SelectButtonText = "Clear all", Groups = new() { advKernel, exploitGrp } }
            }
        };
    }
}
