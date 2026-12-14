using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Yamb.Application;
using Yamb.Infrastructure;
using Yamb.Presentation;

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
    .Build();

string? dataDir = Environment.GetEnvironmentVariable(
    InfrastructureDataPaths.DataDirectoryEnvironmentVariable);
string connectionString = configuration.GetConnectionString("YambDb") ?? string.Empty;
if (!string.IsNullOrWhiteSpace(dataDir))
    connectionString = $"Data Source={Path.Combine(dataDir, "yamb.db")}";
else if (string.IsNullOrWhiteSpace(connectionString))
    connectionString = $"Data Source={Path.Combine(InfrastructureDataPaths.DataDirectory, "yamb.db")}";
configuration["ConnectionStrings:YambDb"] = connectionString;

var services = new ServiceCollection();
services.AddYambApplication();
services.AddYambInfrastructure(configuration);
services.AddScoped<GameShell>();

await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
{
    ValidateOnBuild = true,
    ValidateScopes = true
});
await provider.InitializeYambDatabaseAsync();

await using var scope = provider.CreateAsyncScope();
await scope.ServiceProvider.GetRequiredService<GameShell>().RunAsync();

return 0;
