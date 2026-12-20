using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using LocalXI.App.Audio;
using System.Windows.Threading;
using LocalXI.App.ViewModels;
using LocalXI.Core;

namespace LocalXI.App;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private LauncherService? _launcher;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // An elevated copy started for one admin task (registry, firewall): do it and exit without any UI.
        if (e.Args.Length > 0 && e.Args[0] == Elevation.Flag)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Shutdown(await Elevation.ExecuteAsync(e.Args));
            return;
        }

        // Two launchers driving one database would fight; bring the user back to the first one instead.
        _singleInstance = new Mutex(initiallyOwned: true, @"Local\LocalXI-Launcher", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("LocalXI is already running.", "LocalXI", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        var launcher = new LauncherService(AppPaths.Resolve());
        _launcher = launcher;
        DispatcherUnhandledException += OnUnhandledException;

        ViewerSounds.Initialize(() => launcher.Config);
        EventManager.RegisterClassHandler(typeof(RadioButton), UIElement.MouseEnterEvent, new MouseEventHandler((sender, _) =>
        {
            if (IsNavItem(sender))
            {
                ViewerSounds.PlayMenuHover();
            }
        }));
        EventManager.RegisterClassHandler(typeof(RadioButton), ButtonBase.ClickEvent, new RoutedEventHandler((sender, _) =>
        {
            if (IsNavItem(sender))
            {
                ViewerSounds.PlayMenuClick();
            }
        }));

        var window = new MainWindow { DataContext = new MainViewModel(launcher) };
        window.ContentRendered += (_, _) => ViewerSounds.PlayOnce(ViewerSounds.Startup);
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ViewerSounds.Close();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    /// <summary>The left menu's buttons sound as the PlayOnline Viewer's did: one sound on hover, another on click.</summary>
    private static bool IsNavItem(object sender) => sender is RadioButton { GroupName: "nav", IsEnabled: true };

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        _launcher?.Logs.Add("launcher", "Unexpected error: " + e.Exception);
        var message = string.IsNullOrWhiteSpace(e.Exception.Message) ? e.Exception.GetType().Name : e.Exception.Message;
        MessageBox.Show($"{message}\n\nThe Logs page has the details.", "LocalXI - something went wrong", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
