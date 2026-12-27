using Microsoft.Data.Sqlite;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Diagnostics;
using Tomlyn;
using Tomlyn.Model;

namespace Manager;

public record Instance(string Id, string Name, bool Archived = false)
{
    public bool Primary => Id == Catalog.Main;
}
public record Discovery(List<Instance> Found, List<string> Issues);
public sealed class Catalog
{
    public const string Main = "default";
    public static readonly Regex Valid = new(@"\ACodex-(?:[B-Z]|[0-9]{2,5})\z", RegexOptions.CultureInvariant);
    readonly string db, scope;
    public string Root { get; }
    public Catalog(string data, string root)
    {
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        scope = Root.ToUpperInvariant();
        Directory.CreateDirectory(data);
        db = new SqliteConnectionStringBuilder { DataSource = Path.Combine(data, "catalog.db"), Pooling = false }.ToString();
        using var c = Open();
        using var q = c.CreateCommand();
        q.CommandText = """
          CREATE TABLE IF NOT EXISTS instances (
            scope TEXT NOT NULL,id TEXT NOT NULL,name TEXT NOT NULL,archived INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY(scope,id), UNIQUE(scope,name COLLATE NOCASE),
            CHECK(archived IN(0,1)), CHECK(id!='default' OR archived=0));
          CREATE TABLE IF NOT EXISTS settings(k TEXT PRIMARY KEY,v TEXT);
          CREATE TABLE IF NOT EXISTS notes(scope TEXT PRIMARY KEY,body BLOB);
          INSERT INTO instances(scope,id,name) VALUES($r,'default','Codex A') ON CONFLICT(scope,id) DO NOTHING;
          """;
        q.Parameters.AddWithValue("$r", scope); q.ExecuteNonQuery();
    }
    SqliteConnection Open() { var c = new SqliteConnection(db); c.Open(); return c; }
    public object? Get(string key, bool note = false)
    {
        using var c = Open(); using var q = c.CreateCommand();
        q.CommandText = note ? "SELECT body FROM notes WHERE scope=$k" : "SELECT v FROM settings WHERE k=$k";
        q.Parameters.AddWithValue("$k", note ? scope : key); return q.ExecuteScalar();
    }
    public void Set(string key, object value, bool note = false)
    {
        using var c = Open(); using var q = c.CreateCommand();
        q.CommandText = note ? "INSERT OR REPLACE INTO notes VALUES($k,$v)" : "INSERT OR REPLACE INTO settings VALUES($k,$v)";
        q.Parameters.AddWithValue("$k", note ? scope : key); q.Parameters.AddWithValue("$v", value); q.ExecuteNonQuery();
    }
    public List<Instance> Read()
    {
        using var c = Open(); using var q = c.CreateCommand();
        q.CommandText = "SELECT id,name,archived FROM instances WHERE scope=$r ORDER BY id='default' DESC,rowid";
        q.Parameters.AddWithValue("$r", scope);
        using var reader = q.ExecuteReader(); List<Instance> result = [];
        while (reader.Read()) result.Add(new(reader.GetString(0), reader.GetString(1), reader.GetBoolean(2)));
        return result;
    }
    static void CheckName(string s)
    {
        if (s.Trim() != s || s.Length is < 1 or > 32 || s.Any(char.IsControl))
            throw new ArgumentException("请输入 1–32 字的实例名称，不含控制字符或首尾空格。");
    }
    static void SafeDirectory(string path)
    {
        for (var d = new DirectoryInfo(path); d != null; d = d.Parent)
            if (!d.Exists || (d.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("目录缺失或存在重定向，已停止操作：" + d.FullName);
    }
    public static string Plain(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("拒绝访问链接：" + path);
        return path;
    }
    public string Folder(string id)
    {
        if (!Valid.IsMatch(id)) throw new ArgumentException("禁止使用此实例编号");
        var p = Path.Combine(Root, id);
        SafeDirectory(Path.Combine(p, "Home")); SafeDirectory(Path.Combine(p, "Profile"));
        return p;
    }
    public string Home(string id) => id == Main ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex") : Path.Combine(Folder(id), "Home");
    public Discovery Scan()
    {
        SafeDirectory(Root);
        var known = Read().Select(x => x.Id).ToHashSet();
        List<Instance> found = []; List<string> issues = [];
        var old = new Dictionary<string, Instance>();
        var manager = Path.Combine(Root, "Manager");
        var index = Path.Combine(manager, "instances.json");
        if (File.Exists(index))
        {
            SafeDirectory(manager);
            if (new FileInfo(Plain(index)).Length > 4_194_304) throw new IOException("旧索引过大，已停止接入");
            using var doc = JsonDocument.Parse(File.ReadAllText(index));
            foreach (var field in doc.RootElement.EnumerateObject())
            {
                var v = field.Value;
                if (!Valid.IsMatch(field.Name) || !v.TryGetProperty("name", out var n) || string.IsNullOrWhiteSpace(n.GetString()))
                    throw new InvalidDataException("旧索引含有无效条目，已停止接入。");
                old.Add(field.Name, new(field.Name, n.GetString()!, v.TryGetProperty("archived", out var ar) && ar.GetBoolean()));
            }
        }
        var ids = old.Keys.Concat(Directory.GetDirectories(Root).Select(d => Path.GetFileName(d)).Where(n => Valid.IsMatch(n))).Distinct().Order();
        foreach (var id in ids.Where(id => !known.Contains(id)))
        {
            try { Folder(id); found.Add(old.GetValueOrDefault(id) ?? new(id, id.Replace('-', ' '))); }
            catch (Exception e) { issues.Add(e.Message); }
        }
        return new(found, issues);
    }
    void Insert(IEnumerable<Instance> items)
    {
        using var c = Open(); using var tx = c.BeginTransaction();
        foreach (var item in items)
        {
            Folder(item.Id); CheckName(item.Name);
            using var q = c.CreateCommand(); q.Transaction = tx;
            q.CommandText = "INSERT INTO instances(scope,id,name,archived) VALUES($r,$id,$n,$a)";
            q.Parameters.AddWithValue("$r", scope); q.Parameters.AddWithValue("$id", item.Id);
            q.Parameters.AddWithValue("$n", item.Name); q.Parameters.AddWithValue("$a", item.Archived); q.ExecuteNonQuery();
        }
        tx.Commit();
    }
    public void Import(IEnumerable<Instance> items)
    {
        // Resolve display-name collisions without changing the source index.
        var names = Read().Select(i => i.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Insert(items.Select(i =>
        {
            var n = i.Name;
            if (!names.Add(n)) { n = i.Id; int j = 1; while (!names.Add(n)) n = $"{i.Id} ({j++})"; }
            return i with { Name = n };
        }));
    }
    public Instance Create(string name, string? instructions = null)
    {
        name = name.Trim(); CheckName(name); var existing = Read();
        if (existing.Any(i => i.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException("名称已使用，请检查回收站。");
        SafeDirectory(Root);
        var suffixes = Enumerable.Range(66, 25).Select(i => ((char)i).ToString()).Concat(Enumerable.Range(26, 9974).Select(i => i.ToString()));
        var id = suffixes.Select(s => "Codex-" + s).First(i => !existing.Any(x => x.Id == i) && !Path.Exists(Path.Combine(Root, i)));
        var target = Path.Combine(Root, id);
        var tmp = Path.Combine(Root, ".create-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(tmp, "Home")); Directory.CreateDirectory(Path.Combine(tmp, "Profile"));
        if (!string.IsNullOrWhiteSpace(instructions))
        {
            using var file = new FileStream(Path.Combine(tmp, "Home", "AGENTS.md"), FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(file);
            writer.Write(instructions);
        }
        Directory.Move(tmp, target); // never merge with an existing profile
        var item = new Instance(id, name); Insert([item]); return item;
    }
    public void Rename(string id, string name)
    {
        name = name.Trim(); CheckName(name);
        using var c = Open(); using var q = c.CreateCommand();
        q.CommandText = "UPDATE instances SET name=$n WHERE scope=$r AND id=$id";
        q.Parameters.AddWithValue("$n", name); q.Parameters.AddWithValue("$r", scope); q.Parameters.AddWithValue("$id", id);
        if (q.ExecuteNonQuery() != 1) throw new InvalidOperationException("实例不存在");
    }
    public int Archive(IEnumerable<string> ids, bool hide)
    {
        using var c = Open(); using var tx = c.BeginTransaction(); int count = 0;
        foreach (var id in ids.Distinct().Where(s => Valid.IsMatch(s)))
        {
            using var q = c.CreateCommand(); q.Transaction = tx;
            q.CommandText = "UPDATE instances SET archived=$a WHERE scope=$r AND id=$id AND id!='default' AND archived!=$a";
            q.Parameters.AddWithValue("$r", scope); q.Parameters.AddWithValue("$id", id); q.Parameters.AddWithValue("$a", hide);
            count += q.ExecuteNonQuery();
        }
        tx.Commit(); return count;
    }
    public ProcessStartInfo Launch(string id, string executable, bool query = false)
    {
        if (!Read().Any(i => i.Id == id && !i.Archived)) throw new InvalidOperationException("未登记或已删除的实例");
        var info = new ProcessStartInfo(executable) { UseShellExecute = false };
        foreach (var key in info.Environment.Keys.ToArray())
            if (new[] { "CODEX_", "OPENAI_", "ELECTRON_" }.Any(s => key.StartsWith(s, StringComparison.OrdinalIgnoreCase))) info.Environment.Remove(key);
        if (id != Main)
        {
            var dir = Folder(id); string home = Path.Combine(dir, "Home"), profile = Path.Combine(dir, "Profile");
            info.Environment["CODEX_HOME"] = info.Environment["CODEX_SQLITE_HOME"] = home;
            info.WorkingDirectory = home;
            if (!query) { info.Environment["CODEX_ELECTRON_USER_DATA_PATH"] = profile; info.ArgumentList.Add("--user-data-dir=" + profile); }
        }
        if (query)
        {
            info.StandardInputEncoding = info.StandardOutputEncoding = new System.Text.UTF8Encoding(false);
            info.ArgumentList.Add("app-server"); info.RedirectStandardInput = info.RedirectStandardOutput = info.RedirectStandardError = info.CreateNoWindow = true;
            info.WorkingDirectory = Path.GetTempPath();
        }
        return info;
    }
    public List<string> Resources(string id, bool mcp)
    {
        string home = Home(id); SafeDirectory(home);
        if (!mcp)
        {
            string folder = Path.Combine(home, "skills"); if (!Directory.Exists(folder)) return [];
            SafeDirectory(folder);
            return Directory.EnumerateDirectories(folder).Where(p => !File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint) && File.Exists(Path.Combine(p, "SKILL.md"))).Select(p => Path.GetFileName(p)).Order().ToList();
        }
        var path = Path.Combine(home, "config.toml"); if (!File.Exists(path)) return [];
        string config = File.ReadAllText(Plain(path));
        if (Toml.TryToModel<TomlTable>(config, out var model, out var errors))
            return model.TryGetValue("mcp_servers", out var t) && t is TomlTable table ? table.Keys.Order().ToList() : [];
        throw new InvalidDataException("无法解析 TOML 配置");
    }
}
