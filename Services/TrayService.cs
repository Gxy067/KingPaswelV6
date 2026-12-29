using System.Drawing;
using System.IO;
using System.Windows;
using WinForms = System.Windows.Forms;

namespace KingPaswel.Services;

/// <summary>
/// Manages the Windows System Tray icon and right-click context menu so KingPaswel
/// can stay minimized keeping Timer Resolution 0.5 ms and Game Booster active.
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly WinForms.NotifyIcon _icon;
    private readonly WinForms.ToolStripMenuItem _timerItem;
    private readonly WinForms.ToolStripMenuItem _gameBoostItem;
    private bool _disposed;

    public event Action? OpenRequested;
    public event Action? BoostRamRequested;
    public event Action<bool>? TimerToggled;
    public event Action<bool>? GameBoosterToggled;
    public event Action? ExitRequested;

    public TrayService()
    {
        Icon appIcon;
        try
        {
            var sri = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/kingpaswel.ico"));
            using Stream? s = sri?.Stream;
            appIcon = s != null ? new Icon(s) : SystemIcons.Application;
        }
        catch
        {
            appIcon = SystemIcons.Application;
        }

        var menu = new WinForms.ContextMenuStrip
        {
            BackColor = Color.FromArgb(16, 17, 24),
            ForeColor = Color.White,
            ShowImageMargin = false
        };

        var openItem = new WinForms.ToolStripMenuItem("Open KingPaswel") { ForeColor = Color.FromArgb(255, 193, 77), Font = new Font("Segoe UI", 9f, System.Drawing.FontStyle.Bold) };
        openItem.Click += (_, _) => OpenRequested?.Invoke();

        var boostItem = new WinForms.ToolStripMenuItem("Boost RAM Now") { ForeColor = Color.White };
        boostItem.Click += (_, _) => BoostRamRequested?.Invoke();

        _timerItem = new WinForms.ToolStripMenuItem("Timer 0.5 ms") { CheckOnClick = true, ForeColor = Color.White };
        _timerItem.Click += (_, _) => TimerToggled?.Invoke(_timerItem.Checked);

        _gameBoostItem = new WinForms.ToolStripMenuItem("Auto Game Booster") { CheckOnClick = true, Checked = true, ForeColor = Color.White };
        _gameBoostItem.Click += (_, _) => GameBoosterToggled?.Invoke(_gameBoostItem.Checked);

        var exitItem = new WinForms.ToolStripMenuItem("Exit KingPaswel") { ForeColor = Color.FromArgb(248, 113, 113) };
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(openItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(boostItem);
        menu.Items.Add(_timerItem);
        menu.Items.Add(_gameBoostItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        _icon = new WinForms.NotifyIcon
        {
            Icon = appIcon,
            Text = $"KingPaswel v{UpdateService.CurrentVersion} · Background Ready",
            ContextMenuStrip = menu,
            Visible = false
        };
        _icon.DoubleClick += (_, _) => OpenRequested?.Invoke();
    }

    public void Show(string? balloonText = null)
    {
        if (_disposed) return;
        _icon.Visible = true;
        if (!string.IsNullOrWhiteSpace(balloonText))
        {
            _icon.ShowBalloonTip(3000, "KingPaswel", balloonText, WinForms.ToolTipIcon.Info);
        }
    }

    public void ShowWarning(string title, string balloonText)
    {
        if (_disposed) return;
        _icon.Visible = true;
        _icon.ShowBalloonTip(4500, title, balloonText, WinForms.ToolTipIcon.Warning);
    }

    public void Hide()
    {
        if (_disposed) return;
        _icon.Visible = false;
    }

    public void SyncStates(bool timerActive, bool gameBoosterOn)
    {
        if (_disposed) return;
        _timerItem.Checked = timerActive;
        _gameBoostItem.Checked = gameBoosterOn;
        _icon.Text = timerActive
            ? $"KingPaswel v{UpdateService.CurrentVersion} · Timer 0.5ms ON"
            : $"KingPaswel v{UpdateService.CurrentVersion} · Background Ready";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _icon.Visible = false;
        _icon.Dispose();
    }
}
