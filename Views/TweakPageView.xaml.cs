using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using KingPaswel.Controls;
using KingPaswel.Models;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class TweakPageView : UserControl
{
    private TweakPageModel? _page;
    private readonly DnsService _dns = new();
    private readonly PowerPlanService _powerPlan = new();
    private readonly List<(TweakItem item, Border card, Border bar, ToggleButton toggle)> _cardRefs = new();
    private readonly List<(TweakGroup grp, TextBlock countText, ToggleButton master)> _groupRefs = new();

    public event Action<TweakPageModel, bool>? ApplyRequested;
    public event Action<TweakPageModel>? RestoreRequested;
    public event Action<bool>? ToggleClicked;
    public event Action<string>? LogRequested;
    public event Action? PowerPlanChanged;

    public int RenderedCardCount => _cardRefs.Count;
    public int RenderedGroupCount => _groupRefs.Count;
    public string ApplyButtonText => BtnApply.Content?.ToString() ?? "";
    public bool IsPendingBannerVisible => PendingBanner.Visibility == Visibility.Visible;
    public bool IsDnsPanelVisible => DnsPanel.Visibility == Visibility.Visible;
    public bool IsPowerPlanPanelVisible => PowerPlanPanel.Visibility == Visibility.Visible;
    public int PowerPlanCount => CmbPowerPlans.Items.Count;
    public void SetSearchQuery(string q) => TxtSearch.Text = q;
    public void SetActionButtonsEnabled(bool enabled)
    {
        BtnApply.IsEnabled = enabled;
        BtnRestore.IsEnabled = enabled;
    }
    public bool SimulateToggleFirstCard()
    {
        if (_cardRefs.Count == 0) return false;
        var first = _cardRefs[0];
        bool before = first.item.IsEnabled;
        HandleItemToggle(first.item, !before);
        return first.item.IsEnabled == !before;
    }
    public bool SimulateSelectAllAndRevert()
    {
        if (_page == null || _page.Sections.Count == 0) return false;
        var all = _page.Sections[0].Groups.SelectMany(g => g.Items).ToList();
        if (all.Count == 0) return false;
        var backup = all.Select(i => i.IsEnabled).ToList();
        foreach (var it in all) it.IsEnabled = true;
        RefreshVisuals();
        bool allOn = all.All(i => i.IsEnabled);
        for (int i = 0; i < all.Count; i++) all[i].IsEnabled = backup[i];
        RefreshVisuals();
        return allOn;
    }
    public bool SimulateExclusiveSwitch()
    {
        var excl = _cardRefs.Where(r => r.item.IsMutuallyExclusive).ToList();
        if (excl.Count < 2) return false;
        var backup = excl.Select(r => r.item.IsEnabled).ToList();
        HandleItemToggle(excl[0].item, true);
        bool onlyFirst = excl[0].item.IsEnabled && excl.Skip(1).All(r => !r.item.IsEnabled);
        HandleItemToggle(excl[1].item, true);
        bool onlySecond = !excl[0].item.IsEnabled && excl[1].item.IsEnabled;
        for (int i = 0; i < excl.Count; i++) excl[i].item.IsEnabled = backup[i];
        RefreshVisuals();
        return onlyFirst && onlySecond;
    }

    public TweakPageView()
    {
        InitializeComponent();
    }

    public void LoadPage(TweakPageModel page)
    {
        _page = page;
        TxtEyebrow.Text = $"{page.Eyebrow} // KINGPASWEL";
        TxtPageTitle.Text = page.Title;
        TxtSearch.Text = "";
        TxtInspectDesc.Text = "ชี้ที่การตั้งค่าเพื่อดูรายละเอียด";
        TxtInspectDetail.Text = "";
        DnsPanel.Visibility = page.NavId == "network" ? Visibility.Visible : Visibility.Collapsed;
        if (page.NavId == "network") RefreshDnsInfo();
        PowerPlanPanel.Visibility = page.NavId == "powerplan" ? Visibility.Visible : Visibility.Collapsed;
        if (page.NavId == "powerplan") RefreshPowerPlanPanel();
        RenderPage("");
        RefreshStatusPanel();
        MainScroll.ScrollToTop();
    }

    public void RefreshPowerPlanPanel()
    {
        TxtPowHeader.Text = AppSettingsService.T("จัดการแผนพลังงาน (ส่งออก / นำเข้า .pow)", "Power Plan Manager (Export / Import .pow)");
        BtnPowActivate.Content = AppSettingsService.T("เปิดใช้งาน", "Activate");
        BtnPowExport.Content = AppSettingsService.T("ส่งออก .pow", "Export .pow");
        BtnPowImport.Content = AppSettingsService.T("นำเข้า .pow", "Import .pow");
        BtnPowDelete.Content = AppSettingsService.T("ลบ", "Delete");

        var plans = _powerPlan.ListPlans();
        CmbPowerPlans.ItemsSource = plans;
        var active = plans.FirstOrDefault(p => p.IsActive);
        if (active != null)
        {
            CmbPowerPlans.SelectedItem = active;
            TxtPowActive.Text = $"Active: {active.Name}";
        }
        else if (plans.Count > 0)
        {
            CmbPowerPlans.SelectedIndex = 0;
            TxtPowActive.Text = "Active: —";
        }
    }

    private void BtnPowActivate_Click(object sender, RoutedEventArgs e)
    {
        if (CmbPowerPlans.SelectedItem is not PowerPlanEntry plan) return;
        var (ok, msg) = _powerPlan.ActivatePlan(plan);
        TxtPowStatus.Text = msg;
        LogRequested?.Invoke(msg);
        if (ok)
        {
            RefreshPowerPlanPanel();
            PowerPlanChanged?.Invoke();
        }
    }

    private void BtnPowExport_Click(object sender, RoutedEventArgs e)
    {
        if (CmbPowerPlans.SelectedItem is not PowerPlanEntry plan) return;
        string safeName = string.Concat(plan.Name.Split(System.IO.Path.GetInvalidFileNameChars())).Trim();
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "PowerPlan";

        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = AppSettingsService.T("ส่งออกแผนพลังงาน (.pow)", "Export Power Plan (.pow)"),
            Filter = "Windows Power Plan (*.pow)|*.pow",
            FileName = $"{safeName}.pow"
        };
        if (dlg.ShowDialog() != true) return;

        var (_, msg) = _powerPlan.ExportPlan(plan, dlg.FileName);
        TxtPowStatus.Text = msg;
        LogRequested?.Invoke(msg);
    }

    private void BtnPowImport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = AppSettingsService.T("นำเข้าแผนพลังงาน (.pow)", "Import Power Plan (.pow)"),
            Filter = "Windows Power Plan (*.pow)|*.pow"
        };
        if (dlg.ShowDialog() != true) return;

        var (ok, _, msg) = _powerPlan.ImportPlan(dlg.FileName, activateAfter: true);
        TxtPowStatus.Text = msg;
        LogRequested?.Invoke(msg);
        if (ok)
        {
            RefreshPowerPlanPanel();
            PowerPlanChanged?.Invoke();
        }
    }

    private void BtnPowDelete_Click(object sender, RoutedEventArgs e)
    {
        if (CmbPowerPlans.SelectedItem is not PowerPlanEntry plan) return;
        if (plan.IsActive || PowerPlanService.IsBuiltIn(plan.Guid))
        {
            TxtPowStatus.Text = AppSettingsService.T(
                "ไม่สามารถลบแผนพลังงานที่กำลังใช้งานอยู่ หรือแผนมาตรฐานของ Windows ได้",
                "Cannot delete active or built-in Windows power plans");
            return;
        }
        if (MessageBox.Show(
                AppSettingsService.T($"ต้องการลบแผนพลังงาน '{plan.Name}' หรือไม่?", $"Delete power plan '{plan.Name}'?"),
                AppSettingsService.T("ยืนยันการลบ", "Confirm Delete"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        var (ok, msg) = _powerPlan.DeletePlan(plan);
        TxtPowStatus.Text = msg;
        LogRequested?.Invoke(msg);
        if (ok)
        {
            RefreshPowerPlanPanel();
            PowerPlanChanged?.Invoke();
        }
    }

    private void RefreshDnsInfo()
    {
        var (iface, dns) = _dns.GetActiveAdapterInfo();
        TxtDnsCurrent.Text = $"{iface}  |  DNS: {dns}";
    }

    private async void BtnDnsPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string id) return;
        var preset = DnsService.Presets.FirstOrDefault(p => p.Id == id);
        if (preset == null) return;
        TxtPingResult.Text = $"กำลังตั้งค่า DNS เป็น {preset.Label}...";
        var (ok, msg) = await Task.Run(() => _dns.ApplyPreset(preset));
        TxtPingResult.Text = msg;
        LogRequested?.Invoke(msg);
        if (ok) RefreshDnsInfo();
    }

    private async void BtnDnsRace_Click(object sender, RoutedEventArgs e)
    {
        BtnDnsRace.IsEnabled = false;
        TxtPingResult.Text = "กำลังแข่งความเร็ว Cloudflare / Google / Quad9 / OpenDNS...";
        var results = await _dns.RaceAllDnsAsync(3);
        var summary = string.Join("  |  ", results.Select(r =>
            r.Result.Success
                ? $"{(r.IsWinner ? "★ " : "")}{r.Preset.Primary}: {r.Result.AvgMs:0.0}ms"
                : $"{r.Preset.Primary}: Timeout"));

        var winner = results.FirstOrDefault(r => r.IsWinner);
        if (winner != null)
        {
            var (ok, applyMsg) = await Task.Run(() => _dns.ApplyPreset(winner.Preset));
            TxtPingResult.Text = $"{summary}\n→ แนะนำ: {winner.Preset.Label} ({winner.Result.AvgMs:0.0} ms){(ok ? " · สลับให้อัตโนมัติแล้ว!" : " · " + applyMsg)}";
            LogRequested?.Invoke($"DNS Race: {summary} -> Winner={winner.Preset.Label}");
            if (ok) RefreshDnsInfo();
        }
        else
        {
            TxtPingResult.Text = "ไม่สามารถทดสอบ DNS ได้ในขณะนี้";
        }
        BtnDnsRace.IsEnabled = true;
    }

    private async void BtnPingTest_Click(object sender, RoutedEventArgs e)
    {
        BtnPingTest.IsEnabled = false;
        TxtPingResult.Text = "กำลังวัดค่า Ping & Jitter (1.1.1.1)...";
        var res = await _dns.PingTestAsync("1.1.1.1", 5);
        TxtPingResult.Text = $"[1.1.1.1] {res.Summary}";
        LogRequested?.Invoke($"Ping Test [1.1.1.1]: {res.Summary}");
        BtnPingTest.IsEnabled = true;
    }

    private async void BtnFlushDns_Click(object sender, RoutedEventArgs e)
    {
        BtnFlushDns.IsEnabled = false;
        var (_, msg) = await Task.Run(() => _dns.FlushDns());
        TxtPingResult.Text = msg;
        LogRequested?.Invoke(msg);
        BtnFlushDns.IsEnabled = true;
    }

    public void RefreshVisuals()
    {
        if (_page == null) return;
        foreach (var (item, card, bar, toggle) in _cardRefs)
        {
            UpdateCardVisual(item, card, bar);
            if (toggle.IsChecked != item.IsEnabled)
                toggle.IsChecked = item.IsEnabled;
        }
        foreach (var (grp, countText, master) in _groupRefs)
        {
            grp.RefreshStats();
            countText.Text = grp.CountText;
            if (master.IsChecked != grp.MasterOn)
                master.IsChecked = grp.MasterOn;
        }
        RefreshStatusPanel();
    }

    public void RefreshTheme()
    {
        if (_page == null) return;
        if (_page.NavId == "powerplan") RefreshPowerPlanPanel();
        RenderPage(TxtSearch.Text);
        Gauge.InvalidateVisual();
        RefreshStatusPanel();
    }

    private void RenderPage(string query)
    {
        SectionsPanel.Children.Clear();
        _cardRefs.Clear();
        _groupRefs.Clear();
        if (_page == null) return;

        string q = query.Trim();

        foreach (var section in _page.Sections)
        {
            var visibleGroups = new List<(TweakGroup grp, List<TweakItem> items)>();
            foreach (var grp in section.Groups)
            {
                var items = string.IsNullOrEmpty(q)
                    ? grp.Items.ToList()
                    : grp.Items.Where(i =>
                        i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        i.Description.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
                if (items.Count > 0)
                    visibleGroups.Add((grp, items));
            }
            if (visibleGroups.Count == 0) continue;

            // Section Header
            var secHeader = new Grid { Margin = new Thickness(2, 6, 0, 10) };
            secHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            secHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            secHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var badge = new Border
            {
                Background = (Brush)FindResource("AmberGradient"),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 10, 0),
                Child = new TextBlock
                {
                    Text = section.Badge,
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(10, 10, 12)),
                    FontFamily = (FontFamily)FindResource("MonoFont")
                }
            };
            titleStack.Children.Add(badge);
            titleStack.Children.Add(new TextBlock
            {
                Text = section.Title,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            if (!string.IsNullOrEmpty(section.Subtitle))
            {
                titleStack.Children.Add(new TextBlock
                {
                    Text = section.Subtitle,
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.FromRgb(132, 138, 160)),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            Grid.SetColumn(titleStack, 0);
            secHeader.Children.Add(titleStack);

            var line = new Border
            {
                Height = 1,
                Background = new SolidColorBrush(Color.FromRgb(38, 41, 56)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 12, 0)
            };
            Grid.SetColumn(line, 1);
            secHeader.Children.Add(line);

            if (section.ShowSelectButton)
            {
                var btnSel = new Button
                {
                    Content = section.SelectButtonText,
                    Style = (Style)FindResource("DarkGlassButton"),
                    Padding = new Thickness(12, 4, 12, 4),
                    FontSize = 11
                };
                btnSel.Click += (_, _) =>
                {
                    bool turnOn = section.SelectButtonText != "Clear all";
                    var allItems = section.Groups.SelectMany(g => g.Items).ToList();
                    if (turnOn && allItems.All(i => i.IsEnabled)) turnOn = false;
                    foreach (var grpInSec in section.Groups)
                    {
                        bool anyExcl = grpInSec.Items.Any(i => i.IsMutuallyExclusive);
                        if (turnOn && anyExcl)
                        {
                            for (int idx = 0; idx < grpInSec.Items.Count; idx++)
                                grpInSec.Items[idx].IsEnabled = idx == 0;
                        }
                        else
                        {
                            foreach (var it in grpInSec.Items) it.IsEnabled = turnOn;
                        }
                    }
                    ToggleClicked?.Invoke(turnOn);
                    RefreshVisuals();
                };
                Grid.SetColumn(btnSel, 2);
                secHeader.Children.Add(btnSel);
            }
            SectionsPanel.Children.Add(secHeader);

            foreach (var (grp, items) in visibleGroups)
            {
                if (grp.IsProfileCardGroup)
                {
                    var grid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 16) };
                    foreach (var item in items)
                        grid.Children.Add(BuildProfileCard(item));
                    SectionsPanel.Children.Add(grid);
                    continue;
                }

                var cardsGrid = new UniformGrid
                {
                    Columns = 2,
                    Visibility = grp.IsExpanded ? Visibility.Visible : Visibility.Collapsed,
                    Margin = new Thickness(0, 0, 0, 14)
                };

                if (!grp.HideHeaderCard)
                    SectionsPanel.Children.Add(BuildGroupHeaderCard(grp, cardsGrid));

                foreach (var item in items)
                    cardsGrid.Children.Add(BuildTweakCard(item));

                SectionsPanel.Children.Add(cardsGrid);
            }
        }
    }

    private Border BuildGroupHeaderCard(TweakGroup grp, FrameworkElement body)
    {
        bool anyOn = grp.Items.Any(i => i.IsAppliedOnMachine);
        var th = AppSettingsService.CurrentTheme;
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(18, 20, 28)),
            BorderBrush = new SolidColorBrush(anyOn ? th.BorderTint : Color.FromRgb(42, 45, 62)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(13, 10, 13, 10),
            Margin = new Thickness(0, 0, 0, 8),
            Cursor = Cursors.Hand
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconBox = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(10),
            Background = anyOn ? (Brush)FindResource("AmberGradient") : new SolidColorBrush(Color.FromRgb(28, 30, 42)),
            Margin = new Thickness(0, 0, 12, 0),
            Child = new Path
            {
                Data = Geometry.Parse(string.IsNullOrEmpty(grp.IconGeometry) ? "M13 2L3 14h7l-1 8 10-12h-7l1-8z" : grp.IconGeometry),
                Stroke = anyOn ? new SolidColorBrush(Color.FromRgb(10, 10, 12)) : new SolidColorBrush(th.Light),
                StrokeThickness = 1.7,
                Width = 17,
                Height = 17,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetColumn(iconBox, 0);
        grid.Children.Add(iconBox);

        var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        txt.Children.Add(new TextBlock { Text = grp.Title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
        txt.Children.Add(new TextBlock { Text = grp.Subtitle, FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(146, 152, 174)), Margin = new Thickness(0, 1, 0, 0) });
        Grid.SetColumn(txt, 1);
        grid.Children.Add(txt);

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        grp.RefreshStats();
        var countText = new TextBlock
        {
            Text = grp.CountText,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(th.Light),
            FontFamily = (FontFamily)FindResource("MonoFont"),
            VerticalAlignment = VerticalAlignment.Center
        };
        var countBadge = new Border
        {
            Background = new SolidColorBrush(th.CardTint),
            BorderBrush = new SolidColorBrush(th.BorderTint),
            BorderThickness = new Thickness(0.8),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(8, 2.5, 8, 2.5),
            Margin = new Thickness(0, 0, 10, 0),
            Child = countText
        };
        var chevron = new TextBlock
        {
            Text = grp.IsExpanded ? "⌃" : "⌄",
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(166, 172, 192)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, -2, 12, 0)
        };
        var master = new ToggleButton
        {
            Style = (Style)FindResource("KingPaswelToggle"),
            IsChecked = grp.MasterOn
        };
        master.Click += (_, e) =>
        {
            e.Handled = true;
            bool on = master.IsChecked == true;
            bool anyExcl = grp.Items.Any(i => i.IsMutuallyExclusive);
            if (on && anyExcl)
            {
                for (int idx = 0; idx < grp.Items.Count; idx++)
                    grp.Items[idx].IsEnabled = idx == 0;
            }
            else
            {
                foreach (var it in grp.Items) it.IsEnabled = on;
            }
            ToggleClicked?.Invoke(on);
            RefreshVisuals();
        };

        right.Children.Add(countBadge);
        right.Children.Add(chevron);
        right.Children.Add(master);
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);

        border.Child = grid;
        HoverFx.AttachDynamicCard(border, () => grp.Items.Any(i => i.IsAppliedOnMachine)
            ? AppSettingsService.CurrentTheme.BorderTint
            : Color.FromRgb(42, 45, 62));
        border.MouseLeftButtonUp += (_, _) =>
        {
            grp.IsExpanded = !grp.IsExpanded;
            body.Visibility = grp.IsExpanded ? Visibility.Visible : Visibility.Collapsed;
            chevron.Text = grp.IsExpanded ? "⌃" : "⌄";
        };

        _groupRefs.Add((grp, countText, master));
        return border;
    }

    private Border BuildTweakCard(TweakItem item)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(11),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 8, 8)
        };

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var bar = new Border
        {
            Width = 3.2,
            CornerRadius = new CornerRadius(2),
            Background = (Brush)FindResource("AmberGradient"),
            Margin = new Thickness(5, 11, 0, 11),
            Visibility = Visibility.Collapsed
        };
        Grid.SetColumn(bar, 0);
        root.Children.Add(bar);

        var textStack = new StackPanel
        {
            Margin = new Thickness(11, 10, 8, 10),
            VerticalAlignment = VerticalAlignment.Center
        };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(new TextBlock
        {
            Text = item.Title,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        if (item.RequireRestart)
        {
            titleRow.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(40, 56, 189, 248)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(145, 56, 189, 248)),
                BorderThickness = new Thickness(0.7),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(4.5, 0.5, 4.5, 0.5),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "RESTART",
                    FontSize = 7.8,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(125, 211, 252)),
                    FontFamily = (FontFamily)FindResource("MonoFont")
                }
            });
        }
        if (item.IsRisky)
        {
            titleRow.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(42, 239, 68, 68)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(155, 239, 68, 68)),
                BorderThickness = new Thickness(0.7),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(4.5, 0.5, 4.5, 0.5),
                Margin = new Thickness(5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "RISKY",
                    FontSize = 7.8,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(252, 165, 165)),
                    FontFamily = (FontFamily)FindResource("MonoFont")
                }
            });
        }
        textStack.Children.Add(titleRow);
        textStack.Children.Add(new TextBlock
        {
            Text = item.Description,
            FontSize = 10.5,
            Foreground = new SolidColorBrush(Color.FromRgb(152, 158, 180)),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 2, 0, 0)
        });
        Grid.SetColumn(textStack, 1);
        root.Children.Add(textStack);

        var toggle = new ToggleButton
        {
            Style = (Style)FindResource("KingPaswelToggle"),
            IsChecked = item.IsEnabled,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 11, 0)
        };
        toggle.Click += (_, _) => HandleItemToggle(item, toggle.IsChecked == true);
        Grid.SetColumn(toggle, 2);
        root.Children.Add(toggle);

        card.Child = root;
        HoverFx.AttachDynamicCard(card, () => item.IsAppliedOnMachine
            ? AppSettingsService.CurrentTheme.BorderTint
            : item.HasPendingChange
                ? AppSettingsService.CurrentTheme.Main
                : Color.FromRgb(35, 38, 52));
        card.MouseEnter += (_, _) => ShowInspector(item);
        card.MouseLeftButtonDown += (_, _) => ShowInspector(item);

        UpdateCardVisual(item, card, bar);
        _cardRefs.Add((item, card, bar, toggle));
        return card;
    }

    private Border BuildProfileCard(TweakItem item)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 14, 16, 13),
            Margin = new Thickness(0, 0, 10, 10)
        };

        var outer = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var bar = new Border { Visibility = Visibility.Collapsed };

        var iconBox = new Border
        {
            Width = 38,
            Height = 38,
            CornerRadius = new CornerRadius(10),
            Background = item.IsAppliedOnMachine ? (Brush)FindResource("AmberGradient") : new SolidColorBrush(Color.FromRgb(26, 28, 38)),
            Margin = new Thickness(0, 0, 12, 0),
            Child = new Path
            {
                Data = Geometry.Parse(item.IconGeometry ?? "M3 7h18v10H3z"),
                Stroke = item.IsAppliedOnMachine ? new SolidColorBrush(Color.FromRgb(10, 10, 12)) : new SolidColorBrush(AppSettingsService.CurrentTheme.Light),
                StrokeThickness = 1.6,
                Width = 18,
                Height = 18,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetColumn(iconBox, 0);
        top.Children.Add(iconBox);

        var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        txt.Children.Add(new TextBlock { Text = item.Title, FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White });
        txt.Children.Add(new TextBlock { Text = item.Description, FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(168, 174, 194)), Margin = new Thickness(0, 1, 0, 0) });
        Grid.SetColumn(txt, 1);
        top.Children.Add(txt);

        var toggle = new ToggleButton
        {
            Style = (Style)FindResource("KingPaswelToggle"),
            IsChecked = item.IsEnabled,
            VerticalAlignment = VerticalAlignment.Center
        };
        toggle.Click += (_, _) => HandleItemToggle(item, toggle.IsChecked == true);
        Grid.SetColumn(toggle, 2);
        top.Children.Add(toggle);
        outer.Children.Add(top);

        if (!string.IsNullOrEmpty(item.SubtitleMeta))
        {
            outer.Children.Add(new Border
            {
                Height = 1,
                Background = new SolidColorBrush(Color.FromRgb(36, 39, 52)),
                Margin = new Thickness(0, 12, 0, 9)
            });
            outer.Children.Add(new TextBlock
            {
                Text = item.SubtitleMeta,
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromRgb(186, 192, 212)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }

        card.Child = outer;
        HoverFx.AttachDynamicCard(card, () => item.IsAppliedOnMachine
            ? AppSettingsService.CurrentTheme.BorderTint
            : item.HasPendingChange
                ? AppSettingsService.CurrentTheme.Main
                : Color.FromRgb(35, 38, 52), liftMore: true);
        card.MouseEnter += (_, _) => ShowInspector(item);
        UpdateCardVisual(item, card, bar);
        _cardRefs.Add((item, card, bar, toggle));
        return card;
    }

    private void HandleItemToggle(TweakItem item, bool isOn)
    {
        if (item.IsMutuallyExclusive && isOn && _page != null)
        {
            foreach (var other in _page.Sections.SelectMany(s => s.Groups).SelectMany(g => g.Items))
            {
                if (other != item && other.IsMutuallyExclusive)
                    other.IsEnabled = false;
            }
        }
        item.IsEnabled = isOn;
        ToggleClicked?.Invoke(isOn);
        ShowInspector(item);
        RefreshVisuals();
    }

    private void UpdateCardVisual(TweakItem item, Border card, Border bar)
    {
        var th = AppSettingsService.CurrentTheme;
        if (item.IsAppliedOnMachine)
        {
            card.BorderBrush = new SolidColorBrush(th.BorderTint);
            card.Background = (Brush)FindResource("AmberCardGlow");
            bar.Background = (Brush)FindResource("AmberGradient");
            bar.Visibility = Visibility.Visible;
        }
        else if (item.HasPendingChange)
        {
            card.BorderBrush = new SolidColorBrush(th.Main);
            card.Background = new SolidColorBrush(th.CardTint);
            bar.Visibility = Visibility.Collapsed;
        }
        else
        {
            card.BorderBrush = new SolidColorBrush(Color.FromRgb(35, 38, 52));
            card.Background = new SolidColorBrush(Color.FromRgb(15, 16, 22));
            bar.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowInspector(TweakItem item)
    {
        TxtInspectDesc.Text = item.Description;
        TxtInspectDetail.Text = string.IsNullOrEmpty(item.DetailValue) ? (item.DetailLabel ?? "") : item.DetailValue;
    }

    private void RefreshStatusPanel()
    {
        if (_page == null) return;
        Gauge.Value = _page.TotalApplied;
        Gauge.Maximum = Math.Max(1, _page.TotalCount);

        int pendingCount = _page.Sections
            .SelectMany(s => s.Groups)
            .SelectMany(g => g.Items)
            .Count(i => i.HasPendingChange);

        if (pendingCount > 0)
        {
            BtnApply.Content = $"Apply selected ({pendingCount})";
            TxtPendingBanner.Text = $"มีการตั้งค่าที่ยังไม่บันทึก ({pendingCount})";
            PendingBanner.Visibility = Visibility.Visible;
        }
        else
        {
            BtnApply.Content = "Apply selected";
            PendingBanner.Visibility = Visibility.Collapsed;
        }

        SummaryRows.Children.Clear();
        foreach (var sec in _page.Sections)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 7) };
            var row = new Grid { Margin = new Thickness(0, 0, 0, 3) };
            row.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(sec.StatusLabel) ? sec.Title : sec.StatusLabel,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(210, 214, 228))
            });
            row.Children.Add(new TextBlock
            {
                Text = sec.StatusCountText,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(AppSettingsService.CurrentTheme.Light),
                FontFamily = (FontFamily)FindResource("MonoFont"),
                HorizontalAlignment = HorizontalAlignment.Right
            });
            stack.Children.Add(row);

            double pct = sec.TotalCount > 0 ? (double)sec.AppliedCount / sec.TotalCount * 100.0 : 0;
            stack.Children.Add(new ProgressBar
            {
                Style = (Style)FindResource("AmberProgress"),
                Height = 3,
                Value = pct
            });
            SummaryRows.Children.Add(stack);
        }
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e) => RenderPage(TxtSearch.Text);
    private void BtnApply_Click(object sender, RoutedEventArgs e) { if (_page != null) ApplyRequested?.Invoke(_page, ChkRestorePoint.IsChecked == true); }
    private void BtnRestore_Click(object sender, RoutedEventArgs e) { if (_page != null) RestoreRequested?.Invoke(_page); }
}
