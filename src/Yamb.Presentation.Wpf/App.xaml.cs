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
    private IServiceScope? _scope;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            WpfSettings.Load();
            Localization.Apply(WpfSettings.Language);
            ThemeManager.Apply(WpfSettings.Theme);

            var dataDir = WpfSettings.DataDirectory;
            Directory.CreateDirectory(dataDir);
            var dbPath = Path.Combine(dataDir, "yamb.db");

            var services = new ServiceCollection();
            services.AddYambApplication();
            services.AddYambInfrastructure($"Data Source={dbPath}");
            services.AddScoped<MainWindow>();
            _provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true
            });

            await _provider.InitializeYambDatabaseAsync();

            _scope = _provider.CreateScope();
            var mainWindow = _scope.ServiceProvider.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            mainWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ErrorText.From(ex),
                Localization.Text("L.App.StartErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        WpfSettings.Save();
        _scope?.Dispose();
        _provider?.Dispose();
        base.OnExit(e);
    }

    private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            ErrorText.From(e.Exception),
            Localization.Text("L.App.ErrorTitle"),
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
