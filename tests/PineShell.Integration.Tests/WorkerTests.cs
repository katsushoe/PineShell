using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PineShell.Core.Protocol;
using PineShell.Core.Sessions;
using PineShell.Infrastructure.Workers;

namespace PineShell.Integration.Tests;

/// <summary>ワーカーを1つ起動し、順番に使い回します。</summary>
public sealed class WorkerFixture : IAsyncLifetime
{
    public DirectoryInfo Folder { get; } = Directory.CreateTempSubdirectory("pineshell-worker-");

    public string Allowed => Path.Combine(Folder.FullName, "allowed");

    public WorkerProcess Worker { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Allowed);
        Worker = await WorkerProcess.StartAsync(Binaries.PowerShell, Binaries.Worker, NullLogger.Instance, CancellationToken.None);
        await Worker.InitializeAsync(Folder.FullName, [Allowed], CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        await Worker.DisposeAsync();
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                Folder.Delete(true);
                return;
            }
            catch (IOException)
            {
                await Task.Delay(100);
            }
        }
    }

    public async Task<(WorkerResult Result, List<OutputLine> Lines)> RunAsync(string command)
    {
        var lines = new List<OutputLine>();
        var result = await Worker.RunAsync(Guid.NewGuid().ToString("N"), command, lines.AddRange);
        return (result, lines);
    }
}

/// <summary>ログの文面を集めます。</summary>
internal sealed class ListLogger : ILogger
{
    public ConcurrentQueue<string> Messages { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Messages.Enqueue(formatter(state, exception));
}

public sealed class WorkerTests(WorkerFixture fixture) : IClassFixture<WorkerFixture>
{
    [Fact]
    public async Task StartAsync_WhenWorkersAreIdle_DoesNotOccupyThreadPool()
    {
        // 以前は、待機中のワーカー1つがスレッドプールを2本ふさぎ、サーバ全体の応答が止まりました。
        await using var second = await WorkerProcess.StartAsync(
            Binaries.PowerShell, Binaries.Worker, NullLogger.Instance, CancellationToken.None);
        fixture.Worker.IsAlive.Should().BeTrue();

        var fewest = int.MaxValue;
        for (var attempt = 0; attempt < 100 && fewest >= 4; attempt++)
        {
            await Task.Delay(50);
            ThreadPool.GetMaxThreads(out var max, out _);
            ThreadPool.GetAvailableThreads(out var available, out _);
            fewest = Math.Min(fewest, max - available);
        }

        fewest.Should().BeLessThan(4, "two idle workers must not hold two pool threads each");
    }

    [Fact]
    public async Task StartAsync_WhenWorkerWritesToRawStreams_LogsEveryLine()
    {
        var logger = new ListLogger();
        await using (var worker = await WorkerProcess.StartAsync(Binaries.PowerShell, Binaries.Worker, logger, CancellationToken.None))
        {
            await worker.InitializeAsync(fixture.Folder.FullName, [], CancellationToken.None);
            await worker.RunAsync("raw", """
                foreach ($stream in [Console]::OpenStandardOutput(), [Console]::OpenStandardError()) {
                    $stream.Write([Text.Encoding]::ASCII.GetBytes("raw $($stream.GetHashCode())`nsecond`n")); $stream.Flush()
                }
                """, _ => { });
            for (var attempt = 0; attempt < 100 && logger.Messages.Count < 4; attempt++)
            {
                await Task.Delay(50);
            }
        }

        logger.Messages.Should().HaveCount(4).And.OnlyContain(message => message.StartsWith("Worker diagnostic: "));
    }

    [Theory]
    [InlineData("'a'; Write-Host 'b'; 3", 0, "out:a|out:b|out:3")]
    [InlineData("[Console]::WriteLine('console')", 0, "out:console")]
    [InlineData("Write-Host -NoNewline 'x'; Write-Host 'y'", 0, "out:xy")]
    [InlineData("Write-Warning 'careful'", 0, "warn:WARNING: careful")]
    [InlineData("1; exit 5", 5, "out:1")]
    [InlineData("cmd /c 'echo out& echo err 1>&2& exit 7'", 7, "out:out|err:err")]
    [InlineData("cmd /c 'exit 7'; 'later'", 0, "out:later")]
    [InlineData("'日本語 😀'", 0, "out:日本語 😀")]
    [InlineData("cmd /c 'echo 日本語'", 0, "out:日本語")]
    [InlineData("# only a comment", 0, "")]
    [InlineData("$input | ForEach-Object { 'never' }; 'end'", 0, "out:end")]
    [InlineData("findstr x", 1, "")]
    public async Task RunAsync_ForCommand_ReturnsOutputAndExitCode(string command, int exitCode, string expected)
    {
        var (result, lines) = await fixture.RunAsync(command);

        string.Join('|', lines.Select(line => $"{line.Stream}:{line.Text.TrimEnd()}")).Should().Be(expected);
        result.ExitCode.Should().Be(exitCode);
    }

