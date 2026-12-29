using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace KingPaswel.Services;

public class IrqDeviceInfo
{
    public string DeviceType { get; set; } = "GPU"; // GPU | NIC
    public string Name { get; set; } = "";
    public string InstancePath { get; set; } = ""; // relative to Enum\PCI
    public string ShortId { get; set; } = "";
    public bool MsiSupported { get; set; }
    public int DevicePolicy { get; set; } // 0 = default, 4 = SpecifiedProcessors
    public ulong AffinityMask { get; set; } // 0 = default / all

    public bool IsPinnedOffCore0 => DevicePolicy == 4 && AffinityMask > 0 && (AffinityMask & 1UL) == 0;
    public string MsiBadge => MsiSupported ? "MSI ON" : "MSI OFF";
    public string PolicyText => DevicePolicy == 4 && AffinityMask > 0
        ? $"Core Mask 0x{AffinityMask:X} ({FormatCores(AffinityMask)})"
        : "Default (รวม Core 0)";
    public string StatusTag => IsPinnedOffCore0 ? "OPTIMIZED" : "ON CORE 0";
    public string StatusColorHex => IsPinnedOffCore0 ? "#4ADE80" : "#F59E0B";

    private static string FormatCores(ulong mask)
    {
        var list = new List<string>();
        for (int i = 0; i < Math.Min(64, Environment.ProcessorCount); i++)
        {
            if ((mask & (1UL << i)) != 0) list.Add($"C{i}");
        }
        return list.Count == 0 ? "Auto" : string.Join(",", list);
    }
}

/// <summary>
/// Inspects and configures PCI GPU &amp; Network Adapter IRQ Affinity &amp; MSI mode
/// via HKLM\SYSTEM\CurrentControlSet\Enum\PCI\...\Device Parameters\Interrupt Management.
/// </summary>
public sealed class InterruptAffinityService
{
    private const string PciEnumRoot = @"SYSTEM\CurrentControlSet\Enum\PCI";
    private const string GpuClassGuid = "{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const string NicClassGuid = "{4d36e972-e325-11ce-bfc1-08002be10318}";

    public int CoreCount => Math.Max(1, Environment.ProcessorCount);

    public List<IrqDeviceInfo> ScanDevices()
    {
        var list = new List<IrqDeviceInfo>();
        try
        {
            using var pci = Registry.LocalMachine.OpenSubKey(PciEnumRoot);
            if (pci == null) return list;

            foreach (var devId in pci.GetSubKeyNames())
            {
                using var devKey = pci.OpenSubKey(devId);
                if (devKey == null) continue;

                foreach (var instId in devKey.GetSubKeyNames())
                {
                    using var instKey = devKey.OpenSubKey(instId);
                    if (instKey == null) continue;

                    string cls = instKey.GetValue("ClassGUID")?.ToString() ?? "";
                    string type = cls.Equals(GpuClassGuid, StringComparison.OrdinalIgnoreCase) ? "GPU"
                                : cls.Equals(NicClassGuid, StringComparison.OrdinalIgnoreCase) ? "NIC"
                                : "";
                    if (string.IsNullOrEmpty(type)) continue;

                    string rawName = instKey.GetValue("FriendlyName")?.ToString()
                                     ?? instKey.GetValue("DeviceDesc")?.ToString()
                                     ?? devId;
                    string name = CleanDeviceDesc(rawName);
                    if (type == "NIC" && IsVirtualNic(name)) continue;

                    bool msi = false;
                    int policy = 0;
                    ulong mask = 0;

                    using (var msiKey = instKey.OpenSubKey(@"Device Parameters\Interrupt Management\MessageSignaledInterruptProperties"))
                    {
                        if (msiKey?.GetValue("MSISupported") is int mv) msi = mv == 1;
                    }
                    using (var affKey = instKey.OpenSubKey(@"Device Parameters\Interrupt Management\Affinity Policy"))
                    {
                        if (affKey != null)
                        {
                            if (affKey.GetValue("DevicePolicy") is int pv) policy = pv;
                            if (affKey.GetValue("AssignmentSetOverride") is byte[] bytes && bytes.Length > 0)
                                mask = BytesToMask(bytes);
                        }
                    }

                    list.Add(new IrqDeviceInfo
                    {
                        DeviceType = type,
                        Name = name,
                        InstancePath = $@"{PciEnumRoot}\{devId}\{instId}",
                        ShortId = $"{devId}\\{instId}",
                        MsiSupported = msi,
                        DevicePolicy = policy,
                        AffinityMask = mask
                    });
                }
            }
        }
        catch { }

        return list.OrderBy(d => d.DeviceType == "GPU" ? 0 : 1).ThenBy(d => d.Name).ToList();
    }

