using System.Threading;
using System.Windows;

namespace KingPaswel;

public partial class App : Application
{
    public static string? ScreenshotDir { get; private set; }
    public static string? SelfTestReportPath { get; private set; }
    public static bool StartMinimized { get; private set; }
    public static bool LaunchedAfterUpdate { get; private set; }

    private Mutex? _singleMutex;
    private EventWaitHandle? _wakeEvent;
    private bool _ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        for (int i = 0; i < e.Args.Length; i++)
        {
            if (e.Args[i] == "--screenshots" && i + 1 < e.Args.Length)
                ScreenshotDir = e.Args[i + 1];
            else if (e.Args[i] == "--selftest" && i + 1 < e.Args.Length)
                SelfTestReportPath = e.Args[i + 1];
            else if (e.Args[i] == "--minimized")
                StartMinimized = true;
            else if (e.Args[i] == "--updated")
                LaunchedAfterUpdate = true;
        }

        // Single-instance guard so relaunching brings up the window hidden in System Tray
        if (string.IsNullOrWhiteSpace(ScreenshotDir) && string.IsNullOrWhiteSpace(SelfTestReportPath))
        {
            const string mutexName = @"Local\KingPaswelSuite_SingleInstance";
            const string wakeName = @"Local\KingPaswelSuite_WakeEvent";

            _singleMutex = new Mutex(true, mutexName, out _ownsMutex);
            _wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, wakeName);

            // When relaunched by the in-app updater, wait briefly for the previous process to release the mutex
            if (!_ownsMutex && LaunchedAfterUpdate)
            {
                try
                {
                    _ownsMutex = _singleMutex.WaitOne(TimeSpan.FromSeconds(8));
                }
                catch (AbandonedMutexException)
                {
                    _ownsMutex = true;
                }
                catch { }
            }

            if (!_ownsMutex)
            {
                try { _wakeEvent.Set(); } catch { }
                Shutdown();
                return;
            }

            // Background waiter to restore window when another launch requests it
            var wake = _wakeEvent;
            new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        wake.WaitOne();
                        Dispatcher.BeginInvoke(() =>
                        {
                            if (Current?.MainWindow is MainWindow mw)
                                mw.BringToFrontFromExternalLaunch();
                        });
                    }
                    catch { break; }
                }
            })
            { IsBackground = true }.Start();
        }

        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_ownsMutex)
        {
            try { _singleMutex?.ReleaseMutex(); } catch { }
        }
        _singleMutex?.Dispose();
        _wakeEvent?.Dispose();
        base.OnExit(e);
    }
}
