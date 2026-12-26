using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media.Animation;
using System.Diagnostics;
namespace Manager;

public partial class MainWindow : Window
{
    readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexManager");
    readonly Board Board = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(5) };
    readonly List<TextBlock> values = [];
    Catalog Store = null!;
    bool dark, busy, scanning, ready;
    string[] undo = [];
    static readonly string[] filters = ["全部", "运行中", "未启动", "低额度"];
    Button? deleteSelection;
    void UpdateDelete()
    {
        if (deleteSelection != null) deleteSelection.IsEnabled = Board.Targets.Any(x => !x.Row.Primary);
    }
    public MainWindow(string? smokeData = null)
    {
        if (smokeData != null) Data = smokeData;
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height; Width = Math.Min(Width, SystemParameters.WorkArea.Width); Height = Math.Min(Height, MaxHeight);
        const string legacy = @"D:\Codex-Instances";
        string root = Directory.Exists(legacy) ? legacy : Path.Combine(Data, "Instances");
        if (!Directory.Exists(legacy)) Directory.CreateDirectory(root);
        if (smokeData != null) root = Directory.CreateDirectory(Path.Combine(Data, "Instances")).FullName;
        Store = new(Data, root);
        var saved = Store.Get("root") as string;
        if (saved != null) Store = new(Data, saved);
        DataContext = Board;
        dark = Store.Get("dark") as string == "1"; Theme();
        foreach (var b in FindNav(this))
        {
            var glyph = (b.Tag as string) switch { "home" => "\uE80A", "layout" => "\uE8A9", "quota" => "\uE9D9", "memory" => "\uE8F1", "skills" => "\uE74C", "mcp" => "\uE774", "templates" => "\uE8A5", "scan" => "\uE8B7", "bin" => "\uE74D", "settings" => "\uE713", _ => null };
            if (glyph == null) continue;
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new TextBlock { Text = glyph, FontFamily = new("Segoe MDL2 Assets"), FontSize = 16, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
            line.Children.Add(new TextBlock { Text = b.Content.ToString() }); b.Content = line;
        }
        for (int i = 0; i < filters.Length; i++)
        {
            int n = i; var body = new StackPanel(); var value = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 34, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
            var label = new TextBlock { Text = i == 0 ? "全部实例" : filters[i], Style = (Style)FindResource("Label"), HorizontalAlignment = HorizontalAlignment.Center };
            body.Children.Add(label); body.Children.Add(value); values.Add(value);
            var btn = Btn("", () => { Board.Batch = false; Board.Filter = n; Toolbar(); Draw(); });
            btn.Content = body; btn.Background = btn.BorderBrush = Brushes.Transparent; btn.Padding = new Thickness(2); Stats.Children.Add(btn);
        }
        if (smokeData != null)
        {
            Store.Create("测试 B"); Store.Create("测试 C");
            Board.Last = [];
            ready = true; Reload();
            return;
        }
        ready = true; Reload();
        timer.Tick += async (_, _) => await Poll();
        Loaded += async (_, _) =>
        {
            Say("首次使用可通过「接入已有实例」登记旧目录。额度需手动查询。");
            timer.Start(); await Poll();
            if (Store.Get("intro") is null)
            {
                Store.Set("intro", "1");
                Guard(() => { if (Store.Scan().Found.Count > 0) Discover(); else Settings(); });
            }
        };
        Closed += (_, _) => timer.Stop();
    }
    internal void CheckRender()
    {
        UpdateLayout();
        dark = !dark; Theme(); Board.Batch = true; Toolbar(); Draw();
        Board.All[0].Selected = true;
        if (deleteSelection?.IsEnabled != false) throw new InvalidOperationException("主实例保护异常");
        Board.All[1].Selected = true;
        if (deleteSelection?.IsEnabled != true || Board.Cards.Count != 3 || Art.ImageSource.Width <= 0)
            throw new InvalidOperationException("界面资源或实例选择异常");
        var sample = System.Text.Encoding.UTF8.GetBytes("test");
        if (!sample.SequenceEqual(Unprotect(Protect(sample)))) throw new InvalidOperationException("DPAPI roundtrip");
        UpdateLayout();
    }
    static IEnumerable<Button> FindNav(DependencyObject root)
    {
        foreach (var x in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().ToList())
            if (x is Button b) yield return b; else foreach (var child in FindNav(x)) yield return child;
    }
    void Theme()
    {
        string[] keys = ["Bg", "Panel", "Ink", "Sub", "Edge", "Tint", "Blue"];
        string[] colors = dark ? ["#10151E", "#192231", "#F2F5FF", "#B9C5DB", "#303E52", "#203B65", "#83B0FF"] : ["#F6F8FC", "#FFFFFF", "#162237", "#637087", "#E0E7F1", "#EBF3FF", "#2563EB"];
        for (int i = 0; i < keys.Length; i++) Application.Current.Resources[keys[i]] = BrushOf(colors[i]);
        Hero.Background = BrushOf(dark ? "#1C3049" : "#EDF5FF");
        Art.ImageSource = new BitmapImage(new Uri("pack://application:,,,/Assets/" + (dark ? "night" : "scene") + ".png"));
    }
    static SolidColorBrush BrushOf(string s) => new((Color)ColorConverter.ConvertFromString(s));
    void Guard(Action a) { try { a(); } catch (Exception ex) { Fail(ex); } }
    void Fail(Exception ex) => MessageBox.Show(this, ex is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 } ? "名称或编号已使用，操作已取消。" : ex.Message, "操作未完成", MessageBoxButton.OK, MessageBoxImage.Warning);
    Button Btn(string title, Action a)
    {
        var b = new Button { Content = title, Margin = new Thickness(0, 0, 7, 0) };
        b.Click += (_, _) => Guard(a); return b;
    }
    static void Reveal(UIElement e)
    {
        if (SystemParameters.ClientAreaAnimation)
            e.BeginAnimation(OpacityProperty, new DoubleAnimation(.32, 1, TimeSpan.FromMilliseconds(170)) { FillBehavior = FillBehavior.Stop });
    }
    void Say(string s) { Status.Text = s; Reveal(Status); }
    void Resize(object s, SizeChangedEventArgs e) => Draw();
    void Draw()
    {
        if (!ready) return;
        Board.Draw(Scroller.ActualWidth - 18); UpdateDelete();
        for (int i = 0; i < values.Count; i++)
        {
            string value = Board.All.Count(a => Board.Match(a, i)).ToString();
            if (values[i].Text != value) { values[i].Text = value; Reveal(values[i]); }
        }
        None.Visibility = Board.Cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    void Reload()
    {
        Board.Reload(Store);
        foreach (var card in Board.All) card.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Card.Selected)) UpdateDelete(); };
        Toolbar(); Draw();
    }
    void Reset() { Board.Filter = 0; Board.Batch = false; Search.Clear(); Toolbar(); Draw(); }
    void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!ready) return;
        Board.Query = Search.Text.Trim(); Hint.Visibility = Search.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        Draw();
    }
    void Keys(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control) { Search.Focus(); Search.SelectAll(); e.Handled = true; }
        if (e.Key == Key.Escape) Reset();
        if (e.Key == Key.F5) _ = Poll(true);
    }
    void Toolbar()
    {
        deleteSelection = null; Filters.Children.Clear(); Actions.Children.Clear();
        if (Board.Batch)
        {
            Filters.Children.Add(Btn("全选当前", () => { bool v = Board.Cards.Any(a => !a.Selected); foreach (var a in Board.Cards) a.Select(v); }));
            Actions.Children.Add(Btn("批量启动", () => _ = Run("start", Board.Targets)));
            Actions.Children.Add(Btn("排列窗口", LayoutMenu));
            Actions.Children.Add(Btn("关闭窗口", () => _ = Run("close", Board.Targets)));
            var del = Btn("删除所选", () => _ = Run("delete", Board.Targets)); del.Foreground = Brushes.IndianRed; Actions.Children.Add(del); deleteSelection = del; UpdateDelete();
            Actions.Children.Add(Btn("完成", Reset)); return;
        }
        for (int i = 0; i < filters.Length; i++)
        {
            var n = i;
            var b = Btn(filters[i], () => { Board.Filter = n; Toolbar(); Draw(); }); b.Padding = new Thickness(10, 7, 10, 7);
            b.BorderBrush = Brushes.Transparent; b.Background = Brushes.Transparent;
            b.SetResourceReference(ForegroundProperty, i == Board.Filter ? "Blue" : "Sub");
            if (i == Board.Filter) { b.SetResourceReference(BackgroundProperty, "Tint"); b.FontWeight = FontWeights.Bold; }
            Filters.Children.Add(b);
        }
        Actions.Children.Add(Btn("批量操作", () => { Board.Batch = true; foreach (var c in Board.All) c.Select(false); Toolbar(); Draw(); }));
        Actions.Children.Add(Btn("排列窗口", LayoutMenu));
        Actions.Children.Add(Btn(Board.Compact ? "展开卡片" : "紧凑视图", () => { Board.Compact = !Board.Compact; Draw(); Toolbar(); }));
    }
    async Task Poll(bool manual = false)
    {
        if (scanning || busy) return;
        scanning = true;
        try
        {
            Board.Last = await Task.Run(Windows.Scan); Draw();
            if (manual || Status.Text.StartsWith("进程查询失败")) Say($"已刷新运行状态　{DateTime.Now:T}");
        }
        catch (Exception e) { Board.Last = null; Draw(); Say("进程查询失败，已暂停窗口控制。" + e.Message); }
        finally { scanning = false; }
    }
    void Navigate(object sender, RoutedEventArgs args) => Guard(() =>
    {
        if (busy) { Say("请等待当前操作完成"); return; }
        switch (((Button)sender).Tag)
        {
            case "home": Reset(); break;
            case "layout": LayoutMenu(); break;
            case "theme": dark = !dark; Store.Set("dark", dark ? "1" : "0"); Theme(); break;
            case "refresh": _ = Poll(true); break;
            case "create": ChangeName(); break;
            case "bin": Bin(); break;
            case "settings": Settings(); break;
            case "templates": EditTemplate(); break;
            case "memory": Memory(); break;
            case "scan": Discover(); break;
            case "skills": ResourcesView(false); break;
            case "mcp": ResourcesView(true); break;
            case "quota": QuotaMenu(); break;
        }
    });
    void LayoutMenu()
    {
        var rows = Board.Targets.Where(a => a.Visible).ToList();
        if (rows.Count == 0) { Info("窗口布局", "当前范围内没有可排列的窗口。请先启动实例并确认窗口归属。"); return; }
        var panel = new StackPanel(); panel.Children.Add(Txt("将以下窗口放到管理器所在显示器，未选中的窗口保持原位。\n" + string.Join("、", rows.Select(a => a.Row.Name))));
        var w = Box("窗口布局", panel);
        string[] options = ["自动平铺", "左右分栏", "左主右辅"];
        for (int i = 0; i < 3; i++) { int mode = i; panel.Children.Add(Btn(options[i], () => { w.Close(); _ = Run("layout", rows, mode); })); }
        w.ShowDialog();
    }
    void More(object sender, RoutedEventArgs args)
    {
        if (busy) return;
        var b = (Button)sender; var c = (Card)b.DataContext;
        ContextMenu menu = new() { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Add(string t, Action? act)
        {
            MenuItem it = new() { Header = t, IsEnabled = act != null }; it.Click += (_, _) => Guard(() => { if (!busy) act?.Invoke(); }); menu.Items.Add(it);
        }
        Add("查询额度", () => _ = Query(c)); Add("重命名", () => ChangeName(c));
        Add("打开目录", () => Process.Start(new ProcessStartInfo(c.Row.Primary ? Store.Home(c.Id) : Store.Folder(c.Id)) { UseShellExecute = true }));
        Add("实例详情", () => Info(c.Row.Name, c.Caption + "\n" + c.Status + "\n" + Store.Home(c.Id) + "\n" + c.Tip));
        menu.Items.Add(new Separator());
        if (c.Row.Primary) Add("主账号不可删除", null);
        else Add("删除实例", () => _ = Run("delete", [c]));
        menu.IsOpen = true;
    }
    void Act(object sender, RoutedEventArgs args)
    {
        var a = (Card)((Button)sender).DataContext;
        _ = Run(a.Live.State switch { State.Confirm => "confirm", State.Visible => "focus", _ => "start" }, [a]);
    }
    void CloseOne(object sender, RoutedEventArgs args) => _ = Run("close", [(Card)((Button)sender).DataContext]);
    void UndoDelete(object sender, RoutedEventArgs args) => Guard(() =>
    {
        if (busy) return;
        Store.Archive(undo, false); Undo.Visibility = Visibility.Collapsed; Reload(); Reset(); Say("已撤销删除");
    });
    async Task Run(string op, List<Card> rows, int mode = 0)
    {
        if (busy) return;
        busy = true;
        try
        {
            var requested = rows.Select(c => (Card: c, Before: c.Live)).ToList();
            bool skip = rows.Any(a => a.Row.Primary);
            requested.RemoveAll(x => op switch { "delete" => x.Card.Row.Primary, "start" => x.Before.State != State.Offline, "close" => x.Before.State != State.Visible, _ => false });
            if (requested.Count == 0) { Say(op == "delete" ? "请选择普通实例。主账号不可删除。" : "没有符合当前操作条件的实例"); return; }
            string names = string.Join("、", requested.Select(x => x.Card.Row.Name));
            if (op == "delete" && !Ask("删除实例", names + "\n\n仅将已退出的实例移入新版回收站，保留原目录和登录数据。" + (skip ? "\n已自动跳过主账号。" : ""), "移至回收站")) return;
            if (op == "close" && !Ask("关闭窗口", names + "\n\n请先保存工作。只向对应窗口发送关闭请求，客户端可能仍驻留托盘。", "请求关闭")) return;
            if (op == "confirm" && requested[0].Before.Client is { } candidate)
            {
                if (!Ask("确认默认实例归属", $"检测到无独立 Profile 参数的客户端。请核实这是主账号窗口。\n\n{Windows.Title(candidate)}\nPID {candidate.Pid}\n\n本次确认仅对该进程有效。", "确认归属")) return;
            }
            while (scanning) await Task.Delay(60);
            var scan = await Task.Run(Windows.Scan); Board.Last = scan;
            var checks = requested.Select(x => (x.Card, x.Before, Now: Board.Check(x.Card.Id, scan))).ToList();
            if (checks.Any(x => x.Before != x.Now)) throw new IOException("实例状态已变化，已停止操作。请重新检查。");
            if (op == "delete")
            {
                if (checks.Any(x => x.Now.State != State.Offline)) throw new IOException("请先完全退出所选普通实例（包括托盘），确认状态为未启动。");
                undo = checks.Select(x => x.Card.Id).ToArray(); Store.Archive(undo, true);
                foreach (var id in undo) Board.Usage.Remove(id);
                Undo.Visibility = Visibility.Visible; Reload(); Reset(); Say($"已移入回收站　{undo.Length} 个实例"); return;
            }
            var tiles = op == "layout" ? Windows.Screen(new WindowInteropHelper(this).Handle).Tile(checks.Count, mode) : [];
            List<string> notices = []; int i = 0;
            foreach (var (c, before, now) in checks)
            {
                try
                {
                    switch (op)
                    {
                        case "start":
                            if (now.State != State.Offline) continue;
                            Windows.Launch(Store, c.Id); Board.Pending[c.Id] = DateTime.UtcNow.AddSeconds(20); Board.Usage.Remove(c.Id); break;
                        case "confirm": Board.Confirmed = now.Client; break;
                        case "focus": if (!Windows.Focus(now.Client!)) notices.Add("Windows 未允许置前，请查看任务栏"); break;
                        case "close": Windows.Close(now.Client!); break;
                        case "layout": Windows.Place(now.Client!, tiles[i]); break;
                    }
                }
                catch (Exception ex) { notices.Add(c.Row.Name + "　" + ex.Message); }
                i++;
            }
            Say(notices.Count > 0 ? string.Join("；", notices) : op switch { "confirm" => "已关联默认实例", "start" => "已发送启动请求", "close" => "已请求关闭。请检查客户端是否仍驻留托盘。", "layout" => "已发送窗口排列请求", _ => "已请求定位窗口" });
        }
        catch (Exception ex) { Fail(ex); }
        finally { busy = false; Draw(); }
    }
    void QuotaMenu()
    {
        var panel = new StackPanel(); panel.Children.Add(Txt("手动查询本机官方 Codex CLI 的额度。结果仅在本次会话中显示，低额度按任一窗口剩余不足 20% 统计。"));
        var w = Box("额度中心", panel, null, null, 540);
        foreach (var c in Board.All)
        {
            panel.Children.Add(Txt($"{c.Row.Name}   {c.Caption}\n{c.Label1} {c.Percent1}　{c.Label2} {c.Percent2}\n{c.Tip}"));
            panel.Children.Add(Btn("查询 " + c.Row.Name, () => { w.Close(); _ = Query(c); }));
        }
        w.ShowDialog();
    }
    async Task Query(Card c)
    {
        if (busy) return;
        busy = true;
        try
        {
            if (Store.Get("cli") is not string exe || !File.Exists(exe)) { Settings(); return; }
            if (!Ask("确认查询 " + c.Row.Name, "使用所选 CLI 临时启动 app-server，通过标准输入输出读取账号与额度。CLI 会读取本地配置，请确保目录和客户端可信。\n" + exe + "\n" + Store.Home(c.Id) + "\n\n结果对应 CLI 当前身份，请与桌面登录身份核对。", "查询")) return;
            Say("查询中…"); Board.Usage.Remove(c.Id); Draw();
            var p = Store.Launch(c.Id, exe, true);
            var q = await Task.Run(() => Quota.Query(p)); Board.Usage[c.Id] = q; Draw();
            Say($"{c.Row.Name}  {q.Identity}　{c.Label1} {c.Percent1}　{c.Label2} {c.Percent2}。请核对 CLI 身份。");
        }
        catch (Exception e) { Say("未获取额度：" + (e is OperationCanceledException ? "查询超时" : e.Message)); }
        finally { busy = false; }
    }
}
