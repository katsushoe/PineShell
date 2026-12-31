using System.Text.Json;
using System.Text.Json.Nodes;
using PineShell.Core.Configuration;
using PineShell.Infrastructure.Clients;
using PineShell.Infrastructure.Hosting;

const int Success = 0;
const int Failed = 1;
const int InvalidUsage = 2;
const string Help = """
    Usage: pineshell <command> [<AI>] [--data-dir <folder>]

      start             Start the server without a window.
      stop              End all sessions and stop the server.
      pause             Refuse new sessions and commands. Running commands and sessions are kept.
      resume            Accept sessions and commands again.
      status            Show whether the server is running.
      shutdown          Stop the server, close the tray icon and wait until both have ended.
      register          Start the server and the tray icon when you sign in to Windows.
      unregister        Remove the automatic start.
      configure <AI>    Add PineShell to the settings of an AI client (claude or codex).
      unconfigure <AI>  Remove PineShell from the settings of an AI client.
      version           Show the version.
      help              Show this help.

    Results are printed as JSON. Exit codes: 0 success, 1 failure, 2 invalid usage.
    """;

AppDomain.CurrentDomain.UnhandledException += (_, e) =>
{
    WriteError("unexpected_error", (e.ExceptionObject as Exception)?.Message ?? "Unknown error");
    Environment.Exit(Failed);
};
TaskScheduler.UnobservedTaskException += (_, e) =>
{
    WriteError("unexpected_error", e.Exception.Message);
    e.SetObserved();
};

try
{
    return await RunAsync(args).ConfigureAwait(false);
}
catch (ClientConfigException exception)
{
    WriteError(exception.Code, exception.Message);
    return Failed;
}
catch (Exception exception)
{
    WriteError(exception is HttpRequestException ? "server_unavailable" : "failed", exception.Message);
    return Failed;
}

static async Task<int> RunAsync(string[] args)
{
    var command = args.FirstOrDefault() ?? "help";
    if (command is "help" or "--help" or "-h")
    {
        Console.WriteLine(Help);
        return Success;
    }

    var length = command is "configure" or "unconfigure" ? 2 : 1;
    if (args.Length != length && !(args.Length == length + 2 && args[length] == DataDirectory.Argument))
    {
        WriteError("invalid_usage", "Run 'pineshell help'.");
        return InvalidUsage;
    }

    var data = DataDirectory.Resolve(args);
    var control = new ServerControl(data, AppContext.BaseDirectory);
    var autoStart = new AutoStart(AppContext.BaseDirectory, data.Root);
    switch (command)
    {
        case "version":
            Write(new { Name = "PineShell", Version = typeof(ServerControl).Assembly.GetName().Version?.ToString() });
            return Success;
        case "register":
            autoStart.Register();
            Write(new { Registered = true });
            return Success;
        case "unregister":
            autoStart.Unregister();
            Write(new { Registered = false });
            return Success;
        case "configure" or "unconfigure" when !ClientRegistration.ClientNames.Contains(args[1]):
            WriteError("invalid_usage", $"Unknown AI client: {args[1]}. Use one of: {string.Join(", ", ClientRegistration.ClientNames)}.");
            return InvalidUsage;
        case "configure":
            data.Create();
            Write(Clients().Configure(args[1], data.LoadOptions().Port, data.LoadToken()));
            return Success;
        case "unconfigure":
            Write(Clients().Unconfigure(args[1]));
            return Success;
        case "start":
            return await StartAsync(control, data).ConfigureAwait(false);
        case "status":
            return await StatusAsync(control, autoStart).ConfigureAwait(false);
        case "shutdown" when await new ProductShutdown(data, AppContext.BaseDirectory).RunAsync().ConfigureAwait(false):
            Write(new { State = "stopped" });
            return Success;
        case "shutdown":
            WriteError("shutdown_timeout", "The server or the tray icon did not end in time.");
            return Failed;
        case "stop" when await control.TryGetStatusAsync().ConfigureAwait(false) is null:
            Write(new { State = "stopped" });
            return Success;
        case "stop" or "pause" or "resume":
            Write(await control.PostAsync(command).ConfigureAwait(false));
            return Success;
        default:
            WriteError("invalid_usage", $"Unknown command: {command}. Run 'pineshell help'.");
            return InvalidUsage;
    }
}

static ClientRegistration Clients() => new(
    new UserEnvironment(),
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR"),
    Environment.GetEnvironmentVariable("CODEX_HOME"));

static async Task<int> StartAsync(ServerControl control, DataDirectory data)
{
    if (await control.StartAsync().ConfigureAwait(false) is { } status)
    {
        Write(status);
        return Success;
    }

    WriteError("start_failed", $"The server did not start. See the log in {data.LogDirectory}.");
    return Failed;
}

static async Task<int> StatusAsync(ServerControl control, AutoStart autoStart)
{
    var status = await control.TryGetStatusAsync().ConfigureAwait(false) ?? new JsonObject { ["state"] = "stopped" };
    status["registered"] = autoStart.IsRegistered;
    Write(status);
    return Success;
}

static void Write(object? value) => Console.WriteLine(JsonSerializer.Serialize(value, JsonDefaults.Indented));

static void WriteError(string code, string message) =>
    Console.Error.WriteLine(JsonSerializer.Serialize(new { Error = code, Message = message }, JsonDefaults.Indented));
