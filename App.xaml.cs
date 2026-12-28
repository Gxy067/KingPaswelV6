using System.Windows;

namespace KingPaswel;

public partial class App : Application
{
    public static string? ScreenshotDir { get; private set; }
    public static string? SelfTestReportPath { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        for (int i = 0; i < e.Args.Length; i++)
        {
            if (e.Args[i] == "--screenshots" && i + 1 < e.Args.Length)
                ScreenshotDir = e.Args[i + 1];
            else if (e.Args[i] == "--selftest" && i + 1 < e.Args.Length)
                SelfTestReportPath = e.Args[i + 1];
        }
        base.OnStartup(e);
    }
}
