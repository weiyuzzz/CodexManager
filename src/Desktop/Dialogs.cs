using System.Windows.Controls;
using System.Windows.Media;
namespace Manager;

public partial class MainWindow
{
    Window Box(string title, UIElement content, string? ok = null, Action? apply = null, double width = 450)
    {
        var w = new Window
        {
            Title = title,
            Owner = this,
            Width = width,
            MaxHeight = Math.Min(700, SystemParameters.WorkArea.Height * .88),
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            FontFamily = this.FontFamily,
            FontSize = 14
        };
        w.Background = Brushes.Transparent; w.SetResourceReference(ForegroundProperty, "Ink");
        var grid = new DockPanel { Margin = new Thickness(22) };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        var dismiss = Btn("", w.Close);
        dismiss.Style = (Style)FindResource("IconButton");
        dismiss.Content = Glyph("x");
        dismiss.ToolTip = "关闭";
        DockPanel.SetDock(dismiss, Dock.Right);
        header.Children.Add(dismiss);
        var caption = new TextBlock
        {
            Text = title,
            FontSize = 19,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        caption.MouseLeftButtonDown += (_, _) => w.DragMove();
        header.Children.Add(caption);
        DockPanel.SetDock(header, Dock.Top);
        grid.Children.Add(header);
        var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 19, 0, 0) };
        DockPanel.SetDock(bottom, Dock.Bottom); grid.Children.Add(bottom);
        var cancel = Btn(ok == null ? "关闭" : "取消", () => w.Close()); cancel.IsCancel = true; bottom.Children.Add(cancel);
        if (ok != null)
        {
            var yes = Btn(ok, () => { apply?.Invoke(); w.DialogResult = true; }); yes.IsDefault = true;
            yes.Style = (Style)FindResource("Primary"); bottom.Children.Add(yes);
        }
        grid.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = w.MaxHeight - 196 });
        var surface = new Border
        {
            CornerRadius = new CornerRadius(16),
            Margin = new Thickness(17),
            BorderThickness = new Thickness(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Opacity = .22 },
            Child = grid
        };
        surface.SetResourceReference(Border.BackgroundProperty, "Panel");
        surface.SetResourceReference(Border.BorderBrushProperty, "Edge");
        w.Content = surface;
        w.ContentRendered += (_, _) => Reveal(surface);
        return w;
    }
    static TextBlock Txt(string s) => new() { Text = s, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 9), LineHeight = 23 };
    bool Ask(string title, string text, string yes) => Box(title, Txt(text), yes).ShowDialog() == true;
    void Info(string title, string text) => Box(title, Txt(text)).ShowDialog();
    static TextBox Input(string value) => new() { Text = value, Padding = new Thickness(9), MinHeight = 35, VerticalContentAlignment = VerticalAlignment.Center };
    void EditTemplate()
    {
        var p = new StackPanel(); p.Children.Add(Txt("新实例模板 · Home\\AGENTS.md"));
        p.Children.Add(Txt("只能在新建时主动选择。不会改动主账号和已有实例。仅填写公开的开发规范，模板以明文保存在本机。"));
        var input = Input(Store.Get("template") as string ?? ""); input.AcceptsReturn = true; input.Height = 200;
        input.VerticalContentAlignment = VerticalAlignment.Top; input.TextWrapping = TextWrapping.Wrap;
        input.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; input.MaxLength = 32768;
        p.Children.Add(input);
        Box("环境模板", p, "保存", () => Store.Set("template", input.Text), 530).ShowDialog();
    }
    void ChangeName(Card? c = null)
    {
        var store = Store;
        var panel = new StackPanel(); panel.Children.Add(Txt("实例名称"));
        var input = Input(c?.Row.Name ?? ""); input.MaxLength = 32; panel.Children.Add(input);
        panel.Children.Add(Txt(c == null ? "将创建独立的 Home 和 Profile，首次启动后请自行登录。\n" + store.Root : "仅修改显示名称，目录保持不变。"));
        var text = store.Get("template") as string;
        var use = new CheckBox { Content = "应用本地模板（仅写入新实例的 AGENTS.md）", Foreground = Foreground, ToolTip = text };
        if (c == null && !string.IsNullOrWhiteSpace(text)) panel.Children.Add(use);
        var w = Box(c == null ? "新建实例" : "重命名", panel, c == null ? "新建" : "保存", () =>
        {
            if (c == null) store.Create(input.Text, use.IsChecked == true ? text : null); else store.Rename(c.Id, input.Text);
        });
        w.ContentRendered += (_, _) => { input.Focus(); input.SelectAll(); };
        if (w.ShowDialog() == true) { Reload(); Reset(); Say("已保存实例信息"); }
    }
    void Discover()
    {
        var result = Store.Scan();
        string s = string.Join("\n", result.Found.Select(a => $"{a.Id}   {a.Name}" + (a.Archived ? "（已归档）" : "")));
        if (result.Issues.Count > 0) s += "\n跳过以下异常目录\n" + string.Join("\n", result.Issues);
        if (result.Found.Count == 0) { Info("扫描完成", "未发现待接入的实例。\n" + Store.Root + "\n" + s); return; }
        if (!Ask("确认原位置接入", Store.Root + "\n\n" + s + "\n\n仅登记到新版索引，不移动文件，也不写旧版配置。", "接入")) return;
        Store.Import(result.Found); Reload(); Say("已接入 " + result.Found.Count + " 个实例");
    }
    void Bin()
    {
        var panel = new StackPanel();
        panel.Children.Add(Txt("只恢复管理记录，不迁移数据。"));
        var w = Box("回收站", panel);
        if (Board.Bin.Count == 0) panel.Children.Add(Txt("暂无已删除实例。"));
        foreach (var a in Board.Bin) panel.Children.Add(Btn($"恢复  {a.Name}   ·   {a.Id}", () =>
        {
            Store.Archive([a.Id], false); w.Close(); Reload(); Reset(); Say("已恢复 " + a.Name);
        }));
        w.ShowDialog();
    }
    string? ChooseCli(Window owner)
    {
        var pick = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择官方 Codex CLI（codex.exe）以查询额度",
            Filter = "Codex CLI|codex.exe",
            CheckFileExists = true
        };
        if (pick.ShowDialog(owner) != true) return null;
        if (!Path.GetFileName(pick.FileName).Equals("codex.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("请选择 codex.exe。");
        if (QuotaCli.ProtectedPackage(pick.FileName))
            throw new InvalidOperationException("请选择 WindowsApps 之外的独立 CLI，或使用随附 CLI。");
        if (Windows.IsDesktop(pick.FileName))
            throw new InvalidOperationException("请选择 resources 中的原生 codex.exe，当前选择的是桌面程序。");
        Store.Set("cli", pick.FileName);
        return pick.FileName;
    }

    void Settings()
    {
        var panel = new StackPanel();
        panel.Children.Add(Txt("实例根目录（选择包含 Codex-B 等子目录的文件夹）")); panel.Children.Add(Txt(Store.Root));
        var w = Box("系统设置", panel);
        panel.Children.Add(Btn("选择根目录", () =>
        {
            var pick = new Microsoft.Win32.OpenFolderDialog { Title = "实例根目录", InitialDirectory = Store.Root };
            if (pick.ShowDialog(w) != true) return;
            var next = new Catalog(Data, pick.FolderName); next.Scan();
            next.Set("root", next.Root); Store = next; Board.Usage.Clear(); Board.Pending.Clear(); Board.Confirmed = null;
            Undo.Visibility = Visibility.Collapsed; w.Close(); Reload(); Reset(); Discover();
        }));
        panel.Children.Add(Txt("额外功能 · 官方 Codex CLI（可选）\n" + (Store.Get("cli") as string ?? "自动使用随附 CLI 或 npm 安装的 CLI")));
        panel.Children.Add(Btn("选择 codex.exe", () =>
        {
            if (ChooseCli(w) != null) { w.Close(); Say("已设置 CLI。仅在手动查询时启动。"); }
        }));
        panel.Children.Add(Txt("新版数据库位置\n" + Data + "\n\n关闭管理器不会关闭任何 Codex 实例。"));
        w.ShowDialog();
    }
    void Memory()
    {
        var panel = new StackPanel();
        panel.Children.Add(Txt("工作区笔记 · 加密保存在本机，不自动写入 Codex 或共享给其他账号。"));
        var m = Input(""); m.AcceptsReturn = true; m.Height = 315; m.TextWrapping = TextWrapping.Wrap; m.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; m.VerticalContentAlignment = VerticalAlignment.Top;
        if (Store.Get("", true) is byte[] b) m.Text = System.Text.Encoding.UTF8.GetString(Unprotect(b));
        var w = Box("记忆中心", panel, "保存", () => Store.Set("", Protect(System.Text.Encoding.UTF8.GetBytes(m.Text)), true), 630);
        panel.Children.Add(m); var bar = new StackPanel { Orientation = Orientation.Horizontal }; panel.Children.Add(bar);
        bar.Children.Add(Btn("追加导入", () =>
        {
            var pick = new Microsoft.Win32.OpenFileDialog { Filter = "文本或 Markdown|*.md;*.txt" };
            if (pick.ShowDialog(w) == true)
            {
                if (new FileInfo(pick.FileName).Length > 1024 * 1024) throw new IOException("单个文件不能超过 1 MB");
                m.AppendText((m.Text.Length > 0 ? "\n\n" : "") + File.ReadAllText(pick.FileName));
            }
        }));
        bar.Children.Add(Btn("导出明文 Markdown", () =>
        {
            var pick = new Microsoft.Win32.SaveFileDialog { Filter = "Markdown|*.md", FileName = "工作区笔记.md" };
            if (pick.ShowDialog(w) == true) File.WriteAllText(pick.FileName, m.Text);
        }));
        w.ShowDialog();
    }
    static byte[] Protect(byte[] b) => System.Security.Cryptography.ProtectedData.Protect(b, null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
    static byte[] Unprotect(byte[] b) => System.Security.Cryptography.ProtectedData.Unprotect(b, null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
}
