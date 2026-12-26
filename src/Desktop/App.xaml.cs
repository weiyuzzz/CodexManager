namespace Manager;

public partial class App : Application
{
    Mutex? mutex;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains("--smoke-test"))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var sandbox = Directory.CreateTempSubdirectory("CodexManager-smoke-");
            var result = 0;
            try
            {
                var w = new MainWindow(sandbox.FullName) { ShowInTaskbar = false, ShowActivated = false, Opacity = 0, IsHitTestVisible = false };
                w.Show(); w.CheckRender(); w.Close();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine(ex);
                result = 1;
            }
            finally { sandbox.Delete(true); }
            Shutdown(result); return;
        }
        mutex = new(false, @"Local\CodexManagerNative_v1", out var first);
        if (!first) { MessageBox.Show("管理器已启动。请从任务栏打开已有窗口。"); Shutdown(); return; }
        try { new MainWindow().Show(); }
        catch (Exception ex) { MessageBox.Show(ex.GetBaseException().Message, "启动失败"); Shutdown(1); }
    }
    protected override void OnExit(ExitEventArgs e) { mutex?.Dispose(); base.OnExit(e); }
}
