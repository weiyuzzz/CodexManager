using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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
    readonly bool smokeTest;
    string[] undo = [];
    static readonly string[] filters = ["全部", "运行中", "未启动", "低额度"];
    Button? deleteSelection;
    void UpdateDelete()
    {
        if (deleteSelection != null) deleteSelection.IsEnabled = Board.Targets.Any(x => !x.Row.Primary);
    }
    public MainWindow(string? smokeData = null)
    {
        smokeTest = smokeData != null;
        if (smokeData != null) Data = smokeData;
        InitializeComponent();
        VersionLabel.Text = "v" + typeof(MainWindow).Assembly.GetName().Version?.ToString(3);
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
        BuildNavigation();
        if (smokeData != null)
        {
            Store.Create("测试 B"); Store.Create("测试 C");
            Board.Confirmed = new Client(100, 100, 100, null);
            Board.Last = [Board.Confirmed, new Client(101, 101, 101, Path.Combine(Store.Root, "Codex-B", "Profile"))];
            ready = true; Reload();
            return;
        }
        ready = true; Reload();
        timer.Tick += async (_, _) => await Poll();
        Loaded += async (_, _) =>
        {
            Say("正在检查本机实例…");
            timer.Start(); await Poll();
            if (Store.Get("intro") is null)
            {
                Store.Set("intro", "1");
                Guard(() => { if (Store.Scan().Found.Count > 0) Discover(); else Settings(); });
            }
        };
        Closed += (_, _) => timer.Stop();
    }
    readonly List<(int Pid, Area Area)> testMoves = [];
    internal void CheckRender()
    {
        UpdateLayout();
        dark = !dark; Theme(); Board.Batch = true; Toolbar(); Draw();
        Board.All[0].Selected = true;
        if (deleteSelection?.IsEnabled != false) throw new InvalidOperationException("主实例保护异常");
        Board.All[1].Selected = true;
        if (deleteSelection?.IsEnabled != true || Board.Cards.Count != 3 || Presets.Children.Count == 0)
            throw new InvalidOperationException("界面资源或实例选择异常");
        if (!((FontFamily)FindResource("Icons")).GetTypefaces().Any(t => t.TryGetGlyphTypeface(out var font) && font.CharacterToGlyphMap.ContainsKey(Glyph("terminal")[0])))
            throw new InvalidOperationException("未找到内置图标");
        navigation["layout"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (page != "layout" || InstanceSections.Children[0] != LayoutArea || Board.Targets.Count != 2)
            throw new InvalidOperationException("布局导航或批量选择异常");
        ((Button)Presets.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!testMoves.SequenceEqual([(100, new Area(0, 0, 1600, 450)), (101, new Area(0, 450, 1600, 450))]))
            throw new InvalidOperationException("点击上下分栏没有直接执行");
        ApplyLayout.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (testMoves.Count != 4) throw new InvalidOperationException("重新应用布局失败");
        ChangePage("skills");
        if (LibraryPage.Visibility != Visibility.Visible || LibraryTable.Children.Count == 0)
            throw new InvalidOperationException("资源页面未加载");
        ChangePage("home");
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
        Application.Current.Resources["Danger"] = BrushOf(dark ? "#FF8997" : "#C62B45");
        ThemeButton.Content = Glyph(dark ? "sun" : "moon");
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
    void ViewportChanged(object s, ScrollChangedEventArgs e)
    {
        if (e.ViewportWidthChange != 0) Draw();
    }
    void Draw()
    {
        if (!ready) return;
        Board.Draw(Scroller.ViewportWidth > 0 ? Scroller.ViewportWidth : Scroller.ActualWidth - 18); UpdateDelete();
        for (int i = 0; i < values.Count; i++)
        {
            string value = Board.All.Count(a => Board.Match(a, i)).ToString();
            if (values[i].Text != value) { values[i].Text = value; Reveal(values[i]); }
        }
        RefreshLayout();
        None.Visibility = Board.Cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    void Reload()
    {
        Board.Reload(Store);
        foreach (var card in Board.All) card.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Card.Selected)) { UpdateDelete(); RefreshLayout(); } };
        Toolbar(); Draw();
        if (IsLibrary) ReadLibrary();
    }
    void Reset() { Board.Filter = 0; Board.Batch = false; Search.Clear(); Toolbar(); Draw(); }
    void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!ready) return;
        Hint.Visibility = Search.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        if (IsLibrary) { RenderLibrary(); return; }
        Board.Query = Search.Text.Trim();
        Draw();
    }
    void Keys(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control) { Search.Focus(); Search.SelectAll(); e.Handled = true; }
        if (e.Key == Key.Escape)
        {
            if (Search.Text.Length > 0) Search.Clear();
            else if (page != "home") ChangePage("home");
            else Reset();
        }
        if (e.Key == Key.F5) RefreshPage();
    }
    void Toolbar()
    {
        values.Clear(); deleteSelection = null; Filters.Children.Clear(); Actions.Children.Clear();
        if (Board.Batch)
        {
            Filters.Children.Add(Btn("全选当前", () => { bool v = Board.Cards.Any(a => !a.Selected); foreach (var a in Board.Cards) a.Select(v); }));
            Actions.Children.Add(Btn("批量启动", () => _ = Run("start", Board.Targets)));
            Actions.Children.Add(Btn("排列窗口", LayoutMenu));
            Actions.Children.Add(Btn("关闭窗口", () => _ = Run("close", Board.Targets)));
            var del = Btn("删除所选", () => _ = Run("delete", Board.Targets)); del.SetResourceReference(ForegroundProperty, "Danger"); Actions.Children.Add(del); deleteSelection = del; UpdateDelete();
            Actions.Children.Add(Btn("完成", Reset)); return;
        }
        for (int i = 0; i < filters.Length; i++)
        {
            var n = i;
            var b = Btn("", () => { Board.Filter = n; Toolbar(); Draw(); });
            b.Padding = new Thickness(10, 7, 10, 7);
            b.Style = (Style)FindResource("Quiet");
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = filters[i], FontSize = 14 });
            var number = new TextBlock
            {
                Text = Board.All.Count(c => Board.Match(c, n)).ToString(),
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 13,
                Margin = new Thickness(7, 0, 0, 0)
            };
            row.Children.Add(number);
            values.Add(number);
            b.Content = row;
            if (i == Board.Filter)
            {
                b.SetResourceReference(BackgroundProperty, "Tint"); b.SetResourceReference(ForegroundProperty, "Blue");
                b.FontWeight = FontWeights.SemiBold;
            }
            Filters.Children.Add(b);
        }
        Actions.Children.Add(CommandButton("square-check", "批量操作", () =>
        {
            foreach (var c in Board.All) c.Select(false);
            Board.Batch = true; Toolbar(); Draw();
        }));
        Actions.Children.Add(CommandButton(Board.Compact ? "layout-grid" : "list", Board.Compact ? "展开卡片" : "紧凑视图", () =>
        {
            Board.Compact = !Board.Compact; Draw(); Toolbar();
        }));
    }
    async Task Poll(bool manual = false)
    {
        if (scanning || busy) return;
        scanning = true;
        try
        {
            Board.Last = await Task.Run(Windows.Scan); Draw();
            if (manual || Status.Text.StartsWith("进程查询失败") || Status.Text.StartsWith("正在检查")) Say($"已刷新运行状态　{DateTime.Now:T}");
        }
        catch (Exception e) { Board.Last = null; Draw(); Say("进程查询失败，已暂停窗口控制。" + e.Message); }
        finally { scanning = false; }
    }
    void Navigate(object sender, RoutedEventArgs args) => Guard(() =>
    {
        if (busy) { Say("请等待当前操作完成"); return; }
        switch (((Button)sender).Tag)
        {
            case "home": ChangePage("home"); break;
            case "layout": LayoutMenu(); break;
            case "theme": dark = !dark; Store.Set("dark", dark ? "1" : "0"); Theme(); break;
            case "refresh": RefreshPage(); break;
            case "create": ChangeName(); break;
            case "bin": Bin(); break;
            case "settings": Settings(); break;
            case "templates": EditTemplate(); break;
            case "memory": Memory(); break;
            case "scan": Discover(); break;
            case "skills": ChangePage("skills"); break;
            case "mcp": ChangePage("mcp"); break;
            case "quota": QuotaMenu(); break;
        }
    });
    void LayoutMenu()
    {
        ChangePage("layout");
        Say(Targets.Text);
        if (!smokeTest) _ = Poll();
        Reveal(LayoutArea);
    }
    void ReadQuota(object sender, RoutedEventArgs e) => _ = Query((Card)((Button)sender).DataContext);
    void More(object sender, RoutedEventArgs args)
    {
        if (busy) return;
        var b = (Button)sender;
        var c = (Card)b.DataContext;
        var menu = new ContextMenu
        {
            PlacementTarget = b,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            HorizontalOffset = -155,
            VerticalOffset = -7
        };
        void Add(string symbol, string title, Action? action, bool danger = false)
        {
            var entry = new MenuItem { Header = title, Icon = Symbol(symbol, 16), IsEnabled = action != null };
            if (danger) entry.SetResourceReference(ForegroundProperty, "Danger");
            entry.Click += (_, _) => Guard(() => { if (!busy) action?.Invoke(); });
            menu.Items.Add(entry);
        }
        Add("gauge", "查询额度", () => _ = Query(c));
        Add("pencil", "重命名", () => ChangeName(c));
        Add("folder-open", "打开目录", () => Process.Start(new ProcessStartInfo(c.Row.Primary ? Store.Home(c.Id) : Store.Folder(c.Id)) { UseShellExecute = true }));
        Add("info", "实例详情", () => Info(c.Row.Name, c.Caption + "\n" + c.Status + "\n" + Store.Home(c.Id) + "\n" + c.Tip));
        menu.Items.Add(new Separator());
        if (c.Row.Primary) Add("lock-keyhole", "主账号受保护", null);
        else Add("trash-2", "移至回收站", () => _ = Run("delete", [c]), true);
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
            var scan = smokeTest ? Board.Last! : await Task.Run(Windows.Scan);
            Board.Last = scan;
            var checks = requested.Select(x => (x.Card, x.Before, Now: Board.Check(x.Card.Id, scan))).ToList();
            if (checks.Any(x => x.Before != x.Now)) throw new IOException("实例状态已变化，已停止操作。请重新检查。");
            if (op == "delete")
            {
                if (checks.Any(x => x.Now.State != State.Offline)) throw new IOException("请先完全退出所选普通实例（包括托盘），确认状态为未启动。");
                undo = checks.Select(x => x.Card.Id).ToArray(); Store.Archive(undo, true);
                foreach (var id in undo) Board.Usage.Remove(id);
                Undo.Visibility = Visibility.Visible; Reload(); Reset(); Say($"已移入回收站　{undo.Length} 个实例"); return;
            }
            var tiles = op == "layout" ? (smokeTest ? new Area(0, 0, 1600, 900) :
                Windows.Screen(new WindowInteropHelper(this).Handle)).Tile(checks.Count, mode) : [];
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
                        case "layout":
                            if (smokeTest) testMoves.Add((now.Client!.Pid, tiles[i]));
                            else await Windows.Place(now.Client!, tiles[i]);
                            break;
                    }
                }
                catch (Exception ex) { notices.Add(c.Row.Name + "　" + ex.Message); }
                i++;
            }
            if (op == "layout")
            {
                string result = notices.Count == 0 ? $"已排列 {checks.Count} 个窗口　{names}" :
                    $"已排列 {checks.Count - notices.Count}/{checks.Count} 个窗口。 " + string.Join("；", notices);
                LayoutFeedback.Text = result;
                Say(result);
                if (notices.Count == 0 && !smokeTest && !Windows.Focus(checks[0].Now.Client!))
                    Say(result + "。Windows 未允许置前，请查看任务栏。");
                return;
            }
            Say(notices.Count > 0 ? string.Join("；", notices) : op switch { "confirm" => "已关联默认实例", "start" => "已发送启动请求", "close" => "已请求关闭。请检查客户端是否仍驻留托盘。", _ => "已请求定位窗口" });
        }
        catch (Exception ex) when (op == "layout")
        {
            LayoutFeedback.Text = "排列未完成：" + ex.Message;
            Say(LayoutFeedback.Text);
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
        string? home = null;
        try
        {
            home = Store.Home(c.Id);
            string? configured = Store.Get("cli") as string;
            string npm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "node_modules", "@openai", "codex");
            Say("查询中…"); Board.Usage.Remove(c.Id); Draw();
            var catalog = Store;
            var q = await Task.Run(() => QuotaCli.Read(
                QuotaCli.Candidates(configured, AppContext.BaseDirectory, npm).Where(path => !Windows.IsDesktop(path)),
                path => Quota.Query(catalog.Launch(c.Id, path, true))));
            Board.Usage[c.Id] = q; Draw();
            Say($"{c.Row.Name}  {q.Identity}　{c.Label1} {c.Percent1}　{c.Label2} {c.Percent2}。请核对 CLI 身份。");
        }
        catch (Exception e)
        {
            string detail = e switch
            {
                OperationCanceledException => "查询超时，请检查网络或代理设置。",
                InvalidOperationException { Message: "此目录尚未登录" } => "该实例的 CLI 尚未登录。请使用 ChatGPT 登录对应的 CODEX_HOME。",
                _ => e.Message
            };
            Say($"{c.Row.Name} 未获取额度：{detail}　{home}");

        }
        finally { busy = false; }
    }
}
