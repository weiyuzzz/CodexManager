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
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int width, int height, uint flags);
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
    public static List<Client> Scan()
    {
        using var self = Process.GetCurrentProcess();
        using var query = new ManagementObjectSearcher("SELECT ProcessId,CommandLine,CreationDate FROM Win32_Process WHERE Name='ChatGPT.exe' AND SessionId=" + self.SessionId);
        query.Options.Timeout = TimeSpan.FromSeconds(7);
        using var rows = query.Get(); List<Client> clients = [];
        foreach (ManagementObject row in rows) using (row)
        {
            if (row["CommandLine"] is not string cmd || string.IsNullOrWhiteSpace(cmd)) throw new IOException("客户端参数不可读");
            var argv = Split(cmd);
            if (argv.Any(s => s.StartsWith("--type=", StringComparison.OrdinalIgnoreCase))) continue;
            try
            {
                using var proc = Process.GetProcessById(Convert.ToInt32(row["ProcessId"]));
                var started = proc.StartTime;
                if (proc.ProcessName.ToLowerInvariant() != "chatgpt" || Math.Abs((started - ManagementDateTimeConverter.ToDateTime((string)row["CreationDate"])).TotalMilliseconds) > 100) throw new IOException("进程已变化");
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
    internal static void Place(Client c, Area area)
    {
        ShowWindowAsync(Verify(c), 9);
        if (!SetWindowPos(Verify(c), 0, area.X, area.Y, area.Width, area.Height, 0x4014)) throw new IOException("排列窗口失败");
    }
    internal static void Launch(Catalog catalog, string id)
    {
        string alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "chatgpt-desktop.exe");
        if (!File.Exists(alias)) throw new IOException("未找到 chatgpt-desktop.exe，请检查桌面客户端和 Windows 应用执行别名。");
        using var _ = Process.Start(catalog.Launch(id, alias));
    }
}
