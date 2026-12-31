using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using PineShell.Core.Configuration;
using PineShell.Infrastructure.Hosting;
using PineShell.Infrastructure.Logs;

namespace PineShell.Integration.Tests;

/// <summary>専用のデータフォルダーで、実際のサーバを起動します。</summary>
public sealed class ServerFixture : IAsyncLifetime
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("pineshell-server-");
    private Process _process = null!;

    public DataDirectory Data { get; private set; } = null!;

    public int Port { get; private set; }

    public string Token => Data.ReadToken()!;

    public async Task InitializeAsync()
    {
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        Data = new DataDirectory(Path.Combine(_folder.FullName, "data"));
        Data.Create();
        await File.WriteAllTextAsync(
            Data.ConfigPath, JsonSerializer.Serialize(new PineShellOptions { Port = Port, WorkerPath = Binaries.Worker }, JsonDefaults.Indented));
        _process = Process.Start(Binaries.Server, [DataDirectory.Argument, Data.Root]);
        using var client = new HttpClient();
        for (var attempt = 0; attempt < 300; attempt++)
        {
            try
            {
                await client.GetStringAsync($"http://127.0.0.1:{Port}/version");
                return;
            }
            catch (HttpRequestException) when (!_process.HasExited)
            {
                await Task.Delay(200);
            }
        }

        throw new TimeoutException("The server did not start.");
    }

    public async Task DisposeAsync()
    {
        await new ServerControl(Data, AppContext.BaseDirectory).StopAsync();
        await _process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
        _process.Dispose();
        _folder.Delete(true);
    }

    public Task<McpClient> ConnectAsync() => McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
    {
        Endpoint = new Uri($"http://127.0.0.1:{Port}/mcp"),
        TransportMode = HttpTransportMode.StreamableHttp,
        AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + Token },
    }));
}

public sealed class ServerTests(ServerFixture fixture) : IClassFixture<ServerFixture>
{
    [Fact]
    public async Task ListTools_ReturnsAllTools()
    {
        await using var client = await fixture.ConnectAsync();

        var tools = await client.ListToolsAsync();

        tools.Select(tool => tool.Name).Should().BeEquivalentTo(
            "get_version", "shell_open", "shell_run", "shell_output", "shell_cancel", "shell_list", "shell_close");
        (await CallAsync(client, "get_version")).GetProperty("name").GetString().Should().Be("PineShell");
    }

    [Fact]
    public async Task Run_FromTwoClientsAtOnce_KeepsStateSeparate()
    {
        await using var clientA = await fixture.ConnectAsync();
        await using var clientB = await fixture.ConnectAsync();
        var a = await OpenAsync(clientA, "A");
        var b = await OpenAsync(clientB, "B");

        await Task.WhenAll(
            RunAsync(clientA, a, "$v = 'A'; $env:SG = 'A'; Set-Location C:\\Windows"),
            RunAsync(clientB, b, "$v = 'B'; $env:SG = 'B'; Set-Location C:\\Users"));
        var results = await Task.WhenAll(
            RunAsync(clientA, a, "Start-Sleep -Milliseconds 300; \"$v $env:SG $PWD\""),
            RunAsync(clientB, b, "\"$v $env:SG $PWD\""));

        results.Select(result => result.GetProperty("output").GetString()).Should().Equal("A A C:\\Windows", "B B C:\\Users");
    }

    [Fact]
    public async Task Run_WhenWaitEnds_KeepsRunningUntilOutputIsRead()
    {
        await using var client = await fixture.ConnectAsync();
        var session = await OpenAsync(client, "wait");

        var first = await CallAsync(client, "shell_run", new()
        {
            ["session_id"] = session, ["command"] = "'first'; Start-Sleep 3; 'second'", ["wait_seconds"] = 1,
        });
        var last = await CallAsync(client, "shell_output", new() { ["session_id"] = session });

        first.GetProperty("state").GetString().Should().Be("running");
        first.GetProperty("output").GetString().Should().Be("first");
        last.GetProperty("state").GetString().Should().Be("completed");
        last.GetProperty("output").GetString().Should().Be("first\nsecond");
    }

