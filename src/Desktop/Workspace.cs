using System.Windows.Controls;
using System.Windows.Media;

namespace Manager;

public partial class MainWindow
{
    string page = "home";
    bool IsLibrary => page is "skills" or "mcp";
    readonly Dictionary<string, Button> navigation = [];
    readonly Dictionary<string, HashSet<string>?> library = [];
    string? source;
    bool differences;
    int layoutMode = 1;
    string? layoutSignature;

    static string Glyph(string icon) => icon switch
    {
        // Lucide font, subset included in Assets.
        "terminal" => "\uE181",
        "layout-grid" => "\uE0FF",
        "panels-top-left" => "\uE12C",
        "gauge" => "\uE1BF",
        "brain" => "\uE3C6",
        "blocks" => "\uE4FA",
        "plug" => "\uE37F",
        "layers" => "\uE529",
        "folder-input" => "\uE334",
        "trash-2" => "\uE18E",
        "settings" => "\uE154",
        "moon" => "\uE11E",
        "sun" => "\uE178",
        "list" => "\uE106",
        "square-check" => "\uE559",
        "pencil" => "\uE1F9",
        "info" => "\uE0F9",
        "x" => "\uE1B2",
        "circle-check" => "\uE226",
        "lock-keyhole" => "\uE531",
        "folder-open" => "\uE247",
        _ => throw new ArgumentOutOfRangeException(nameof(icon))
    };

    TextBlock Symbol(string name, double size = 17) => new()
    {
        Text = Glyph(name),
        FontFamily = (FontFamily)FindResource("Icons"),
        FontSize = size,
        VerticalAlignment = VerticalAlignment.Center
    };

