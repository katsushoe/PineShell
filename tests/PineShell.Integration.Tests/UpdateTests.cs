using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using PineShell.Infrastructure.Hosting;
using PineShell.Infrastructure.Updates;

namespace PineShell.Integration.Tests;

public sealed class UpdateTests : IClassFixture<ServerFixture>, IDisposable
{
    private const string Name = "PineShell-1.2.3.4-win-x64.msi";
    private static readonly Version Current = new(1, 2, 3, 3);
    private static readonly byte[] Package = Encoding.UTF8.GetBytes("installer");

    private readonly string _productKey = $@"Software\PineShell.Tests.{Guid.NewGuid():N}";
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("pineshell-update-");
    private readonly ServerFixture _fixture;
    private readonly DataDirectory _data;
    private readonly FakeGitHub _gitHub = new();
    private readonly FakeTime _time = new();
    private readonly List<ProcessStartInfo> _started = [];

    public UpdateTests(ServerFixture fixture)
    {
        _fixture = fixture;
        _data = new DataDirectory(Path.Combine(_folder.FullName, "data"));
        Directory.CreateDirectory(_data.Root);
        using var key = Registry.CurrentUser.CreateSubKey(_productKey);
        key.SetValue("InstallDirectory", _folder.FullName + @"\");
    }

    private string Bin => Path.Combine(_folder.FullName, "bin");

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_productKey, throwOnMissingSubKey: false);
        _folder.Delete(true);
        Directory.CreateDirectory(_fixture.Data.UpdateDirectory).Delete(true);
        _fixture.Data.SaveAutoUpdate(true);
    }

    [Theory]
    [InlineData("v1.2.3.4", true)]
    [InlineData("v1.2.3.3", false)]
    [InlineData("v1.2.2.9", false)]
    [InlineData("latest", false)]
    public async Task Find_ReturnsOnlyNewerVersion(string tag, bool expected)
    {
        _gitHub.Release["tag_name"] = tag;

        (await Source().FindAsync() is not null).Should().Be(expected);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("prerelease")]
    public async Task Find_WhenNotOfficial_ReturnsNull(string property)
    {
        _gitHub.Release[property] = true;

        (await Source().FindAsync()).Should().BeNull();
    }

    [Fact]
    public async Task Find_WhenNothingIsPublished_ReturnsNull()
    {
        _gitHub.Status = HttpStatusCode.NotFound;

        (await Source().FindAsync()).Should().BeNull();
    }

    [Theory]
    [InlineData("name", "other.msi")]
    [InlineData("browser_download_url", "https://example.com/PineShell-1.2.3.4-win-x64.msi")]
    [InlineData("digest", null)]
    [InlineData("size", 0)]
    public async Task Find_WhenInstallerIsNotAcceptable_Throws(string property, object? value)
    {
        _gitHub.Asset[property] = value is null ? null : JsonValue.Create(value);

        await FluentActions.Awaiting(() => Source().FindAsync()).Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task Download_KeepsCurrentInstallerAndReusesVerifiedFile()
    {
        Directory.CreateDirectory(_data.UpdateDirectory);
        string[] old = ["PineShell-1.2.3.3-win-x64.msi", "PineShell-1.0.0.0-win-x64.msi", "PineShell-1.1.0.0-win-x64.msi.partial"];
        foreach (var name in old)
        {
            await File.WriteAllTextAsync(Path.Combine(_data.UpdateDirectory, name), "old");
        }

        var source = Source();
        var package = (await source.FindAsync())!;
        var path = await source.DownloadAsync(package);
        await source.DownloadAsync(package);

        (await File.ReadAllBytesAsync(path)).Should().Equal(Package);
        _gitHub.Downloads.Should().Be(1);
        Directory.GetFiles(_data.UpdateDirectory).Select(Path.GetFileName).Should().BeEquivalentTo(old[0], Name);
    }

    [Fact]
    public async Task Download_WhenPublishedWithThreeNumbers_UsesFourAndKeepsCurrentInstaller()
    {
        const string name = "PineShell-1.2.4-win-x64.msi";
        const string installed = "PineShell-1.2.3-win-x64.msi";
        _gitHub.Release["tag_name"] = "v1.2.4";
        _gitHub.Asset["name"] = name;
        _gitHub.Asset["browser_download_url"] = $"https://github.com/katsushoe/PineShell/releases/download/v1.2.4/{name}";
        Directory.CreateDirectory(_data.UpdateDirectory);
        await File.WriteAllTextAsync(Path.Combine(_data.UpdateDirectory, installed), "old");

        var source = Source();
        var package = (await source.FindAsync())!;
        await source.DownloadAsync(package);

        package.Version.Should().Be(new Version(1, 2, 4, 0));
        Directory.GetFiles(_data.UpdateDirectory).Select(Path.GetFileName).Should().BeEquivalentTo(installed, name);
    }

    [Theory]
    [InlineData("tampered!")]
    [InlineData("too long installer")]
    [InlineData("short")]
    public async Task Download_WhenContentDiffers_ThrowsAndKeepsNoInstaller(string content)
    {
        var source = Source();
        var package = (await source.FindAsync())!;
        _gitHub.Content = Encoding.UTF8.GetBytes(content);

        await FluentActions.Awaiting(() => source.DownloadAsync(package)).Should().ThrowAsync<InvalidDataException>();

        Directory.GetFiles(_data.UpdateDirectory, "*.msi").Should().BeEmpty();
    }

    [Fact]
    public void IsInstalled_OnlyInInstalledFolder()
    {
        new UpdateInstaller(_data, Bin + @"\", _productKey).IsInstalled.Should().BeTrue();
        new UpdateInstaller(_data, _folder.FullName, _productKey).IsInstalled.Should().BeFalse();
        new UpdateInstaller(_data, Bin, _productKey + ".missing").IsInstalled.Should().BeFalse();
    }

    [Fact]
    public async Task Schedule_WhenServerIsStopped_InstallsWithoutStartingServer()
    {
        using var updater = Updater(_data);

        await updater.RunScheduledAsync();
        await updater.RunScheduledAsync();

        var info = _started.Should().ContainSingle().Subject;
        info.Environment["PINESHELL_UPDATE_MSI"].Should().Be(Path.Combine(_data.UpdateDirectory, Name));
        info.Arguments.Should().Contain("msiexec.exe /i").And.Contain("--updated 1.2.3.4").And.NotContain("\" start --data-dir");
    }

    [Fact]
    public async Task Schedule_WhenAlreadyAttempted_DoesNotRepeat()
    {
        using (var first = Updater(_data))
        {
            await first.RunScheduledAsync();
        }

        using var second = Updater(_data);
        await second.RunScheduledAsync();
        _started.Should().ContainSingle();

        // 利用者が求めた場合は、もう一度試します。
        await second.InstallAsync((await second.FindAsync())!);
        _started.Should().HaveCount(2);
    }

    [Fact]
    public async Task Schedule_WhenDisabledOrNotInstalled_DoesNotConnect()
    {
        using (var notInstalled = Updater(_data, _folder.FullName))
        {
            await notInstalled.RunScheduledAsync();
        }

        using var updater = Updater(_data);
        updater.IsEnabled = false;
        await updater.RunScheduledAsync();
        _gitHub.Requests.Should().Be(0);

        updater.IsEnabled = true;
        await updater.RunScheduledAsync();
        _started.Should().ContainSingle();
    }

    [Fact]
    public async Task Schedule_ChecksDailyAndRetriesFailureAfterOneHour()
    {
        using var updater = Updater(_data);
        _gitHub.Status = HttpStatusCode.InternalServerError;
        await FluentActions.Awaiting(updater.RunScheduledAsync).Should().ThrowAsync<HttpRequestException>();
        await updater.RunScheduledAsync();
        _gitHub.Requests.Should().Be(1);

        _gitHub.Status = HttpStatusCode.NotFound;
        _time.Now += TimeSpan.FromHours(1);
        await updater.RunScheduledAsync();
        _time.Now += TimeSpan.FromHours(23);
        await updater.RunScheduledAsync();
        _gitHub.Requests.Should().Be(2);

        _time.Now += TimeSpan.FromHours(1);
        await updater.RunScheduledAsync();
        _gitHub.Requests.Should().Be(3);
    }

    [Fact]
    public async Task Schedule_WhileSessionIsOpen_WaitsUntilClosed()
    {
        var control = new ServerControl(_fixture.Data, Bin);
        using var updater = Updater(_fixture.Data);
        await using (var client = await _fixture.ConnectAsync())
        {
            var opened = await client.CallToolAsync("shell_open", new Dictionary<string, object?> { ["cwd"] = _folder.FullName, ["client_name"] = "update" });
            var id = JsonSerializer.SerializeToElement(opened.StructuredContent).GetProperty("session_id").GetString();

            await updater.RunScheduledAsync();
            _started.Should().BeEmpty();
            (await control.TryGetStatusAsync())!["state"]!.GetValue<string>().Should().Be("running");

            await client.CallToolAsync("shell_close", new Dictionary<string, object?> { ["session_id"] = id });
        }

        await updater.RunScheduledAsync();

        _started.Should().ContainSingle().Which.Arguments.Should().Contain("\" start --data-dir").And.Contain("\" resume --data-dir");
        (await control.TryGetStatusAsync())!["state"]!.GetValue<string>().Should().Be("paused", "no session may start during the update");
        await control.PostAsync("resume");
    }

    [Fact]
    public async Task Schedule_WhenInstallerCannotStart_ResumesServer()
    {
        var control = new ServerControl(_fixture.Data, Bin);
        using var updater = Updater(_fixture.Data, start: _ => throw new InvalidOperationException());

        await FluentActions.Awaiting(updater.RunScheduledAsync).Should().ThrowAsync<InvalidOperationException>();

        (await control.TryGetStatusAsync())!["state"]!.GetValue<string>().Should().Be("running");
    }

    [Fact]
    public void SaveAutoUpdate_KeepsOtherSettings()
    {
        File.WriteAllText(_data.ConfigPath, """{ "port": 50000, "delete_roots": ["D:\\作業"], "future": 1 }""");

        _data.SaveAutoUpdate(false);

        var options = _data.ReadOptions();
        options.AutoUpdate.Should().BeFalse();
        options.Port.Should().Be(50000);
        options.DeleteRoots.Should().Equal(@"D:\作業");
        File.ReadAllText(_data.ConfigPath).Should().Contain("\"future\": 1");

        File.WriteAllText(_data.ConfigPath, "{ broken");
        FluentActions.Invoking(() => _data.SaveAutoUpdate(true)).Should().Throw<InvalidDataException>();
        File.ReadAllText(_data.ConfigPath).Should().Be("{ broken");
    }

    private ReleaseSource Source(DataDirectory? data = null) => new(data ?? _data, Current, _gitHub);

    private AutoUpdater Updater(DataDirectory data, string? directory = null, Action<ProcessStartInfo>? start = null) => new(
        data, new ServerControl(data, directory ?? Bin), Source(data), new UpdateInstaller(data, directory ?? Bin, _productKey, start ?? _started.Add), _time);

    private sealed class FakeTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeGitHub : HttpMessageHandler
    {
        public JsonObject Release { get; } = new()
        {
            ["tag_name"] = "v1.2.3.4",
            ["draft"] = false,
            ["prerelease"] = false,
            ["assets"] = new JsonArray(new JsonObject
            {
                ["name"] = Name,
                ["browser_download_url"] = $"https://github.com/katsushoe/PineShell/releases/download/v1.2.3.4/{Name}",
                ["size"] = Package.Length,
                ["digest"] = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Package)),
            }),
        };

        public JsonNode Asset => Release["assets"]![0]!;

        public byte[] Content { get; set; } = Package;

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public int Requests { get; private set; }

        public int Downloads { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            var isDownload = request.RequestUri!.Host == "github.com";
            Downloads += isDownload ? 1 : 0;
            return Task.FromResult(new HttpResponseMessage(Status)
            {
                Content = isDownload ? new ByteArrayContent(Content) : new StringContent(Release.ToJsonString()),
            });
        }
    }
}
