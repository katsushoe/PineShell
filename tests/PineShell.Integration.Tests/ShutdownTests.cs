using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using PineShell.Core.Configuration;
using PineShell.Infrastructure.Hosting;

namespace PineShell.Integration.Tests;

public sealed class ShutdownTests
{
    [Fact]
    public async Task Cli_Shutdown_EndsServerAndTray()
    {
        var fixture = new ServerFixture();
        await fixture.InitializeAsync();
        using var tray = Process.Start(Binaries.Viewer, [AutoStart.TrayArgument, DataDirectory.Argument, fixture.Data.Root]);
        try
        {
            await WaitForTrayAsync(fixture.Data);

            (await RunCliAsync("shutdown", fixture.Data)).ExitCode.Should().Be(0);

            await tray.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            tray.ExitCode.Should().Be(0);
            (await new ServerControl(fixture.Data, AppContext.BaseDirectory).TryGetStatusAsync()).Should().BeNull();
            (await RunCliAsync("shutdown", fixture.Data)).ExitCode.Should().Be(0, "nothing is running any more");
        }
        finally
        {
            if (!tray.HasExited)
            {
                tray.Kill();
            }

            await fixture.DisposeAsync();
        }
    }

    [Fact]
    public async Task Cli_Stop_WhenRunningAndStopped_Succeeds()
    {
        var fixture = new ServerFixture();
        await fixture.InitializeAsync();
        try
        {
            var running = await RunCliAsync("stop", fixture.Data);
            running.ExitCode.Should().Be(0);
            running.Reply["stopping"]!.GetValue<bool>().Should().BeTrue();

            var control = new ServerControl(fixture.Data, AppContext.BaseDirectory);
            for (var attempt = 0; attempt < 150 && await control.TryGetStatusAsync() is not null; attempt++)
            {
                await Task.Delay(200);
            }

            var stopped = await RunCliAsync("stop", fixture.Data);
            stopped.ExitCode.Should().Be(0);
            stopped.Reply["state"]!.GetValue<string>().Should().Be("stopped");
            (await RunCliAsync("pause", fixture.Data)).Reply["error"]!.GetValue<string>().Should().Be("server_unavailable");
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    [Fact]
    public async Task Cli_Stop_WithOtherToken_FailsAndServerKeepsRunning()
    {
        var fixture = new ServerFixture();
        await fixture.InitializeAsync();
        var folder = Directory.CreateTempSubdirectory("pineshell-stop-");
        try
        {
            var other = new DataDirectory(folder.FullName);
            other.Create();
            other.LoadToken();
            await File.WriteAllTextAsync(
                other.ConfigPath, JsonSerializer.Serialize(new PineShellOptions { Port = fixture.Port }, JsonDefaults.Indented));

            var refused = await RunCliAsync("stop", other);

            refused.ExitCode.Should().Be(1);
            refused.Reply["error"]!.GetValue<string>().Should().Be("server_unavailable");
            (await new ServerControl(fixture.Data, AppContext.BaseDirectory).TryGetStatusAsync()).Should().NotBeNull();
        }
        finally
        {
            folder.Delete(true);
            await fixture.DisposeAsync();
        }
    }

    [Fact]
    public async Task RunAsync_WhileWorkerIsLoaded_WaitsUntilReleased()
    {
        var folder = Directory.CreateTempSubdirectory("pineshell-shutdown-");
        try
        {
            var worker = Path.Combine(folder.CreateSubdirectory("worker").FullName, "PineShell.Worker.dll");
            var loaded = new FileStream(worker, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);
            var shutdown = new ProductShutdown(new DataDirectory(Path.Combine(folder.FullName, "data")), folder.FullName).RunAsync();

            await Task.Delay(1000);
            shutdown.IsCompleted.Should().BeFalse();

            await loaded.DisposeAsync();
            (await shutdown.WaitAsync(TimeSpan.FromSeconds(10))).Should().BeTrue();
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private static async Task WaitForTrayAsync(DataDirectory data)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            if (EventWaitHandle.TryOpenExisting(TraySignals.Exit(data), out var signal))
            {
                signal.Dispose();
                return;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException("The tray did not start.");
    }

    private static async Task<(int ExitCode, JsonNode Reply)> RunCliAsync(string command, DataDirectory data)
    {
        using var process = Process.Start(new ProcessStartInfo(Binaries.Cli, [command, DataDirectory.Argument, data.Root])
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
        return (process.ExitCode, JsonNode.Parse(await output + await error)!);
    }
}
