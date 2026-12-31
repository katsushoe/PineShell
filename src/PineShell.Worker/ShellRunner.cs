using System.Management.Automation;
using System.Management.Automation.Language;
using System.Management.Automation.Runspaces;
using System.Text;
using Microsoft.PowerShell;
using PineShell.Core.Protocol;

namespace PineShell.Worker;

/// <summary>1つのRunspaceで、コマンドを順番に実行します。</summary>
internal sealed class ShellRunner : IDisposable
{
    private const string SuccessVariable = "__pineshell_ok";
    private const string ExitCodeVariable = "LASTEXITCODE";
    private readonly OutputCollector _output;
    private readonly WorkerHost _host;
    private readonly Runspace _runspace;
    private readonly Lock _lock = new();
    private PowerShell? _current;
    private bool _cancelled;
    private object? _previousExitCode;

    public ShellRunner(OutputCollector output)
    {
        _output = output;
        _host = new WorkerHost(output);
        var state = InitialSessionState.CreateDefault();
        state.ExecutionPolicy = ExecutionPolicy.RemoteSigned;
        state.ThreadOptions = PSThreadOptions.ReuseThread;
        state.Commands.Add(new SessionStateCmdletEntry("Out-PineShell", typeof(OutPineShellCommand), null));
        _runspace = RunspaceFactory.CreateRunspace(_host, state);
        _runspace.Open();
    }

    public string Cwd => _runspace.SessionStateProxy.Path.CurrentLocation.Path;

    /// <summary>最初のコマンドが遅くならないよう、よく使う機能を読み込みます。</summary>
    public void WarmUp()
    {
        InvokeSetup("$PSStyle.OutputRendering = 'PlainText'; $ProgressPreference = 'SilentlyContinue'");
        var removeItem = _runspace.SessionStateProxy.InvokeCommand.GetCommand("Remove-Item", CommandTypes.Cmdlet)
            ?? throw new InvalidOperationException("Remove-Item was not found.");
        using (var shell = Create())
        {
            shell.AddCommand("Set-Item")
                .AddParameter("LiteralPath", "Function:global:Remove-Item")
                .AddParameter("Value", ScriptBlock.Create(DeletionGuard.CreateProxy(removeItem)))
                .AddParameter("Options", ScopedItemOptions.Constant | ScopedItemOptions.AllScope)
                .Invoke();
            ThrowIfFailed(shell);
        }

        Run("Get-ChildItem -LiteralPath $PSHOME | Select-Object -First 1 | Out-String | Out-Null; Write-Output ''");
    }

    public void Initialize(string cwd, IReadOnlyList<string> deleteRoots)
    {
        DeletionGuard.Configure(deleteRoots);
        Environment.CurrentDirectory = cwd;
        using var shell = Create();
        shell.AddCommand("Set-Location").AddParameter("LiteralPath", cwd).Invoke();
        ThrowIfFailed(shell);
    }

    public int Run(string command)
    {
        var script = Parser.ParseInput(command, out _, out var errors);
        if (errors.Length > 0)
        {
            foreach (var error in errors)
            {
                _output.Write(OutputStreams.Error, $"ParserError: line {error.Extent.StartLineNumber}, column {error.Extent.StartColumnNumber}: {error.Message}\n");
            }

            return 1;
        }

        if (DeletionGuard.FindBypass(script) is { } bypass)
        {
            _output.Write(OutputStreams.Error, $"PineShell blocked this command. Use Remove-Item for deletions: {bypass}\n");
            return 1;
        }

        _host.RequestedExitCode = null;
        _runspace.SessionStateProxy.SetVariable(SuccessVariable, null);
        RememberExitCode();
        using var shell = Create();
        lock (_lock)
        {
            _current = shell;
            _cancelled = false;
        }

        try
        {
            shell.AddScript(AppendSuccessCheck(command, script), useLocalScope: false);
            shell.Commands.Commands[0].MergeMyResults(PipelineResultTypes.Error, PipelineResultTypes.Output);
            shell.AddCommand("Out-PineShell");
            shell.Invoke();
        }
        catch (PipelineStoppedException) when (_cancelled)
        {
            return 1;
        }
        catch (RuntimeException exception)
        {
            WriteError(exception.ErrorRecord);
            return _host.RequestedExitCode ?? 1;
        }
        finally
        {
            lock (_lock)
            {
                _current = null;
            }
        }

        return GetExitCode();
    }

    public void Cancel()
    {
        lock (_lock)
        {
            if (_current is null)
            {
                return;
            }

            _cancelled = true;
            _current.BeginStop(null, null);
        }
    }

    public void Dispose() => _runspace.Dispose();

    // 最後の文が成功したかは、直後に $? を読まないと分かりません。
    private static string AppendSuccessCheck(string command, ScriptBlockAst script)
    {
        var plain = script.BeginBlock is null && script.ProcessBlock is null &&
            script.DynamicParamBlock is null && script.CleanBlock is null && script.EndBlock is { Unnamed: true };
        return plain
            ? new StringBuilder(command).Append("\n$global:").Append(SuccessVariable).Append(" = $?").ToString()
            : command;
    }

    private int GetExitCode()
    {
        if (_host.RequestedExitCode is { } requested)
        {
            return requested;
        }

        if (_runspace.SessionStateProxy.GetVariable(SuccessVariable) is not false)
        {
            return 0;
        }

        var current = _runspace.SessionStateProxy.GetVariable(ExitCodeVariable);
        return current is int code && code != 0 && !ReferenceEquals(current, _previousExitCode) ? code : 1;
    }

    // 以前のコマンドの終了コードと区別するため、値を変えずに新しいオブジェクトへ置き換えます。
    private void RememberExitCode()
    {
        _previousExitCode = _runspace.SessionStateProxy.GetVariable(ExitCodeVariable) is int code ? (object)code : null;
        if (_previousExitCode is not null)
        {
            _runspace.SessionStateProxy.SetVariable(ExitCodeVariable, _previousExitCode);
        }
    }

    private void WriteError(ErrorRecord error)
    {
        using var shell = Create();
        shell.AddCommand("Out-PineShell").Invoke(new[] { PSObject.AsPSObject(error) });
    }

    private void InvokeSetup(string script)
    {
        using var shell = Create();
        shell.AddScript(script, useLocalScope: false).Invoke();
        ThrowIfFailed(shell);
    }

    private static void ThrowIfFailed(PowerShell shell)
    {
        if (shell.HadErrors)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, shell.Streams.Error));
        }
    }

    private PowerShell Create()
    {
        var shell = PowerShell.Create();
        shell.Runspace = _runspace;
        return shell;
    }
}
