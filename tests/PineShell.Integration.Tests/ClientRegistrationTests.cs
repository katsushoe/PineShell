using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PineShell.Infrastructure.Clients;
using PineShell.Infrastructure.Hosting;

namespace PineShell.Integration.Tests;

public sealed class ClientRegistrationTests : IDisposable
{
    private const string Token = "token-value";
    private const string ClaudeText = "{\n  \"numStartups\": 3,\n  \"mcpServers\": {\n    \"other\": { \"command\": \"日本語\" }\n  },\n  \"last\": 1.50\n}\n";
    private const string CodexText = "# comment\nmodel = \"m\"\n\n[mcp_servers.other]\nurl = \"http://x\"   # keep\n";

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("pineshell-client-");
    private readonly FakeEnvironment _environment = new();
    private readonly ClientRegistration _registration;

    public ClientRegistrationTests() => _registration = new ClientRegistration(_environment, _folder.FullName);

    private string ClaudePath => Path.Combine(_folder.FullName, ".claude.json");

    private string CodexPath => Path.Combine(_folder.FullName, ".codex", "config.toml");

    public void Dispose() => _folder.Delete(true);

    [Theory]
    [InlineData("claude", ClaudeText)]
    [InlineData("codex", CodexText)]
    public void ConfigureThenUnconfigure_WithOtherSettings_RestoresOriginal(string client, string text)
    {
        foreach (var original in new[] { text, text.ReplaceLineEndings("\r\n") })
        {
            var path = Prepare(client, original);

            _registration.Configure(client, 45490, Token).Changed.Should().BeTrue();
            var configured = File.ReadAllText(path);
            configured.Should().Contain("http://127.0.0.1:45490/mcp").And.Contain("PINESHELL_TOKEN").And.NotContain(Token);
            configured.Replace("\r\n", string.Empty).Contains('\n').Should().Be(!original.Contains('\r'));
            _environment.Values.Should().Contain(ClientRegistration.TokenVariable, Token);

            _registration.Unconfigure(client).Changed.Should().BeTrue();
            File.ReadAllText(path).Should().Be(original);
            _environment.Values.Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData("claude", ClaudeText)]
    [InlineData("codex", CodexText)]
    public void ConfigureAndUnconfigure_WhenRepeated_ChangeNothing(string client, string text)
    {
        var path = Prepare(client, text);
        _registration.Configure(client, 45490, Token);
        var configured = File.ReadAllBytes(path);

        var again = _registration.Configure(client, 45490, Token);
        again.Changed.Should().BeFalse();
        again.RestartRequired.Should().BeFalse();
        File.ReadAllBytes(path).Should().Equal(configured);

        _registration.Unconfigure(client);
        _registration.Unconfigure(client).Changed.Should().BeFalse();
        Directory.GetFiles(Path.GetDirectoryName(path)!).Should().Equal(path);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"mcpServers\":{}}")]
    [InlineData("{\"a\":[1,{\"mcpServers\":0}],\"mcpServers\":{\"x\":{\"pineshell\":1}}}")]
    public void Claude_WithVariousShapes_AddsAndRemovesEntry(string text)
    {
        var configured = ClaudeSettings.Configure(text, "http://127.0.0.1:1/mcp");
        var entry = JsonNode.Parse(configured)!["mcpServers"]!["pineshell"]!;
        entry["type"]!.GetValue<string>().Should().Be("http");
        entry["headers"]!["Authorization"]!.GetValue<string>().Should().Be("Bearer ${PINESHELL_TOKEN}");

        var removed = ClaudeSettings.Unconfigure(configured);
        ClaudeSettings.Contains(removed).Should().BeFalse();
        JsonNode.Parse(removed)!["a"]?.ToJsonString().Should().Be("[1,{\"mcpServers\":0}]");
    }

    [Theory]
    [InlineData("{\"mcpServers\":{\"pineshell\":{},\"b\":1}}", "{\"mcpServers\":{\"b\":1}}")]
    [InlineData("{\"mcpServers\":{\"a\":1, \"pineshell\":{}}}", "{\"mcpServers\":{\"a\":1}}")]
    [InlineData("{\"mcpServers\":{ \"pineshell\":{} }}", "{\"mcpServers\":{}}")]
    public void Claude_Unconfigure_RemovesOneSeparator(string text, string expected) =>
        ClaudeSettings.Unconfigure(text).Should().Be(expected);

