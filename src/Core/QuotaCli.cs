using System.ComponentModel;
using System.Security.Cryptography;

namespace Manager;

public static class QuotaCli
{
    // @openai/codex 0.180.0-win32-x64, vendor/x86_64-pc-windows-msvc/bin/codex.exe
    const string Digest = "1CED3037C27AB68BD7E53E7EF5801293FEA743EC7474B6318D2788C8D0BBF9A2";

    public static bool ProtectedPackage(string path) =>
        path.Replace('\\', '/').Contains("/WindowsApps/", StringComparison.OrdinalIgnoreCase);

    public static IEnumerable<string> Candidates(string? configured, string baseDir, string npm)
    {
        string bundled = Path.Combine(baseDir, "cli", "codex.exe");
        if (configured != null && Path.IsPathFullyQualified(configured) && !ProtectedPackage(configured)
            && !configured.Equals(bundled, StringComparison.OrdinalIgnoreCase) && File.Exists(configured))
            yield return configured;
        if (File.Exists(bundled))
        {
            using var file = File.OpenRead(bundled);
            if (Convert.ToHexString(SHA256.HashData(file)) != Digest)
                throw new InvalidDataException("随附 CLI 校验失败，请重新解压完整安装包。");
            yield return bundled;
        }
        foreach (string dir in new[] { Path.Combine(npm, "node_modules", "@openai", "codex-win32-x64"), npm })
        foreach (string subdir in new[] { "bin", "codex" })
        {
            string exe = Path.Combine(dir, "vendor", "x86_64-pc-windows-msvc", subdir, "codex.exe");
            if (File.Exists(exe)) yield return exe;
        }
    }

    public static async Task<Quota> Read(IEnumerable<string> paths, Func<string, Task<Quota>> query)
    {
        Win32Exception? failure = null;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
        {
            if (!seen.Add(path)) continue;
            try { return await query(path); }
            catch (Win32Exception e) when (e.NativeErrorCode is 2 or 3 or 5 or 193 or 740) { failure = e; }
        }
        if (failure != null)
            throw new IOException($"Windows 无法启动额度查询程序（错误 {failure.NativeErrorCode}）。请检查安全策略或在系统设置选择可运行的官方 CLI。", failure);
        throw new FileNotFoundException("未找到独立 Codex CLI。请完整解压包含 cli 文件夹的压缩包，或在系统设置中选择官方 CLI。");
    }
}
