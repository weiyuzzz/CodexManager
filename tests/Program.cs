using Manager;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using System.Diagnostics;
using System.Reflection;

if (args.Contains("app-server"))
{
    while (Console.ReadLine() is string line)
    {
        using var message = JsonDocument.Parse(line);
        if (!message.RootElement.TryGetProperty("id", out var id)) continue;
        string value = id.GetInt32() switch
        {
            1 => "{}",
            2 => """{"account":{"email":"delta@work.test"}}""",
            _ => """{"rateLimits":{"primary":{"usedPercent":81,"windowDurationMins":300,"resetsAt":2000000000},"secondary":null}}"""
        };
        Console.WriteLine("""{"method":"event"}""");
        Console.WriteLine("{\"id\":" + id + ",\"result\":" + value + "}");
    }
    return;
}
var tmp = Directory.CreateTempSubdirectory("codex-tests-");
int count = 0;
void Assert(bool condition, string title)
{
    if (!condition) throw new Exception(title);
    Console.WriteLine("PASS " + title); count++;
}
void Refuse(Action action, string title)
{
    try { action(); } catch { Assert(true, title); return; }
    throw new Exception("expected refusal: " + title);
}
try
{
    string root = Path.Combine(tmp.FullName, "示例 多开"), data = Path.Combine(tmp.FullName, "data");
    string dir(string id, string part) => Path.Combine(root, id, part);
    Directory.CreateDirectory(dir("Manager", ""));
    foreach (string id in new[] { "Codex-B", "Codex-C", "Codex-D" })
        foreach (string part in new[] { "Home", "Profile" }) Directory.CreateDirectory(dir(id, part));
    Directory.CreateDirectory(dir("Codex-E", "Home"));
    string index = dir("Manager", "instances.json");
    string original = """{"Codex-B":{"name":"前端","archived":false},"Codex-D":{"name":"后端","archived":true}}""";
    File.WriteAllText(index, original);
    var store = new Catalog(data, root);
    var preview = store.Scan();
    Assert(preview.Found.Count == 3 && preview.Issues.Count == 1 && store.Read().Count == 1, "read-only preview, missing profile, directory-only C");
    store.Import(preview.Found);
    Assert(store.Scan().Found.Count == 0 && store.Read().Single(i => i.Id == "Codex-D").Archived, "idempotent scan, preserve old archives");
    Assert(store.Read()[0].Primary && store.Archive([Catalog.Main], true) == 0, "protect primary");
    store.Rename(Catalog.Main, "重命名主账号");
    Assert(store.Archive([Catalog.Main, "Codex-B", "Codex-B"], true) == 1 && !store.Read()[0].Archived, "batch skips renamed primary");
    using (var db = new SqliteConnection("Data Source=" + Path.Combine(data, "catalog.db") + ";Pooling=False"))
    {
        db.Open(); using var q = db.CreateCommand(); q.CommandText = "UPDATE instances SET archived=1 WHERE id='default'";
        Refuse(() => q.ExecuteNonQuery(), "SQL constraint refuses main archive");
    }
    Refuse(() => store.Launch("Codex-B", "test"), "reject launching archived entry");
    Assert(store.Archive(["Codex-B"], false) == 1 && Directory.Exists(dir("Codex-B", "Home")), "restore same directory");
    var extra = store.Create("文档");
    Assert(extra.Id == "Codex-F" && Directory.Exists(dir(extra.Id, "Profile")), "skip occupied unindexed path");
    Refuse(() => store.Create("文档"), "duplicate names");
    Refuse(() => store.Folder("../escape"), "path traversal");
    if (!OperatingSystem.IsWindows())
    {
        Directory.CreateSymbolicLink(dir("Codex-Z", "").TrimEnd('/'), Path.Combine(root, "Codex-B"));
        Refuse(() => store.Folder("Codex-Z"), "directory redirection denied");
    }
    Environment.SetEnvironmentVariable("CODEX_DUMMY", "wrong");
    var a = store.Launch(Catalog.Main, "alias"); var b = store.Launch("Codex-B", "alias"); var c = store.Launch("Codex-C", "alias");
    Assert(a.ArgumentList.Count == 0 && !a.Environment.ContainsKey("CODEX_HOME") && !a.Environment.ContainsKey("CODEX_DUMMY"), "default environment isolation");
    Assert(b.Environment["CODEX_HOME"] == dir("Codex-B", "Home") && b.Environment["CODEX_SQLITE_HOME"] == b.WorkingDirectory && b.Environment["CODEX_ELECTRON_USER_DATA_PATH"] == dir("Codex-B", "Profile") && c.WorkingDirectory != b.WorkingDirectory, "independent launch packages");
    Assert(Detector.Profile(["alias", .. b.ArgumentList]) == dir("Codex-B", "Profile") && Detector.Profile(["alias", "--user-data-dir", dir("Codex-C", "Profile")]) == dir("Codex-C", "Profile"), "both profile argument forms preserve spaces");
    var m = new Client(25, 600, 109, null); var active = new Client(27, 700, 110, dir("Codex-B", "Profile"));
    Live Check(string id, List<Client>? rows, Client? primary = null, bool waiting = false) => Detector.Resolve(root, id, rows, waiting, primary);
    Assert(Check("Codex-B", [m, active]).Client == active && Check("Codex-C", [m, active]).State == State.Offline, "B and C process matching");
    Assert(Check(Catalog.Main, [m]).State == State.Confirm && Check(Catalog.Main, [m], m).State == State.Visible, "explicit main confirmation");
    Assert(Check(Catalog.Main, [m with { Started = 999 }], m).State == State.Confirm, "PID reuse invalidates association");
    Assert(Check("Codex-B", [active, active]).State == State.Unknown && Check("Codex-B", null).State == State.Unknown, "conflicting and failed probes");
    Assert(Check("Codex-B", [], null, true).State == State.Starting && Check("Codex-B", [active with { Hwnd = 0 }]).State == State.Background, "pending and hidden windows");
    Assert(Check("Codex-B", [active with { Profile = "" }]).State == State.Unknown, "malformed profile");
    var screen = new Area(-1599, 0, 1599, 901);
    for (int i = 0; i < 4; i++) for (int n = 1; n < 10; n++)
    {
        var tiles = screen.Tile(n, i);
        if (tiles.Length != n || tiles.Sum(t => t.Width * t.Height) != 1599 * 901 || tiles.Any(t => t.X < screen.X || t.X + t.Width > 0 || t.Y < 0 || t.Y + t.Height > 901)) throw new Exception("tile layout");
    }
    Assert(screen.Tile(2,3)[1].Y==450 && screen.Tile(2,2)[0].Width==959,"36 layout cases including vertical and asymmetric splits");
    Directory.CreateDirectory(dir("Codex-B", "Home/skills/sample"));
    File.WriteAllText(dir("Codex-B", "Home/skills/sample/SKILL.md"), "hello");
    File.WriteAllText(dir("Codex-B", "Home/config.toml"), "[mcp_servers.docs]\ncommand='demo'\n[mcp_servers.docs.env]\nSECRET='hidden'");
    Assert(store.Resources("Codex-B", true).Single() == "docs" && store.Resources("Codex-B", false).Single() == "sample", "read resource names only");
    Assert(File.ReadAllText(index) == original, "legacy index unchanged");
    File.WriteAllText(index, "{");
    Refuse(() => store.Scan(), "malformed JSON not overwritten");
    Assert(screen.Matches(screen with { X = screen.X + 1 }) &&
        !screen.Matches(screen with { Width = screen.Width + 50 }) &&
        !screen.Matches(screen with { Y = 30 }), "verify moved windows with rounding tolerance");
    Quota Parse(string json) => Quota.Parse(JsonSerializer.Deserialize<JsonElement>("""{"account":{"email":null}}"""),
        JsonSerializer.Deserialize<JsonElement>(json));
    var buckets = Parse("""{"rateLimits":{"primary":{"usedPercent":1}},"rateLimitsByLimitId":{"codex":{"primary":{"usedPercent":21,"windowDurationMins":300},"secondary":{"usedPercent":100,"windowDurationMins":10080}}}}""");
    Assert(buckets.First?.Left == 79 && buckets.Second?.Left == 0 && buckets.Second.Minutes == 10080, "prefer Codex bucket and retain exhausted weekly limit");
    Assert(Parse("""{"rateLimitsByLimitId":{"codex":null},"rateLimits":{"secondary":{"usedPercent":0}}}""").Second?.Left == 100, "fallback to legacy weekly window");
    Refuse(() => Parse("""{"rateLimits":{"primary":null,"secondary":null}}"""), "missing windows are not successful reads");
    Refuse(() => Parse("""{"rateLimits":{"limitId":"other","primary":{"usedPercent":5}}}"""), "do not mix in unrelated model limits");
    var cli = store.Launch("Codex-B", Environment.ProcessPath!, true);
    if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet") cli.ArgumentList.Insert(0, Assembly.GetExecutingAssembly().Location);
    var quota = await Quota.Query(cli);
    Assert(quota.Identity == "de***@work.test" && quota.First?.Left == 19 && quota.First.Minutes == 300 && quota.Second == null, "mock app-server stdio, unknown secondary, masked identity");
    Assert(QuotaCli.ProtectedPackage(@"C:\Program Files\WindowsApps\OpenAI.Codex_123\app\resources\codex.exe"),
        "skip WindowsApps package binaries");
    string npm = Path.Combine(tmp.FullName, "npm");
    string native = Path.Combine(npm, "vendor", "x86_64-pc-windows-msvc", "bin", "codex.exe");
    Directory.CreateDirectory(Path.GetDirectoryName(native)!);
    File.WriteAllText(native, "");
    Assert(QuotaCli.Candidates(null, tmp.FullName, npm).Single() == native, "discover npm native bin layout");
    int attempts = 0;
    var recovered = await QuotaCli.Read(["denied", "denied", native], path =>
    {
        attempts++;
        if (path != native) throw new System.ComponentModel.Win32Exception(5);
        return Task.FromResult(quota);
    });
    Assert(attempts == 2 && recovered == quota, "access denied falls back once per distinct executable");
    attempts = 0;
    try
    {
        await QuotaCli.Read(["first", "second"], path =>
        {
            attempts++;
            throw new InvalidOperationException("login");
        });
    }
    catch (InvalidOperationException e) when (e.Message == "login") { Assert(attempts == 1, "never retry an account error with another CLI"); }
    var bundle = Directory.CreateDirectory(Path.Combine(tmp.FullName, "cli"));
    File.WriteAllText(Path.Combine(bundle.FullName, "codex.exe"), "invalid");
    Refuse(() => QuotaCli.Candidates(null, tmp.FullName, npm).ToList(), "reject modified bundled CLI");
    if (args.Length == 2 && args[0] == "--empty-cli")
    {
        var real = store.Launch(extra.Id, args[1], true);
        real.Environment.Clear();
        real.Environment["HOME"] = tmp.FullName;
        real.Environment["CODEX_HOME"] = dir(extra.Id, "Home");
        real.Environment["PATH"] = Environment.GetEnvironmentVariable("PATH");
        try { await Quota.Query(real); throw new Exception("Unexpected query result"); }
        catch (InvalidOperationException ex) when (ex.Message == "此目录尚未登录") { Assert(true, "installed CLI initialize + account/read, isolated empty home"); }
    }
    var preset = store.Create("模板实例", "project instructions");
    Assert(File.ReadAllText(dir(preset.Id, "Home/AGENTS.md")) == "project instructions" && !File.Exists(dir(extra.Id, "Home/AGENTS.md")), "template writes only to newly opted-in instance");
    Assert(new Catalog(data, tmp.FullName).Read().Count == 1, "independent root catalogs");
    Console.WriteLine($"Passed {count} checks.");
}
finally { tmp.Delete(true); }