    [Fact]
    public void Claude_Configure_WhenEntryExists_KeepsAddedItems()
    {
        var text = "{\"mcpServers\":{\"pineshell\":{\"url\":\"old\",\"timeout\":5,\"headers\":{\"X\":\"1\"}}}}";
        var entry = JsonNode.Parse(ClaudeSettings.Configure(text, "new"))!["mcpServers"]!["pineshell"]!;
        entry["url"]!.GetValue<string>().Should().Be("new");
        entry["timeout"]!.GetValue<int>().Should().Be(5);
        entry["headers"]!["X"]!.GetValue<string>().Should().Be("1");
    }

    [Fact]
    public void Codex_Configure_WhenEntryExists_UpdatesOnlyOwnValues()
    {
        const string text = "[mcp_servers.\"pineshell\"] # mine\nurl = \"old\" # note\nenabled = true\n\n[mcp_servers.pineshell.tools.shell_run]\napproval_mode = \"approve\"\n\n[tail]\na = 1\n";

        CodexSettings.Configure(text, "new").Should().Be(
            "[mcp_servers.\"pineshell\"] # mine\nbearer_token_env_var = \"PINESHELL_TOKEN\"\ntool_timeout_sec = 660\nurl = \"new\" # note\nenabled = true\n\n[mcp_servers.pineshell.tools.shell_run]\napproval_mode = \"approve\"\n\n[tail]\na = 1\n");
        CodexSettings.Unconfigure(text).Should().Be("\n[tail]\na = 1\n");
    }

