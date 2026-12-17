using System.Windows;
using SteadyLaser.Core;

namespace SteadyLaser.App;

/// <summary>
///     SteadyLaser            opens the app, with its settings window
///     SteadyLaser --login    the same, quietly (Windows opened it at login)
///     SteadyLaser --quit     asks the running app to quit
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (CursorGuard.IsWanted(args)) return CursorGuard.Run(args);

        using var only = new Mutex(true, @"Local\SteadyLaser", out var first);
        var quit = args.Contains("--quit");
        if (!first || quit)
        {
            if (!first) MessageWindow.TellRunningApp(quit);
            return 0;
        }

        try
        {
            return Run(quiet: args.Contains(LoginItem.Argument));
        }
        catch (Exception e)
        {
            Log.Error("crash", e);
            CursorHider.RestoreNow();
            MessageBox.Show($"Steady Laser หยุดทำงาน\n\n{e.Message}\n\nรายละเอียดอยู่ใน {Log.FilePath}", "Steady Laser",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }

    private static int Run(bool quiet)
    {
        Log.Write($"Steady Laser {typeof(Program).Assembly.GetName().Version?.ToString(3)} on {Environment.OSVersion.Version}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception x) Log.Error("crash", x);
            CursorHider.RestoreNow();
        };

        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown, ThemeMode = ThemeMode.System };
        application.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/SteadyLaser;component/UI/Styles.xaml"),
        });

        using var window = new MessageWindow();
        using var app = new LaserApp(window, OpenSettingsFile());
        SettingsWindow? settings = null;
        LearnWindow? learn = null;

        using var tray = new TrayIcon(window, app, new TrayMenu(app, ShowSettings, LearnButton, Quit), ShowSettings);
        window.ShowSettings += ShowSettings;
        window.Quit += Quit;
        application.SessionEnding += (_, _) => Quit();
        app.Start();
        if (!quiet) ShowSettings();
        return application.Run();

        void ShowSettings()
        {
            if (settings is null)
            {
                settings = new SettingsWindow(app, LearnButton, Quit);
                settings.Closed += (_, _) => settings = null;
                settings.Show();
            }
            if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal;
            settings.Activate();
        }

        void LearnButton()
        {
            if (learn is null)
            {
                learn = new LearnWindow(app);
                learn.Closed += (_, _) => learn = null;
                learn.Show();
            }
            learn.Activate();
        }

        void Quit()
        {
            // First, and not left to the end of Main: when Windows shuts down
            // the app may not get that far.
            app.Dispose();
            application.Shutdown();
        }
    }

    private static Settings OpenSettingsFile()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SteadyLaser", "settings.json");
        var firstTime = !File.Exists(path);
        var settings = new Settings(path);
        // Out of the box the laser is the remote's: it shows while its button
        // is held, and the mouse stays a mouse.
        if (firstTime) settings.Mode = LaserMode.Hold;
        return settings;
    }
}