    [Theory]
    [InlineData("Get-Item missing-file")]
    [InlineData("'before'; throw 'broken'")]
    [InlineData("if (")]
    [InlineData("no-such-command-xyz")]
    [InlineData("Read-Host 'name'")]
    public async Task RunAsync_WhenCommandFails_WritesErrorAndReturnsOne(string command)
    {
        var (result, lines) = await fixture.RunAsync(command);

        result.ExitCode.Should().Be(1);
        lines.Should().Contain(line => line.Stream == OutputStreams.Error && line.Text.Length > 0);
    }

    [Fact]
    public async Task RunAsync_WhenCmdletFailsAfterProgram_DoesNotReuseExitCode()
    {
        (await fixture.RunAsync("cmd /c 'exit 7'")).Result.ExitCode.Should().Be(7);
        (await fixture.RunAsync("$LASTEXITCODE")).Lines.Single().Text.Should().Be("7");

        (await fixture.RunAsync("Get-Item missing-file")).Result.ExitCode.Should().Be(1);
    }

    [Fact]
    public async Task RunAsync_BetweenCommands_KeepsState()
    {
        await fixture.RunAsync("$kept = 41; $env:SG_TEST = 'e'; function Get-Kept { $kept + 1 }; New-Item -ItemType Directory sub | Out-Null; Set-Location sub");

        var (result, lines) = await fixture.RunAsync("Get-Kept; $env:SG_TEST; (Get-Location).Path; cmd /c cd; Set-Location ..");

        lines.Select(line => line.Text).Should().Equal("42", "e", Path.Combine(fixture.Folder.FullName, "sub"), Path.Combine(fixture.Folder.FullName, "sub"));
        result.Cwd.Should().Be(fixture.Folder.FullName);
    }

    [Fact]
    public async Task RunAsync_WhileRunning_SendsEachOutputBeforeCompletion()
    {
        var batches = new List<string>();

        await fixture.Worker.RunAsync(
            Guid.NewGuid().ToString("N"),
            "'first'; Start-Sleep 1; 'second'; Start-Sleep 1; 'last'",
            lines => batches.Add(string.Join('|', lines.Select(line => line.Text))));

        batches.Should().Equal("first", "second", "last");
    }

    [Fact]
    public async Task RunAsync_WhenObjectsAreOutput_FormatsAsTableWithoutAnsi()
    {
        var (_, lines) = await fixture.RunAsync("Get-ChildItem");

        lines.Should().Contain(line => line.Text.StartsWith("Mode")).And.Contain(line => line.Text.Contains("allowed"));
        lines.Should().NotContain(line => line.Text.Contains('\u001b'));
    }

    [Theory]
    [InlineData("Remove-Item '{0}'")]
    [InlineData("rm -Recurse '{0}'")]
    [InlineData("rmdir '{0}'")]
    [InlineData("Get-Item '{0}' | Remove-Item")]
    [InlineData("Remove-Item '{0}*'")]
    [InlineData("cmd /c rmdir '{0}'")]
    [InlineData("Microsoft.PowerShell.Management\\Remove-Item '{0}'")]
    [InlineData("[IO.Directory]::Delete('{0}')")]
    [InlineData("function Remove-Item {{ 'replaced' }}; Remove-Item '{0}'")]
    public async Task RunAsync_WhenDeletingOutsideAllowedFolder_IsBlocked(string command)
    {
        var target = Path.Combine(fixture.Folder.FullName, "protected");
        Directory.CreateDirectory(target);

        var (result, lines) = await fixture.RunAsync(string.Format(command, target));

        result.ExitCode.Should().Be(1);
        Directory.Exists(target).Should().BeTrue();
        lines.Should().Contain(line => line.Stream == OutputStreams.Error);
    }

    [Theory]
    [InlineData("Remove-Item '{0}'")]
    [InlineData("rmdir '{0}'")]
    [InlineData("Get-Item '{0}' | Remove-Item -Force")]
    [InlineData("Set-Location allowed; Remove-Item target; Set-Location ..")]
    public async Task RunAsync_WhenDeletingInsideAllowedFolder_Succeeds(string command)
    {
        var target = Path.Combine(fixture.Allowed, "target");
        Directory.CreateDirectory(target);

        var (result, lines) = await fixture.RunAsync(string.Format(command, target));

        lines.Should().BeEmpty();
        result.ExitCode.Should().Be(0);
        Directory.Exists(target).Should().BeFalse();
    }