    [Fact]
    public void Codex_WithHeaderInsideString_LeavesString()
    {
        const string text = "note = \"\"\"\n[mcp_servers.pineshell]\nurl = 1\n\"\"\"\n";
        CodexSettings.Contains(text).Should().BeFalse();
        CodexSettings.Unconfigure(text).Should().Be(text);
        CodexSettings.Unconfigure(CodexSettings.Configure(text, "u")).Should().Be(text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a = 1")]
    [InlineData("[mcp_servers]\n")]
    public void Codex_WithVariousShapes_AddsAndRemovesEntry(string text)
    {
        var configured = CodexSettings.Configure(text, "u");
        CodexSettings.Contains(configured).Should().BeTrue();
        CodexSettings.Unconfigure(configured).TrimEnd().Should().Be(text.TrimEnd());
    }

    [Theory]
    [InlineData("claude", "{ broken", "invalid_client_config")]
    [InlineData("claude", "[]", "invalid_client_config")]
    [InlineData("claude", "{\"mcpServers\":[]}", "invalid_client_config")]
    [InlineData("claude", "{\"mcpServers\":{},\"mcpServers\":{}}", "invalid_client_config")]
    [InlineData("codex", "a = ", "invalid_client_config")]
    [InlineData("codex", "mcp_servers = { pineshell = { url = \"x\" } }", "unsupported_client_config")]
    [InlineData("codex", "[mcp_servers]\npineshell.url = \"x\"\n", "unsupported_client_config")]
    public void Configure_WhenSettingsCannotBeEdited_ChangesNothing(string client, string text, string code)
    {
        var path = Prepare(client, text);
        _environment.Values[ClientRegistration.TokenVariable] = "previous";

        _registration.Invoking(target => target.Configure(client, 45490, Token))
            .Should().Throw<ClientConfigException>().Which.Code.Should().Be(code);

        File.ReadAllText(path).Should().Be(text);
        _environment.Values.Should().Contain(ClientRegistration.TokenVariable, "previous");
        Directory.GetFiles(Path.GetDirectoryName(path)!).Should().Equal(path);
    }

    [Fact]
    public void Configure_WhenSettingsAreNotUtf8_ChangesNothing()
    {
        Prepare("claude", "{}");
        byte[] bytes = [(byte)'{', (byte)'"', 0x82, 0xA0, (byte)'"', (byte)':', (byte)'1', (byte)'}'];
        File.WriteAllBytes(ClaudePath, bytes);

        _registration.Invoking(target => target.Configure("claude", 45490, Token)).Should().Throw<ClientConfigException>();
        File.ReadAllBytes(ClaudePath).Should().Equal(bytes);
    }

    [Fact]
    public void Configure_WithByteOrderMark_KeepsIt()
    {
        Prepare("codex", CodexText);
        File.WriteAllText(CodexPath, CodexText, new UTF8Encoding(true));

        _registration.Configure("codex", 45490, Token);

        File.ReadAllBytes(CodexPath).Take(4).Should().Equal(0xEF, 0xBB, 0xBF, (byte)'#');
    }

    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    public void Client_WhenNotInstalled_IsNotCreated(string client)
    {
        _registration.Invoking(target => target.Configure(client, 45490, Token))
            .Should().Throw<ClientConfigException>().Which.Code.Should().Be("client_not_found");
        _registration.Unconfigure(client).Changed.Should().BeFalse();
        _folder.GetFileSystemInfos().Should().BeEmpty();
        _environment.Values.Should().BeEmpty();
    }

    [Fact]
    public void Unconfigure_WhileOtherClientIsConfigured_KeepsToken()
    {
        Prepare("claude", ClaudeText);
        Prepare("codex", CodexText);
        _registration.Configure("claude", 45490, Token);
        _registration.Configure("codex", 45490, Token);

        _registration.Unconfigure("claude");
        _environment.Values.Should().ContainKey(ClientRegistration.TokenVariable);
        _registration.Unconfigure("codex");
        _environment.Values.Should().BeEmpty();
    }

    [Theory]
    [InlineData("claude", ClaudeText, "{")]
    [InlineData("codex", CodexText, "[")]
    public void IsConfigured_ForEachState_ReflectsSettings(string client, string text, string invalid)
    {
        _registration.IsConfigured(client).Should().BeFalse();
        var path = Prepare(client, text);
        _registration.IsConfigured(client).Should().BeFalse();

        _registration.Configure(client, 45490, Token);
        _registration.IsConfigured(client).Should().BeTrue();

        File.WriteAllText(path, invalid);
        _registration.Invoking(target => target.IsConfigured(client)).Should().Throw<ClientConfigException>();
    }

    [Fact]
    public void Configure_WithCustomFolders_UsesThem()
    {
        var claude = _folder.CreateSubdirectory("c").FullName;
        var codex = _folder.CreateSubdirectory("x").FullName;
        var registration = new ClientRegistration(_environment, _folder.FullName, claude, codex);

        registration.Configure("claude", 45490, Token).ConfigPath.Should().Be(Path.Combine(claude, ".claude.json"));
        registration.Configure("codex", 45490, Token).ConfigPath.Should().Be(Path.Combine(codex, "config.toml"));
    }

    [Theory]
    [InlineData("configure")]
    [InlineData("configure", "unknown")]
    [InlineData("unconfigure", "claude", "extra")]
    [InlineData("status", "claude")]
    public async Task Cli_WithInvalidArguments_ReturnsUsageError(params string[] args)
    {
        var info = new ProcessStartInfo(Binaries.Cli, args) { RedirectStandardError = true };
        info.Environment[DataDirectory.EnvironmentVariable] = Path.Combine(_folder.FullName, "data");
        using var process = Process.Start(info)!;
        var error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        process.ExitCode.Should().Be(2);
        JsonDocument.Parse(error).RootElement.GetProperty("error").GetString().Should().Be("invalid_usage");
        _folder.GetFileSystemInfos().Should().BeEmpty();
    }

    private string Prepare(string client, string text)
    {
        var path = client == "claude" ? ClaudePath : CodexPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    internal sealed class FakeEnvironment : IUserEnvironment
    {
        public Dictionary<string, string> Values { get; } = [];

        public string? Get(string name) => Values.GetValueOrDefault(name);

        public void Set(string name, string? value)
        {
            if (value is null)
            {
                Values.Remove(name);
            }
            else
            {
                Values[name] = value;
            }
        }
    }
}
