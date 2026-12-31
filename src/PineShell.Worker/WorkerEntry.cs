using System.IO.Pipes;
using System.Text;
using PineShell.Core.Protocol;

namespace PineShell.Worker;

/// <summary>サーバが起動した <c>pwsh</c> の中で動き、名前付きパイプ経由でコマンドを実行します。</summary>
public static class WorkerEntry
{
    private const int ConnectTimeoutMilliseconds = 30_000;

    /// <summary>サーバとの接続が終わるまで動き、終了コードを返します。<c>pwsh</c> の起動コマンドから呼び出されます。</summary>
    /// <param name="pipeName">サーバが待つ名前付きパイプの名前です。</param>
    public static int Run(string pipeName) => RunAsync(pipeName).GetAwaiter().GetResult();

    private static async Task<int> RunAsync(string pipeName)
    {
        // 標準エラーはサーバが読み取り、製品ログへ記録します。
        var diagnostics = Console.Error;
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            diagnostics.WriteLine(e.ExceptionObject);
            Environment.Exit(3);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            diagnostics.WriteLine(e.Exception);
            e.SetObserved();
        };

        try
        {
            await ServeAsync(pipeName).ConfigureAwait(false);
            return 0;
        }
        catch (Exception exception)
        {
            await diagnostics.WriteLineAsync(exception.ToString()).ConfigureAwait(false);
            return 1;
        }
    }

    private static async Task ServeAsync(string pipeName)
    {
        var utf8 = new UTF8Encoding(false);
        Console.InputEncoding = utf8;
        Console.OutputEncoding = utf8;
        await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(ConnectTimeoutMilliseconds).ConfigureAwait(false);
        using var channel = new MessageChannel(pipe);
        string? currentId = null;
        using var output = new OutputCollector(lines =>
        {
            // 準備中の出力には宛先がないため送りません。
            if (Volatile.Read(ref currentId) is { } id)
            {
                channel.SendAsync(new WorkerMessage { Type = WorkerMessageTypes.Output, Id = id, Lines = lines }).GetAwaiter().GetResult();
            }
        });
        Console.SetOut(new CollectorWriter(output, OutputStreams.Out));
        Console.SetError(new CollectorWriter(output, OutputStreams.Error));
        using var runner = new ShellRunner(output);
        runner.WarmUp();
        output.Complete();
        await channel.SendAsync(new WorkerMessage { Type = WorkerMessageTypes.Ready }).ConfigureAwait(false);

        while (await channel.ReceiveAsync().ConfigureAwait(false) is { } message)
        {
            switch (message.Type)
            {
                case WorkerMessageTypes.Initialize:
                    await channel.SendAsync(Initialize(runner, message)).ConfigureAwait(false);
                    break;
                case WorkerMessageTypes.Run:
                    Volatile.Write(ref currentId, message.Id);
                    _ = Task.Run(() => RunAsync(runner, output, channel, message));
                    break;
                case WorkerMessageTypes.Cancel:
                    runner.Cancel();
                    break;
            }
        }

        // 実行中のコマンドを待たずに終了します。子プロセスはサーバのジョブが終了させます。
        Environment.Exit(0);
    }

    private static WorkerMessage Initialize(ShellRunner runner, WorkerMessage message)
    {
        string? error = null;
        try
        {
            runner.Initialize(message.Cwd ?? string.Empty, message.DeleteRoots ?? []);
        }
        catch (Exception exception)
        {
            error = exception.Message;
        }

        return new WorkerMessage { Type = WorkerMessageTypes.Initialized, Cwd = runner.Cwd, Error = error };
    }

    private static async Task RunAsync(ShellRunner runner, OutputCollector output, MessageChannel channel, WorkerMessage message)
    {
        int exitCode;
        try
        {
            exitCode = runner.Run(message.Command ?? string.Empty);
        }
        catch (Exception exception)
        {
            output.Write(OutputStreams.Error, exception.Message + "\n");
            exitCode = 1;
        }

        output.Complete();
        await channel.SendAsync(new WorkerMessage
        {
            Type = WorkerMessageTypes.Completed,
            Id = message.Id,
            ExitCode = exitCode,
            Cwd = runner.Cwd,
        }).ConfigureAwait(false);
    }
}
