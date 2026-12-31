using System.Collections.ObjectModel;
using System.Globalization;
using System.Management.Automation;
using System.Management.Automation.Host;
using System.Security;
using PineShell.Core.Protocol;

namespace PineShell.Worker;

/// <summary>画面を持たないPowerShellホストです。</summary>
internal sealed class WorkerHost(OutputCollector output) : PSHost
{
    /// <summary><c>exit</c> で指定された終了コードです。</summary>
    public int? RequestedExitCode { get; set; }

    public override Guid InstanceId { get; } = Guid.NewGuid();

    public override string Name => "PineShell";

    public override Version Version { get; } = typeof(WorkerHost).Assembly.GetName().Version ?? new Version(0, 0);

    public override CultureInfo CurrentCulture => CultureInfo.CurrentCulture;

    public override CultureInfo CurrentUICulture => CultureInfo.CurrentUICulture;

    public override PSHostUserInterface UI { get; } = new WorkerHostUi(output);

    public override void SetShouldExit(int exitCode) => RequestedExitCode = exitCode;

    public override void EnterNestedPrompt() => throw NotInteractive();

    public override void ExitNestedPrompt() => throw NotInteractive();

    public override void NotifyBeginApplication()
    {
    }

    public override void NotifyEndApplication()
    {
    }

    internal static PSNotSupportedException NotInteractive() =>
        new("PineShell does not support interactive input. Pass the values as arguments (for example -Force or -Confirm:$false).");
}

/// <summary>出力を <see cref="OutputCollector"/> へ渡すUIです。</summary>
internal sealed class WorkerHostUi(OutputCollector output) : PSHostUserInterface
{
    public override PSHostRawUserInterface RawUI { get; } = new WorkerRawUi();

    public override void Write(string value) => output.Write(OutputStreams.Out, value);

    public override void Write(ConsoleColor foregroundColor, ConsoleColor backgroundColor, string value) => Write(value);

    public override void WriteLine(string value) => output.Write(OutputStreams.Out, value + "\n");

    public override void WriteErrorLine(string value) => output.Write(OutputStreams.Error, value + "\n");

    public override void WriteWarningLine(string message) => output.Write(OutputStreams.Warning, "WARNING: " + message + "\n");

    public override void WriteVerboseLine(string message) => output.Write(OutputStreams.Out, "VERBOSE: " + message + "\n");

    public override void WriteDebugLine(string message) => output.Write(OutputStreams.Out, "DEBUG: " + message + "\n");

    public override void WriteProgress(long sourceId, ProgressRecord record)
    {
    }

    public override string ReadLine() => throw WorkerHost.NotInteractive();

    public override SecureString ReadLineAsSecureString() => throw WorkerHost.NotInteractive();

    public override Dictionary<string, PSObject> Prompt(string caption, string message, Collection<FieldDescription> descriptions) =>
        throw WorkerHost.NotInteractive();

    public override int PromptForChoice(string caption, string message, Collection<ChoiceDescription> choices, int defaultChoice) =>
        throw WorkerHost.NotInteractive();

    public override PSCredential PromptForCredential(string caption, string message, string userName, string targetName) =>
        throw WorkerHost.NotInteractive();

    public override PSCredential PromptForCredential(
        string caption,
        string message,
        string userName,
        string targetName,
        PSCredentialTypes allowedCredentialTypes,
        PSCredentialUIOptions options) => throw WorkerHost.NotInteractive();
}

/// <summary>表の整形に使う幅だけを提供します。</summary>
internal sealed class WorkerRawUi : PSHostRawUserInterface
{
    private const int Width = 200;
    private const int Height = 50;

    public override ConsoleColor ForegroundColor { get; set; } = ConsoleColor.Gray;

    public override ConsoleColor BackgroundColor { get; set; } = ConsoleColor.Black;

    public override Size BufferSize { get; set; } = new(Width, Height);

    public override Coordinates CursorPosition { get; set; }

    public override int CursorSize { get; set; } = 25;

    public override bool KeyAvailable => false;

    public override Size MaxPhysicalWindowSize => new(Width, Height);

    public override Size MaxWindowSize => new(Width, Height);

    public override Coordinates WindowPosition { get; set; }

    public override Size WindowSize { get; set; } = new(Width, Height);

    public override string WindowTitle { get; set; } = "PineShell";

    public override void FlushInputBuffer()
    {
    }

    public override BufferCell[,] GetBufferContents(Rectangle rectangle) => throw WorkerHost.NotInteractive();

    public override KeyInfo ReadKey(ReadKeyOptions options) => throw WorkerHost.NotInteractive();

    public override void ScrollBufferContents(Rectangle source, Coordinates destination, Rectangle clip, BufferCell fill)
    {
    }

    public override void SetBufferContents(Coordinates origin, BufferCell[,] contents)
    {
    }

    public override void SetBufferContents(Rectangle rectangle, BufferCell fill)
    {
    }
}
