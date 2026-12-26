using System.ComponentModel;
using System.Windows.Media;

namespace Manager;

public sealed class Card : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public required Instance Row { get; init; }
    public string Id => Row.Id;
    public Live Live { get; private set; } = new(State.Unknown);
    bool selected;
    public bool Selected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            selected = value;
            PropertyChanged?.Invoke(this, new(nameof(Selected)));
        }
    }
    public void Select(bool value) => Selected = value;
    public bool Batch { get; private set; }
    public bool Expanded { get; private set; }
    public double Width { get; private set; }
    public required string Artwork { get; init; }
    public bool Offline => Live.State == State.Offline;
    public bool HasQuota => Usage?.First != null || Usage?.Second != null;
    public Quota? Usage { get; private set; }
    public bool Low => Usage?.First?.Left < 20 || Usage?.Second?.Left < 20;
    public string Caption => Usage is { } u ? $"{u.Identity} · {u.Time:HH:mm} 快照" : Row.Primary ? "系统默认实例" : Id;
    public string Label1 => Usage?.First?.Caption ?? "短周期额度";
    public string Label2 => Usage?.Second?.Caption ?? "长周期额度";
    public int Amount1 => Usage?.First?.Left ?? 0;
    public int Amount2 => Usage?.Second?.Left ?? 0;
    public string Tone1 => Amount1 < 20 ? "#FFA143" : "#4A86FA";
    public string Tone2 => Amount2 < 20 ? "#FFA143" : "#4A86FA";
    public string Percent1 => Usage?.First is { } a ? a.Left + "%" : "—";
    public string Percent2 => Usage?.Second is { } a ? a.Left + "%" : "—";
    public string Tip => Usage is null ? "尚未读取，点击更多操作 → 查询额度" : $"查询于 {Usage.Time:g}。重置时间　{Usage.First?.Reset:g}　{Usage.Second?.Reset:g}";
    public bool Visible => Live.State == State.Visible;
    public bool Enabled => Live.State is State.Visible or State.Offline or State.Confirm;
    public string Light => Visible ? "#0CB081" : Live.State is State.Unknown or State.Confirm ? "#DD861B" : "#8392A8";
    public string Status => (Live.State switch { State.Visible => "运行中", State.Background => "无窗口", State.Starting => "启动中", State.Offline => "未启动", State.Confirm => "待确认", _ => "待检查" });
    public string Action => Live.State switch { State.Visible => "定位窗口", State.Offline => "启动实例", State.Confirm => "确认归属", State.Background => "检查托盘", State.Starting => "正在启动", _ => "状态未知" };
    public void Sync(Live live, double width, bool batch, bool expanded, Quota? usage)
    {
        if ((Live, Width, Batch, Expanded, Usage) == (live, width, batch, expanded, usage)) return;
        Live = live; Width = width; Batch = batch; Expanded = expanded; Usage = usage;
        PropertyChanged?.Invoke(this, new(null));
    }
}
public sealed class Board : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public List<Card> All { get; private set; } = [];
    public List<Card> Cards { get; private set; } = [];
    public List<Instance> Bin { get; private set; } = [];
    public string Root { get; private set; } = "";
    public bool Compact, Batch;
    public int Filter;
    public string Query = "";
    public readonly Dictionary<string, Quota> Usage = [];
    public readonly Dictionary<string, DateTime> Pending = [];
    public Client? Confirmed;
    public List<Client>? Last;
    public List<Card> Targets => Cards.Where(a => !Batch || a.Selected).ToList();
    public Live Check(string id, List<Client>? scan) => Detector.Resolve(Root, id, scan, Pending.GetValueOrDefault(id) > DateTime.UtcNow, Confirmed);
    public void Reload(Catalog store)
    {
        Root = store.Root;
        var rows = store.Read();
        Bin = rows.Where(a => a.Archived).ToList();
        All = rows.Where(a => !a.Archived).Select(a =>
        {
            int number = a.Primary ? 0 : int.TryParse(a.Id[6..], out int n) ? n : a.Id[^1] - 'A';
            return new Card { Row = a, Artwork = $"pack://application:,,,/Assets/wave{number % 3}.jpg" };
        }).ToList();
        Batch = false;
        PropertyChanged?.Invoke(this, new(nameof(Root)));
    }
    public void Draw(double width)
    {
        int columns = width >= 932 ? 3 : width >= 618 ? 2 : 1;
        foreach (var c in All)
        {
            var live = Check(c.Id, Last);
            if (live.Running) Pending.Remove(c.Id);
            c.Sync(live, Math.Max(300, Math.Floor(width / columns)), Batch, !Compact, Usage.GetValueOrDefault(c.Id));
        }
        var visible = All.Where(c => Match(c, Filter) && (c.Row.Name + " " + c.Id + " " + c.Caption).Contains(Query, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!Cards.SequenceEqual(visible)) { Cards = visible; PropertyChanged?.Invoke(this, new(nameof(Cards))); }
    }
    public static bool Match(Card c, int f) => f switch { 1 => c.Live.Running, 2 => c.Live.State == State.Offline, 3 => c.Low, _ => true };
}
