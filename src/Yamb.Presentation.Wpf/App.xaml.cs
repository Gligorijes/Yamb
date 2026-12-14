using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Yamb.Application;
using Yamb.Infrastructure;

namespace Yamb.Presentation.Wpf;

public partial class App : System.Windows.Application
{
    private ServiceProvider? _provider;
    private SingleInstanceGuard? _singleInstance;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            WpfSettings.Load();
            Localization.Apply(WpfSettings.Language);
            ThemeManager.Apply(WpfSettings.Theme);
            GameSounds.Preload();

            var dataDir = WpfSettings.DataDirectory;
            _singleInstance = SingleInstanceGuard.Create(dataDir, ActivateMainWindow);
            if (!_singleInstance.IsFirstInstance)
            {
                Shutdown(0);
                return;
            }

            Directory.CreateDirectory(dataDir);
            var dbPath = Path.Combine(dataDir, "yamb.db");

            var services = new ServiceCollection();
            services.AddYambApplication();
            services.AddYambInfrastructure($"Data Source={dbPath}");
            services.AddSingleton<MainWindow>();
            _provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true
            });

            await _provider.InitializeYambDatabaseAsync();

            var mainWindow = _provider.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            mainWindow.Show();
        }
        catch (Exception ex)
        {
            CrashReporter.Show(ex, "L.App.StartErrorTitle", "startup");
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        WpfSettings.Save();
        _singleInstance?.Dispose();
        _provider?.Dispose();
        base.OnExit(e);
    }

    private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        CrashReporter.Show(e.Exception, "L.App.ErrorTitle", "dispatcher");
        e.Handled = true;
    }

    private void ActivateMainWindow()
    {
        if (MainWindow is not { } window) return;

        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;

        window.Show();
        window.Activate();
        window.Topmost = true;
        window.Topmost = false;
        window.Focus();
    }
}