    [Fact]
    public async Task Run_WhenTimeoutPasses_ReportsTimeoutAndSessionStaysUsable()
    {
        await using var client = await fixture.ConnectAsync();
        var session = await OpenAsync(client, "timeout");

        var result = await CallAsync(client, "shell_run", new()
        {
            ["session_id"] = session, ["command"] = "$x = 1; Start-Sleep 60", ["timeout_seconds"] = 1,
        });
        var next = await RunAsync(client, session, "$x");

        result.GetProperty("state").GetString().Should().Be("timed_out");
        next.GetProperty("output").GetString().Should().Be("1");
    }

    [Fact]
    public async Task Run_WhenOutputHasSecret_SavesOnlyMask()
    {
        await using var client = await fixture.ConnectAsync();
        var session = await OpenAsync(client, "secret");

        var result = await RunAsync(client, session, "'ghp_' + ('a' * 36); 'ok'");
        await CallAsync(client, "shell_close", new() { ["session_id"] = session });
        await Task.Delay(500);

        result.GetProperty("output").GetString().Should().Contain("ghp_aaa");
        var reader = new SqliteLogReader(fixture.Data.DatabasePath);
        var command = reader.ReadCommands(session, 1, 10).Single();
        reader.ReadOutput(command.Id, 0, 10).Select(line => line.Text).Should().Equal("(redacted)", "ok");
        command.ExitCode.Should().Be(0);
    }

    [Fact]
    public async Task Call_WithUnknownSession_ReturnsToolError()
    {
        await using var client = await fixture.ConnectAsync();

        var result = await client.CallToolAsync("shell_run", new Dictionary<string, object?> { ["session_id"] = "none", ["command"] = "1" });

        result.IsError.Should().BeTrue();
        result.Content.OfType<TextContentBlock>().Single().Text.Should().Contain("session_not_found");
    }

    [Theory]
    [InlineData(null, null, HttpStatusCode.Unauthorized)]
    [InlineData("wrong", null, HttpStatusCode.Unauthorized)]
    [InlineData("valid", "https://example.com", HttpStatusCode.Forbidden)]
    [InlineData("valid", null, HttpStatusCode.OK)]
    public async Task Request_ForTokenAndOrigin_ReturnsExpectedStatus(string? token, string? origin, HttpStatusCode expected)
    {
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{fixture.Port}/admin/status");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token == "valid" ? fixture.Token : token);
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task Request_WithForeignHost_IsForbidden()
    {
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{fixture.Port}/version");
        request.Headers.Host = "example.com";

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Cli_Status_ReportsRunningServer()
    {
        var info = new ProcessStartInfo(Binaries.Cli, ["status", DataDirectory.Argument, fixture.Data.Root]) { RedirectStandardOutput = true };
        using var process = Process.Start(info)!;
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();

        process.ExitCode.Should().Be(0);
        JsonDocument.Parse(output).RootElement.GetProperty("state").GetString().Should().Be("running");
    }

    private static async Task<string> OpenAsync(McpClient client, string name) =>
        (await CallAsync(client, "shell_open", new() { ["client_name"] = name, ["cwd"] = "C:\\" })).GetProperty("session_id").GetString()!;

    private static Task<JsonElement> RunAsync(McpClient client, string session, string command) =>
        CallAsync(client, "shell_run", new() { ["session_id"] = session, ["command"] = command });

    private static async Task<JsonElement> CallAsync(McpClient client, string tool, Dictionary<string, object?>? arguments = null)
    {
        var result = await client.CallToolAsync(tool, arguments);
        result.IsError.Should().NotBe(true, string.Join('\n', result.Content.OfType<TextContentBlock>().Select(block => block.Text)));
        return JsonSerializer.SerializeToElement(result.StructuredContent);
    }
}
