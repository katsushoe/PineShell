using System.Net;
using System.Text.Json;
using PineShell.Core.Configuration;
using PineShell.Core.Logging;
using PineShell.Core.Sessions;
using PineShell.Infrastructure.Hosting;
using PineShell.Infrastructure.Logs;
using PineShell.Infrastructure.Workers;
using PineShell.Server;

const int StartupFailed = 1;
const int AlreadyRunning = 2;

FileLoggerProvider? files = null;
try
{
    var data = DataDirectory.Resolve(args);
    data.Create();
    files = new FileLoggerProvider(data.LogDirectory, TimeProvider.System);
    var startup = files.CreateLogger("Startup");
    AppDomain.CurrentDomain.UnhandledException += (_, e) =>
    {
        startup.LogCritical(e.ExceptionObject as Exception, "Unhandled exception");
        Environment.Exit(StartupFailed);
    };
    TaskScheduler.UnobservedTaskException += (_, e) =>
    {
        startup.LogError(e.Exception, "Unobserved task exception");
        e.SetObserved();
    };

    FileStream serverLock;
    try
    {
        serverLock = new FileStream(data.LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
    }
    catch (IOException exception)
    {
        startup.LogWarning(exception, "Another server is already using this data folder");
        return AlreadyRunning;
    }

    await using (serverLock.ConfigureAwait(false))
    {
        await RunAsync(data, files).ConfigureAwait(false);
    }

    return 0;
}
catch (Exception exception)
{
    files?.CreateLogger("Startup").LogCritical(exception, "The server stopped because of an error");
    return StartupFailed;
}

static async Task RunAsync(DataDirectory data, FileLoggerProvider files)
{
    var options = data.LoadOptions();
    var workerPath = options.WorkerPath ?? Path.Combine(AppContext.BaseDirectory, "worker", "PineShell.Worker.dll");
    if (!File.Exists(workerPath))
    {
        throw new FileNotFoundException("The worker was not found.", workerPath);
    }

    var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
    builder.Logging.ClearProviders().AddProvider(files).SetMinimumLevel(LogLevel.Warning).AddFilter("PineShell", LogLevel.Information);
    builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, options.Port));
    var services = builder.Services;
    services.AddSingleton(options);
    services.AddSingleton(files);
    services.AddSingleton(TimeProvider.System);
    services.AddSingleton(new AccessToken(data.LoadToken()));
    services.AddSingleton(provider => new SqliteLogStore(
        data.DatabasePath, TimeProvider.System, provider.GetRequiredService<ILogger<SqliteLogStore>>()));
    services.AddSingleton<ILogSink>(provider => provider.GetRequiredService<SqliteLogStore>());
    services.AddSingleton<IWorkerFactory>(provider => new WorkerProcessFactory(
        options.PwshPath, workerPath, provider.GetRequiredService<ILogger<WorkerProcessFactory>>()));
    services.AddSingleton(provider => new WorkerPool(
        provider.GetRequiredService<IWorkerFactory>(), options.SpareWorkers, provider.GetRequiredService<ILogger<WorkerPool>>()));
    services.AddSingleton<SessionManager>();
    services.AddHostedService<MaintenanceService>();
    services.ConfigureHttpJsonOptions(http => http.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower);
    services.AddMcpServer(server => server.ServerInfo = new() { Name = ServerInfo.Current.Name, Version = ServerInfo.Current.Version })
        .WithHttpTransport(http => http.Stateless = true)
        .WithTools<ShellTools>(JsonDefaults.Compact);

    var app = builder.Build();
    app.UseMiddleware<AccessGuard>();
    app.MapGet(AccessGuard.VersionPath, () => ServerInfo.Current);
    app.MapMcp("/mcp");
    var admin = app.MapGroup("/admin");
    admin.MapGet("/status", (SessionManager sessions, SqliteLogStore logs) => new
    {
        ServerInfo.Current.Version,
        State = sessions.IsPaused ? "paused" : "running",
        Sessions = sessions.Sessions.Count,
        FailedLogBatches = logs.FailedBatches,
        ProcessId = Environment.ProcessId,
        options.Port,
        DataDirectory = data.Root,
    });
    admin.MapPost("/pause", (SessionManager sessions) => new { Paused = sessions.IsPaused = true });
    admin.MapPost("/resume", (SessionManager sessions) => new { Paused = sessions.IsPaused = false });
    admin.MapPost("/stop", (IHostApplicationLifetime lifetime) =>
    {
        lifetime.StopApplication();
        return new { Stopping = true };
    });
    var logger = app.Services.GetRequiredService<ILogger<ShellTools>>();
    app.Lifetime.ApplicationStarted.Register(() => logger.LogInformation("PineShell {Version} is listening on port {Port}", ServerInfo.Current.Version, options.Port));
    app.Lifetime.ApplicationStopped.Register(() => logger.LogInformation("PineShell stopped"));
    await using (app.ConfigureAwait(false))
    {
        // 起動時に開き、保存先の問題をコマンド実行前に見つけます。
        app.Services.GetRequiredService<SqliteLogStore>();
        await app.RunAsync().ConfigureAwait(false);
    }
}