    static StackPanel Line(UIElement first, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(first);
        row.Children.Add(new TextBlock { Text = label, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    Button CommandButton(string icon, string label, Action action)
    {
        var button = Btn(label, action);
        button.Content = Line(Symbol(icon, 16), label);
        return button;
    }

    void BuildNavigation()
    {
        foreach (var button in FindNav(this))
        {
            var name = button.Tag as string;
            var icon = name switch
            {
                "home" => "layout-grid",
                "layout" => "panels-top-left",
                "quota" => "gauge",
                "memory" => "brain",
                "skills" => "blocks",
                "mcp" => "plug",
                "templates" => "layers",
                "scan" => "folder-input",
                "bin" => "trash-2",
                "settings" => "settings",
                _ => null
            };
            if (icon == null) continue;
            navigation[name!] = button;
            button.Content = Line(Symbol(icon, 18), button.Content.ToString()!);
        }
        HighlightPage();
    }

    void HighlightPage()
    {
        foreach (var (key, button) in navigation)
        {
            if (key == page)
            {
                button.Background = BrushOf("#305FE7");
                button.Foreground = Brushes.White;
            }
            else
            {
                button.ClearValue(BackgroundProperty);
                button.ClearValue(ForegroundProperty);
            }
        }
    }

    void ChangePage(string next)
    {
        bool keepTargets = next == "layout" && !IsLibrary;
        page = next;
        bool home = !IsLibrary;
        if (home)
        {
            InstanceSections.Children.Remove(LayoutArea);
            InstanceSections.Children.Insert(page == "layout" ? 0 : InstanceSections.Children.Count, LayoutArea);
        }
        Heading.Text = page switch { "layout" => "窗口布局", "skills" => "Skills 管理", "mcp" => "MCP 服务", _ => "实例管理" };
        Hint.Text = page switch { "skills" => "搜索技能", "mcp" => "搜索服务", _ => "搜索实例" };
        HomePage.Visibility = CreateButton.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
        LibraryPage.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
        HighlightPage();
        if (!keepTargets) Search.Clear();
        source = null;
        differences = false;
        if (home)
        {
            if (!keepTargets) Reset();
            Scroller.ScrollToTop();
            Reveal(HomePage);
        }
        else
        {
            ReadLibrary();
            Reveal(LibraryPage);
        }
    }

    void RefreshPage()
    {
        if (!IsLibrary) _ = Poll(true);
        else ReadLibrary();
    }

    void ReadLibrary()
    {
        library.Clear();
        foreach (var c in Board.All)
        {
            if (smokeTest && c.Row.Primary)
            {
                library[c.Id] = ["sample"];
                continue;
            }
            try { library[c.Id] = Store.Resources(c.Id, page == "mcp").ToHashSet(StringComparer.OrdinalIgnoreCase); }
            catch (Exception) { library[c.Id] = null; }
        }
        if (source != null && !library.ContainsKey(source)) source = null;
        RenderLibrary();
    }

    void RenderLibrary()
    {
        var names = library.Values.Where(values => values != null).SelectMany(values => values!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        LibraryTools.Children.Clear();
        void Option(string text, bool active, Action action)
        {
            var b = Btn(text, action);
            b.Margin = new Thickness(0, 0, 8, 5);
            if (active)
            {
                b.SetResourceReference(BackgroundProperty, "Tint");
                b.SetResourceReference(ForegroundProperty, "Blue");
            }
            LibraryTools.Children.Add(b);
        }
        Option($"全部  {names.Count}", source == null && !differences, () => { source = null; differences = false; RenderLibrary(); });
        Option("仅看差异", differences, () => { source = null; differences = true; RenderLibrary(); });
        foreach (var c in Board.All)
        {
            var count = library[c.Id]?.Count.ToString() ?? "读取失败";
            Option($"{c.Row.Name}   {count}", c.Id == source, () => { source = c.Id; differences = false; RenderLibrary(); });
        }

        LibraryTable.Children.Clear();
        var known = library.Values.Where(v => v != null).ToList();
        bool searching = Search.Text.Trim().Length > 0;
        var filtered = names.Where(n => !searching || n.Contains(Search.Text.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(n => source == null || library[source]?.Contains(n) == true)
            .Where(n => !differences || known.Any(set => !set!.Contains(n))).Order(StringComparer.OrdinalIgnoreCase);
        LibraryTable.Children.Add(ResourceRow(null));
        foreach (var name in filtered) LibraryTable.Children.Add(ResourceRow(name));
        if (LibraryTable.Children.Count == 1)
        {
            string message = searching ? "没有符合条件的结果" : differences ? "已读取的实例之间没有差异" : "此范围内未发现项目";
            if (source != null && library[source] == null) message = "无法读取此实例，请检查目录和配置。";
            LibraryTable.Children.Add(Txt(message));
        }
        if (library.Values.Any(v => v == null))
            LibraryTable.Children.Add(Txt("部分实例读取失败，差异比较只包含成功读取的实例。"));
    }

    Border ResourceRow(string? name)
    {
        bool header = name == null;
        Grid row = new() { Height = 46, Margin = new Thickness(12, 0, 12, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 260 });
        var title = new TextBlock
        {
            Text = name ?? (page == "skills" ? "技能名称" : "服务名称"),
            ToolTip = name,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            FontWeight = header ? FontWeights.SemiBold : FontWeights.Normal
        };
        row.Children.Add(title);
        foreach (var c in Board.All)
        {
            var index = row.ColumnDefinitions.Count;
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(142) });
            TextBlock cell;
            if (header)
                cell = new TextBlock
                {
                    Text = c.Row.Name,
                    FontWeight = FontWeights.SemiBold,
                    MaxWidth = 135,
                    ToolTip = c.Row.Name,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
            else if (library[c.Id] == null)
                cell = new TextBlock { Text = "读取失败", Foreground = BrushOf("#DC871E") };
            else if (library[c.Id]!.Contains(name!))
            {
                cell = Symbol("circle-check", 18);
                cell.Foreground = BrushOf("#0AA880");
                cell.ToolTip = page == "skills" ? "已安装" : "已配置";
            }
            else cell = new TextBlock { Text = "—", Foreground = BrushOf("#8592A7"), ToolTip = "未发现" };
            Grid.SetColumn(cell, index);
            cell.HorizontalAlignment = HorizontalAlignment.Center;
            cell.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(cell);
        }
        var frame = new Border { Child = row, BorderThickness = new Thickness(0, 0, 0, 1) };
        frame.SetResourceReference(Border.BorderBrushProperty, "Edge");
        if (header) frame.SetResourceReference(Border.BackgroundProperty, "Bg");
        return frame;
    }

    void SelectCard(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (Board.Batch && sender is Border { DataContext: Card card })
            card.Select(!card.Selected);
    }

    void RefreshLayout()
    {
        var rows = Board.Targets.Where(a => a.Visible).ToList();
        if (rows.Count == 2 && layoutMode == 0) layoutMode = 1;
        string hint = Board.Targets.Any(c => c.Live.State == State.Confirm) ? "请先在主账号卡片确认归属" :
            Board.Batch && Board.Targets.Count == 0 ? "请勾选运行中的实例" :
            Board.Targets.Any(c => c.Live.State == State.Background) ? "请从托盘打开窗口" :
            Board.Targets.Any(c => c.Live.State == State.Unknown) ? "窗口归属不明，请按 F5 刷新并检查权限" : "";
        var signature = hint + string.Join("|", rows.Select(c => c.Id + "=" + c.Row.Name)) + ":" + layoutMode;
        if (signature == layoutSignature) return;
        layoutSignature = signature;
        Presets.Children.Clear();
        Targets.Text = rows.Count == 0 ? "当前没有可排列的窗口" : $"{rows.Count} 个窗口  ·  " + string.Join("、", rows.Select(x => x.Row.Name));
        if (hint.Length > 0) Targets.Text += "　" + hint;
        Targets.ToolTip = Targets.Text;
        LayoutFeedback.Text = rows.Count switch
        {
            0 => hint.Length > 0 ? hint : "请先打开 Codex 窗口，并检查搜索和筛选条件。",
            1 => "当前仅有一个可控窗口。要分栏，请再打开或选择一个窗口。",
            _ => "点击下方布局立即排列窗口，使用管理器所在显示器的工作区。"
        };
        ApplyLayout.IsEnabled = rows.Count > 0;
        ApplyLayout.Content = rows.Count == 1 ? "铺满工作区" : "应用布局";
        Presets.Visibility = rows.Count >= 2 ? Visibility.Visible : Visibility.Collapsed;
        if (rows.Count < 2) return;
        if (rows.Count > 2) Preset(0, "自动平铺", rows);
        Preset(1, "左右分栏", rows);
        Preset(3, "上下分栏", rows);
        Preset(2, "左主右辅", rows);
    }

    void Preset(int mode, string title, List<Card> rows)
    {
        var sample = new Canvas { Width = 76, Height = 47 };
        var tiles = new Area(0, 0, 760, 470).Tile(rows.Count, mode);
        for (int i = 0; i < tiles.Length; i++)
        {
            var area = tiles[i];
            var block = new Border
            {
                CornerRadius = new CornerRadius(4),
                Width = Math.Max(1, area.Width / 10d - 2),
                Height = Math.Max(1, area.Height / 10d - 2),
                ToolTip = rows[i].Row.Name
            };
            int shade = rows[i].Artwork[^5] - '0';
            block.Background = BrushOf(shade switch { 0 => "#608BFF", 1 => "#9D85EF", _ => "#23B6AB" });
            Canvas.SetLeft(block, area.X / 10d);
            Canvas.SetTop(block, area.Y / 10d);
            sample.Children.Add(block);
        }
        var button = Btn(title, () => ApplyPreset(mode));
        button.ToolTip = "立即应用" + title;
        button.Margin = new Thickness(5, 0, 5, 0);
        button.Padding = new Thickness(4, 16, 4, 16);
        button.Content = Line(sample, title);
        if (layoutMode == mode)
        {
            button.SetResourceReference(BackgroundProperty, "Tint");
            button.SetResourceReference(BorderBrushProperty, "Blue");
            button.SetResourceReference(ForegroundProperty, "Blue");
        }
        Presets.Children.Add(button);
    }

    void Arrange(object sender, RoutedEventArgs e) => ApplyPreset(layoutMode);

    void ApplyPreset(int mode)
    {
        if (busy) { Say("请等待当前操作完成"); return; }
        var rows = Board.Targets.Where(a => a.Visible).ToList();
        if (rows.Count == 0) { Say("没有可排列的窗口"); return; }
        layoutMode = mode;
        RefreshLayout();
        LayoutFeedback.Text = $"正在排列 {rows.Count} 个窗口…";
        Say(LayoutFeedback.Text);
        _ = Run("layout", rows, mode);
    }
}