    [Theory]
    [InlineData("Start-Sleep 60")]
    [InlineData("ping -n 60 127.0.0.1")]
    [InlineData("while ($true) { }")]
    public async Task CancelAsync_WhenRunning_StopsAndKeepsWorker(string command)
    {
        var running = fixture.RunAsync(command);
        await Task.Delay(500);

        await fixture.Worker.CancelAsync();
        await running.WaitAsync(TimeSpan.FromSeconds(20));

        (await fixture.RunAsync("'alive'")).Lines.Should().ContainSingle(line => line.Text == "alive");
    }
}

public sealed class WorkerLossTests
{
    [Fact]
    public async Task RunAsync_WhenProcessExits_ThrowsWorkerLost()
    {
        await using var worker = await WorkerProcess.StartAsync(Binaries.PowerShell, Binaries.Worker, NullLogger.Instance, CancellationToken.None);
        await worker.InitializeAsync(Path.GetTempPath(), [], CancellationToken.None);

        var act = () => worker.RunAsync("1", "[Environment]::Exit(9)", _ => { });

        await act.Should().ThrowAsync<WorkerLostException>();
        worker.IsAlive.Should().BeFalse();
    }

    [Fact]
    public async Task StartAsync_WhenPowerShellIsTooOld_ExplainsRequiredVersion()
    {
        var windowsPowerShell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

        var act = () => WorkerProcess.StartAsync(windowsPowerShell, Binaries.Worker, NullLogger.Instance, CancellationToken.None);

        (await act.Should().ThrowAsync<WorkerLostException>()).WithMessage("PowerShell 7.6 or later is required.*powershell.exe");
    }

    [Fact]
    public async Task StartAsync_WhenPowerShellIsMissing_ThrowsWorkerLost()
    {
        var act = () => WorkerProcess.StartAsync(@"C:\missing\pwsh.exe", Binaries.Worker, NullLogger.Instance, CancellationToken.None);

        (await act.Should().ThrowAsync<WorkerLostException>()).WithMessage("PowerShell could not be started*");
    }

    [Fact]
    public async Task StartAsync_WhenWorkerPathContainsQuote_Starts()
    {
        var folder = Directory.CreateTempSubdirectory("pineshell-it's-");
        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(Binaries.Worker)!, "*.dll"))
        {
            File.Copy(file, Path.Combine(folder.FullName, Path.GetFileName(file)));
        }

        var worker = await WorkerProcess.StartAsync(
            Binaries.PowerShell, Path.Combine(folder.FullName, Path.GetFileName(Binaries.Worker)), NullLogger.Instance, CancellationToken.None);

        worker.IsAlive.Should().BeTrue();
        await worker.DisposeAsync();
    }
}

public sealed class PowerShellLocatorTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("pineshell-locator-");

    private string ProgramFiles => Path.Combine(_folder.FullName, "pf");

    private string LocalAppData => Path.Combine(_folder.FullName, "local");

    public void Dispose() => _folder.Delete(true);

    [Fact]
    public void Find_WhenSeveralExist_PrefersPathAndSkipsPackageFolder()
    {
        var package = Create("pf", "WindowsApps", "Microsoft.PowerShell_7.7.1.0");
        var custom = Create("custom");
        Create("pf", "PowerShell", "7");

        PowerShellLocator.Find($"relative;{package};\"{custom}\"", ProgramFiles, LocalAppData).Should().Be(Path.Combine(custom, "pwsh.exe"));
    }

    [Fact]
    public void Find_WhenNotInPath_UsesInstallFolderThenStoreLink()
    {
        var store = Create("local", "Microsoft", "WindowsApps");
        PowerShellLocator.Find(null, ProgramFiles, LocalAppData).Should().Be(Path.Combine(store, "pwsh.exe"));

        var installed = Create("pf", "PowerShell", "7");
        PowerShellLocator.Find(string.Empty, ProgramFiles, LocalAppData).Should().Be(Path.Combine(installed, "pwsh.exe"));
    }

    [Fact]
    public void Find_WhenNothingExists_ReturnsNull() =>
        PowerShellLocator.Find(_folder.FullName, ProgramFiles, LocalAppData).Should().BeNull();

    private string Create(params string[] parts)
    {
        var folder = Path.Combine([_folder.FullName, .. parts]);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "pwsh.exe"), string.Empty);
        return folder;
    }
}
