using System.Diagnostics;
using System.Text.Json;
namespace Manager;

public record Client(int Pid, long Started, nint Hwnd, string? Profile);
public enum State { Offline, Starting, Visible, Background, Unknown, Confirm }
public record Live(State State, Client? Client = null)
{
    public bool Running => State is State.Visible or State.Background or State.Confirm;
}
public class Detector
{
    public static string? Profile(string[] args)
    {
        for (int i = 1; i < args.Length; i++)
        {
            var s = args[i];
            if (s.StartsWith("--user-data-dir=", StringComparison.OrdinalIgnoreCase)) return s[16..];
            if (s.Equals("--user-data-dir", StringComparison.OrdinalIgnoreCase))
                return i + 1 < args.Length ? args[i + 1] : "";
        }
        return null;
    }
    public static Live Resolve(string root, string id, IReadOnlyList<Client>? scan, bool pending, Client? confirmed)
    {
        if (scan is null || scan.Any(c => c.Profile != null && !Path.IsPathFullyQualified(c.Profile))) return new(State.Unknown);
        var expected = Path.Combine(root, id, "Profile");
        var matches = scan.Where(c => id == Catalog.Main ? c.Profile == null : c.Profile != null &&
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(c.Profile)).Equals(expected, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count == 0) return new(pending ? State.Starting : State.Offline);
        if (matches.Count != 1) return new(State.Unknown);
        Client p = matches.Single();
        if (id == Catalog.Main && (confirmed == null || confirmed.Pid != p.Pid || confirmed.Started != p.Started))
            return new(State.Confirm, p);
        return new(p.Hwnd == 0 ? State.Background : State.Visible, p);
    }
}
public record Area(int X, int Y, int Width, int Height)
{
    public bool Matches(Area actual) =>
        Math.Abs(X - actual.X) <= 2 && Math.Abs(Y - actual.Y) <= 2 &&
        Math.Abs(Width - actual.Width) <= 2 && Math.Abs(Height - actual.Height) <= 2;