    public ulong GetRecommendedMask(string deviceType)
    {
        int cores = CoreCount;
        if (cores <= 1) return 1UL;
        if (cores == 2) return 1UL << 1; // Only core 1 avoids core 0
        // Separate GPU & NIC onto different non-0 cores
        if (deviceType == "GPU") return 1UL << (cores - 1);
        return 1UL << Math.Max(1, cores - 2);
    }

    public (bool ok, string msg) SetAffinityMask(IrqDeviceInfo dev, ulong? mask)
    {
        if (!TweakEngine.IsAdministrator())
            return (false, "ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่อแก้ไข IRQ Affinity");
        try
        {
            string sub = $@"{dev.InstancePath}\Device Parameters\Interrupt Management\Affinity Policy";
            if (!mask.HasValue || mask.Value == 0)
            {
                using var k = Registry.LocalMachine.OpenSubKey(sub, true);
                if (k != null)
                {
                    k.DeleteValue("DevicePolicy", false);
                    k.DeleteValue("AssignmentSetOverride", false);
                }
                dev.DevicePolicy = 0;
                dev.AffinityMask = 0;
                return (true, $"คืนค่า IRQ เริ่มต้นให้ {dev.Name} แล้ว (รีสตาร์ตเครื่องเพื่อให้มีผล)");
            }

            using var key = Registry.LocalMachine.CreateSubKey(sub, true);
            if (key == null) return (false, "ไม่สามารถเปิดคีย์ Affinity Policy ได้");

            byte[] bytes = MaskToBytes(mask.Value);
            key.SetValue("DevicePolicy", 4, RegistryValueKind.DWord);
            key.SetValue("AssignmentSetOverride", bytes, RegistryValueKind.Binary);
            dev.DevicePolicy = 4;
            dev.AffinityMask = mask.Value;
            return (true, $"ตั้ง IRQ ของ {dev.Name} เป็น 0x{mask.Value:X} แล้ว (รีสตาร์ตเครื่องเพื่อให้มีผล)");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
        {
            return (false, "ต้องเปิดโปรแกรมแบบ Run as Administrator (สิทธิ์ไม่เพียงพอ)");
        }
        catch (Exception ex)
        {
            return (false, $"ตั้งค่า IRQ ล้มเหลว: {ex.Message}");
        }
    }

    public (bool ok, string msg) SetMsiMode(IrqDeviceInfo dev, bool enable)
    {
        if (!TweakEngine.IsAdministrator())
            return (false, "ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่อเปลี่ยน MSI Mode");
        try
        {
            string sub = $@"{dev.InstancePath}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties";
            using var key = Registry.LocalMachine.CreateSubKey(sub, true);
            if (key == null) return (false, "ไม่สามารถเปิดคีย์ MSI ได้");
            key.SetValue("MSISupported", enable ? 1 : 0, RegistryValueKind.DWord);
            dev.MsiSupported = enable;
            return (true, $"{(enable ? "เปิด" : "ปิด")} MSI Mode สำหรับ {dev.Name} แล้ว (รีสตาร์ตเครื่องเพื่อให้มีผล)");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
        {
            return (false, "ต้องเปิดโปรแกรมแบบ Run as Administrator");
        }
        catch (Exception ex)
        {
            return (false, $"เปลี่ยน MSI Mode ล้มเหลว: {ex.Message}");
        }
    }

    private static string CleanDeviceDesc(string raw)
    {
        // Strip INF prefix like "@oem12.inf,%desc%;Realtek PCIe GbE"
        int semi = raw.LastIndexOf(';');
        if (semi >= 0 && semi < raw.Length - 1)
            raw = raw[(semi + 1)..];
        return Regex.Replace(raw, @"\(R\)|\(TM\)", "").Trim();
    }

    private static bool IsVirtualNic(string name) =>
        name.Contains("WAN Miniport", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Loopback", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("TAP-", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Npcap", StringComparison.OrdinalIgnoreCase);

    public static byte[] MaskToBytes(ulong mask)
    {
        var full = BitConverter.GetBytes(mask);
        // Trim trailing zero bytes (keep at least 1 byte)
        int len = full.Length;
        while (len > 1 && full[len - 1] == 0) len--;
        return full[..len];
    }

    public static ulong BytesToMask(byte[] bytes)
    {
        ulong result = 0;
        for (int i = 0; i < Math.Min(8, bytes.Length); i++)
            result |= ((ulong)bytes[i]) << (8 * i);
        return result;
    }
}
