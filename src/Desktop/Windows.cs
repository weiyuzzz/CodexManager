global using System.IO;
global using System.Windows;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
namespace Manager;

internal static class Windows
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern nint CommandLineToArgvW(string line, out int n);
    [DllImport("kernel32.dll")] static extern nint LocalFree(nint p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(nint h, int n);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")] static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] static extern bool PostMessageW(nint h, uint m, nint w, nint l);
    [DllImport("user32.dll")] static extern bool IsZoomed(nint h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint h, out Rect rect);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPos(nint h, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern nint MonitorFromWindow(nint h, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfoW(nint h, ref MonitorInfo info);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Rect Screen, Work; public int Flags; }
    internal static Area Screen(nint hwnd)
    {
        MonitorInfo mi = new() { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfoW(MonitorFromWindow(hwnd, 2), ref mi)) throw new IOException("无法确定显示器工作区域");
        var r = mi.Work; return new(r.L, r.T, r.R - r.L, r.B - r.T);
    }
    static string[] Split(string line)
    {
        var p = CommandLineToArgvW(line, out var n);
        if (p == 0) throw new IOException("读取进程参数失败");
        try { return Enumerable.Range(0, n).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, i * IntPtr.Size))!).ToArray(); }
        finally { LocalFree(p); }
    }
    internal static bool IsDesktop(string path) => Path.IsPathFullyQualified(path) &&
        File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "resources", "app.asar"));

    internal static string? FindCli(List<Client>? clients)
    {
        foreach (var client in clients ?? [])
        {
            try
            {
                using var process = Process.GetProcessById(client.Pid);
                if (process.StartTime.ToUniversalTime().Ticks != client.Started ||
                    process.MainModule?.FileName is not string app) continue;
                var bundled = Path.Combine(Path.GetDirectoryName(app)!, "resources", "codex.exe");
                if (File.Exists(bundled)) return bundled;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        string npm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "node_modules", "@openai", "codex");
        foreach (string dir in new[] { npm, Path.Combine(npm, "node_modules", "@openai", "codex-win32-x64") })
        {
            string exe = Path.Combine(dir, "vendor", "x86_64-pc-windows-msvc", "codex", "codex.exe");
            if (File.Exists(exe)) return exe;
        }
        return null;
    }
    public static List<Client> Scan()
    {
        using var self = Process.GetCurrentProcess();
        using var query = new ManagementObjectSearcher("SELECT Name,ExecutablePath,ProcessId,CommandLine,CreationDate FROM Win32_Process WHERE (Name='ChatGPT.exe' OR Name='Codex.exe') AND SessionId=" + self.SessionId);
        query.Options.Timeout = TimeSpan.FromSeconds(7);
        using var rows = query.Get(); List<Client> clients = [];
        foreach (ManagementObject row in rows) using (row)
        {
            // The desktop app and the native CLI share the name Codex.exe.
            var name = Path.GetFileNameWithoutExtension((string)row["Name"]);
            if (name.Equals("codex", StringComparison.OrdinalIgnoreCase) &&
                row["ExecutablePath"] is string path && !IsDesktop(path)) continue;
            if (row["CommandLine"] is not string cmd || string.IsNullOrWhiteSpace(cmd)) throw new IOException("客户端参数不可读");
            var argv = Split(cmd);
            if (name.Equals("codex", StringComparison.OrdinalIgnoreCase) && row["ExecutablePath"] is not string &&
                (argv.Length == 0 || !IsDesktop(argv[0]))) continue;
            if (argv.Any(s => s.StartsWith("--type=", StringComparison.OrdinalIgnoreCase))) continue;
            try
            {
                using var proc = Process.GetProcessById(Convert.ToInt32(row["ProcessId"]));
                var started = proc.StartTime;
                if (!proc.ProcessName.Equals(name, StringComparison.OrdinalIgnoreCase) || Math.Abs((started - ManagementDateTimeConverter.ToDateTime((string)row["CreationDate"])).TotalMilliseconds) > 100) throw new IOException("进程已变化");
                clients.Add(new(proc.Id, started.ToUniversalTime().Ticks, proc.MainWindowHandle, Detector.Profile(argv)));
            }
            catch (ArgumentException) { throw new IOException("客户端正在退出"); }
        }
        return clients;
    }
    public static string Title(Client c)
    {
        using var p = Process.GetProcessById(c.Pid);
        return p.StartTime.ToUniversalTime().Ticks == c.Started ? p.MainWindowTitle : throw new IOException("进程已变化");
    }
    static nint Verify(Client c)
    {
        using var p = Process.GetProcessById(c.Pid);
        if (c.Hwnd == 0 || p.StartTime.ToUniversalTime().Ticks != c.Started || p.MainWindowHandle != c.Hwnd ||
          GetWindowThreadProcessId(c.Hwnd, out var pid) == 0 || pid != c.Pid) throw new IOException("窗口已变化，请刷新");
        return c.Hwnd;
    }
    internal static bool Focus(Client c)
    {
        var h = Verify(c); ShowWindowAsync(h, IsIconic(h) ? 9 : 5); return SetForegroundWindow(h);
    }
    internal static void Close(Client c)
    {
        if (!PostMessageW(Verify(c), 0x10, 0, 0)) throw new IOException("无法发送关闭请求");
    }
    internal static async Task Place(Client c, Area area)
    {
        var h = Verify(c);
        if (IsIconic(h) || IsZoomed(h))
        {
            ShowWindowAsync(h, 9);
            for (int i = 0; i < 40 && (IsIconic(h) || IsZoomed(h)); i++) await Task.Delay(40);
            if (IsIconic(h) || IsZoomed(h)) throw new IOException("无法还原窗口，请退出全屏并检查权限");
        }
        // Queue the move without blocking on the other process. Raise it above the manager.
        const uint asyncNoActivate = 0x4000 | 0x0010;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (!SetWindowPos(Verify(c), 0, area.X, area.Y, area.Width, area.Height, asyncNoActivate))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            for (int i = 0; i < 8; i++)
            {
                await Task.Delay(75);
                if (GetWindowRect(Verify(c), out var r) && !IsIconic(h) && !IsZoomed(h) &&
                    area.Matches(new Area(r.L, r.T, r.R - r.L, r.B - r.T))) return;
            }
        }
        throw new IOException("窗口未达到目标位置或大小，请减少分栏数并检查最小窗口尺寸及权限");
    }
    internal static void Launch(Catalog catalog, string id)
    {
        string apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps");
        string alias = Path.Combine(apps, "codex-desktop.exe");
        if (!File.Exists(alias)) alias = Path.Combine(apps, "chatgpt-desktop.exe");
        if (!File.Exists(alias)) throw new IOException("未找到 codex-desktop.exe 或 chatgpt-desktop.exe，请检查桌面客户端和 Windows 应用执行别名。");
        using var _ = Process.Start(catalog.Launch(id, alias));
    }
}