    public Area[] Tile(int count, int mode)
    {
        if (count <= 0) return [];
        if (count == 1) return [this];
        if (mode == 3)
            return Enumerable.Range(0, count).Select(i => Cell(0, 1, i, count)).ToArray();
        if (mode == 2)
        {
            var first = this with { Width = Width * 3 / 5 };
            var side = new Area(X + first.Width, Y, Width - first.Width, Height);
            return [first, .. side.Tile(count - 1, 3)];
        }
        int cols = mode == 1 ? count : (int)Math.Ceiling(Math.Sqrt(count));
        int rows = (count + cols - 1) / cols;
        return Enumerable.Range(0, count).Select(i => Cell(i % cols, Math.Min(cols, count - i / cols * cols), i / cols, rows)).ToArray();
    }
    Area Cell(int col, int cols, int row, int rows) => new(X + Width * col / cols, Y + Height * row / rows,
        Width * (col + 1) / cols - Width * col / cols, Height * (row + 1) / rows - Height * row / rows);
}
public record Limit(int Left, int? Minutes, DateTimeOffset? Reset)
{
    public string Caption => Minutes switch { 300 => "5 小时额度", 10080 => "每周额度", null => "剩余额度", _ when Minutes % 60 == 0 => $"{Minutes / 60} 小时", _ => $"{Minutes} 分钟" };
}
public record Quota(string Identity, Limit? First, Limit? Second, DateTimeOffset Time)
{
    public static Quota Parse(JsonElement identity, JsonElement result)
    {
        string who = "已登录";
        if (!identity.TryGetProperty("account", out var acc) || acc.ValueKind != JsonValueKind.Object) throw new InvalidOperationException("未能识别登录账号");
        if (acc.TryGetProperty("email", out var email) && email.GetString() is string mail && mail.IndexOf('@') is int at && at > 0)
            who = mail[..Math.Min(at, 2)] + "***" + mail[at..];
        result.TryGetProperty("rateLimits", out var legacy);
        JsonElement limits = default;
        if (result.TryGetProperty("rateLimitsByLimitId", out var buckets) && buckets.ValueKind == JsonValueKind.Object)
            buckets.TryGetProperty("codex", out limits);
        if (limits.ValueKind != JsonValueKind.Object ||
            (!HasWindow(limits, "primary") && !HasWindow(limits, "secondary")))
        {
            if (legacy.ValueKind != JsonValueKind.Object ||
                (legacy.TryGetProperty("limitId", out var key) && key.GetString() is not (null or "codex")))
                throw new InvalidOperationException("此账号未返回 Codex 额度");
            limits = legacy;
        }
        static bool HasWindow(JsonElement bucket, string key) =>
            bucket.TryGetProperty(key, out var window) && window.ValueKind == JsonValueKind.Object;
        Limit? Window(string name)
        {
            if (!limits.TryGetProperty(name, out var w) || w.ValueKind != JsonValueKind.Object) return null;
            int left = Math.Clamp(100 - (int)Math.Round(w.GetProperty("usedPercent").GetDouble()), 0, 100);
            return new(left, w.TryGetProperty("windowDurationMins", out var t) && t.TryGetInt32Safe(out var n) ? n : null,
             w.TryGetProperty("resetsAt", out var r) && r.ValueKind == JsonValueKind.Number ? DateTimeOffset.FromUnixTimeSeconds(r.GetInt64()).ToLocalTime() : null);
        }
        var first = Window("primary");
        var second = Window("secondary");
        if (first == null && second == null)
            throw new InvalidOperationException("已登录，但服务端未提供 Codex 周期额度。请核对账号和套餐。");
        return new(who, first, second, DateTimeOffset.Now);
    }
    public static async Task<Quota> Query(ProcessStartInfo info)
    {
        using var p = Process.Start(info) ?? throw new InvalidOperationException("无法启动 Codex CLI");
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(18));
        var ct = stop.Token;
        p.BeginErrorReadLine();
        async Task Send(object msg) => await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(msg).AsMemory(), ct);
        async Task<JsonElement> Call(int id, string method, object? args = null)
        {
            await Send(new { id, method, @params = args });
            while (await p.StandardOutput.ReadLineAsync(ct) is string s)
            {
                using var doc = JsonDocument.Parse(s); var m = doc.RootElement;
                if (!m.TryGetProperty("id", out var a) || !a.TryGetInt32Safe(out int actual) || id != actual || m.TryGetProperty("method", out _)) continue;
                if (m.TryGetProperty("error", out var error))
                {
                    int code = error.TryGetProperty("code", out var value) && value.TryGetInt32Safe(out var number) ? number : 0;
                    string reason = code switch
                    {
                        -32601 or -32602 => "请更新官方 Codex CLI",
                        401 or 403 => "请检查登录状态和工作区权限",
                        429 => "请求过于频繁，请稍后重试",
                        _ => "请检查网络和该实例的 ChatGPT 登录状态"
                    };
                    throw new InvalidOperationException($"{method} 查询失败（{code}）。{reason}");
                }
                return m.GetProperty("result").Clone();
            }
            throw new InvalidOperationException("App Server 提前退出");
        }
        try
        {
            p.StandardInput.AutoFlush = true;
            await Call(1, "initialize", new { clientInfo = new { name = "codex_manager", title = "Codex Manager", version = typeof(Quota).Assembly.GetName().Version?.ToString(3) } });
            await Send(new { method = "initialized" });
            var identity = await Call(2, "account/read", new { refreshToken = false });
            var account = identity.GetProperty("account");
            if (account.ValueKind == JsonValueKind.Null) throw new InvalidOperationException("此目录尚未登录");
            if (account.TryGetProperty("type", out var type) && type.GetString() != "chatgpt")
                throw new InvalidOperationException("此实例未使用 ChatGPT 登录。API Key 等登录方式无法查询 ChatGPT 订阅额度。");
            return Parse(identity, await Call(3, "account/rateLimits/read"));
        }
        finally
        {
            try { p.StandardInput.Close(); using var wait = new CancellationTokenSource(800); await p.WaitForExitAsync(wait.Token); }
            catch { if (!p.HasExited) p.Kill(true); }
        }
    }
}
static class JsonNumbers
{
    internal static bool TryGetInt32Safe(this JsonElement e, out int n) { n = 0; return e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out n); }
}
