using Microsoft.Extensions.Logging;

namespace PineShell.Core.Sessions;

/// <summary>起動済みの予備ワーカーを保持します。</summary>
public sealed class WorkerPool(IWorkerFactory factory, int spareCount, ILogger<WorkerPool> logger) : IAsyncDisposable
{
    private readonly Lock _lock = new();
    private readonly Queue<Task<IWorker>> _spares = new();
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>不足している予備の起動を始めます。</summary>
    public void Fill()
    {
        lock (_lock)
        {
            while (!_stopping.IsCancellationRequested && _spares.Count < spareCount)
            {
                _spares.Enqueue(Task.Run(() => factory.CreateAsync(_stopping.Token)));
            }
        }
    }

    /// <summary>ワーカーを1つ取り出し、次の予備の起動を始めます。</summary>
    public async Task<IWorker> TakeAsync(CancellationToken cancellationToken)
    {
        while (Dequeue() is { } spare)
        {
            Fill();
            try
            {
                var worker = await spare.WaitAsync(cancellationToken).ConfigureAwait(false);
                if (worker.IsAlive)
                {
                    return worker;
                }

                await worker.DisposeAsync().ConfigureAwait(false);
                logger.LogWarning("A spare worker had already exited");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _ = DisposeSpareAsync(spare);
                throw;
            }
            catch (Exception exception)
            {
                // 予備の起動に失敗した場合は、下で起動し直した結果を呼び出し側へ返します。
                logger.LogWarning(exception, "A spare worker failed to start");
                break;
            }
        }

        return await factory.CreateAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync().ConfigureAwait(false);
        while (Dequeue() is { } spare)
        {
            await DisposeSpareAsync(spare).ConfigureAwait(false);
        }
    }

    private Task<IWorker>? Dequeue()
    {
        lock (_lock)
        {
            return _spares.TryDequeue(out var spare) ? spare : null;
        }
    }

    private async Task DisposeSpareAsync(Task<IWorker> spare)
    {
        try
        {
            var worker = await spare.ConfigureAwait(false);
            await worker.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "A spare worker was discarded");
        }
    }
}
