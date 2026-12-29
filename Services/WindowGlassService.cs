using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace KingPaswel.Services;

/// <summary>
/// Applies real window transparency (WS_EX_LAYERED + SetLayeredWindowAttributes) and
/// native Windows 11 DWM Mica/Acrylic backdrop (with Windows 10 fallback)
/// WITHOUT setting AllowsTransparency="True" — preserving hardware acceleration &amp; crisp text.
/// </summary>
public static class WindowGlassService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public int GradientColor; // ABGR
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_LAYERED = 0x00080000;
    private const uint LWA_ALPHA = 0x00000002;

    private const int WCA_ACCENT_POLICY = 19;
    private const int ACCENT_DISABLED = 0;
    private const int ACCENT_ENABLE_BLURBEHIND = 3;

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void Apply(Window window, bool enabled, string style, double windowOpacity, byte r, byte g, byte b)
    {
        if (window == null) return;
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            // 1. Real Win32 Layered Window Alpha (works cleanly even when AllowsTransparency=False)
            byte alpha = enabled
                ? (byte)Math.Clamp(Math.Round(windowOpacity * 255.0), 165, 255)
                : (byte)255;

            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            if (alpha < 255)
            {
                if ((exStyle & WS_EX_LAYERED) == 0)
                    SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_LAYERED);
                SetLayeredWindowAttributes(hwnd, 0, alpha, LWA_ALPHA);
            }
            else if ((exStyle & WS_EX_LAYERED) != 0)
            {
                SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);
                SetWindowLong(hwnd, GWL_EXSTYLE, exStyle & ~WS_EX_LAYERED);
            }

            // 2. Dark mode titlebar/frame hint
            int dark = 1;
            try { DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)); } catch { }

            // 3. Modern Windows 11 DWM System Backdrop (Build >= 22621), safe fallback on Win 10
            if (Environment.OSVersion.Version.Build >= 22621)
            {
                int backdrop = !enabled || style == "none" ? 1 : (style == "acrylic" ? 3 : 2);
                try { DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int)); } catch { }
            }
            else
            {
                // Avoid ACCENT_ENABLE_ACRYLICBLURBEHIND deadlock on older builds; use safe BLURBEHIND
                int accentState = (!enabled || style == "none") ? ACCENT_DISABLED : ACCENT_ENABLE_BLURBEHIND;
                int abgr = (0xC0 << 24) | (b << 16) | (g << 8) | r;
                var accent = new AccentPolicy
                {
                    AccentState = accentState,
                    AccentFlags = accentState == ACCENT_DISABLED ? 0 : 2,
                    GradientColor = abgr
                };
                int size = Marshal.SizeOf(accent);
                IntPtr ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    var data = new WindowCompositionAttributeData
                    {
                        Attribute = WCA_ACCENT_POLICY,
                        SizeOfData = size,
                        Data = ptr
                    };
                    SetWindowCompositionAttribute(hwnd, ref data);
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
        }
        catch { }
    }
}
