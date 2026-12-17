using System.Windows;

namespace SteadyLaser.Probe;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (CursorHiding.IsChild(args)) return CursorHiding.RunChild(args);

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception x) Report.Error("crash", x);
            CursorHiding.Restore();
        };
        app.DispatcherUnhandledException += (_, e) =>
        {
            Report.Error("unhandled", e.Exception);
            CursorHiding.Restore();
            MessageBox.Show($"โปรแกรมทดสอบหยุดทำงาน ผลที่ได้ถึงตรงนี้อยู่ใน\n{Report.FilePath}\n\n{e.Exception.Message}", "Steady Laser");
            e.Handled = true;
            app.Shutdown(1);
        };
        var panel = new Panel();
        var steps = new Steps(panel);
        app.Startup += async (_, _) =>
        {
            panel.Show();
            await steps.Run();
            app.Shutdown();
        };
        app.Exit += (_, _) => steps.Dispose();
        return app.Run();
    }
}
