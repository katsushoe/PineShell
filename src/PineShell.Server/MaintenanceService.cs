using PineShell.Core.Configuration;
using PineShell.Core.Sessions;
using PineShell.Infrastructure.Hosting;
using PineShell.Infrastructure.Logs;

namespace PineShell.Server;

/// <summary>予備ワーカーの起動、使われていないセッションの終了、古いログの削除を行います。</summary>
internal sealed class MaintenanceService(
    WorkerPool pool, SessionManager sessions, SqliteLogStore logs, FileLoggerProvider files, PineShellOptions options,
    TimeProvider time, ILogger<MaintenanceService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan PurgeInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        pool.Fill();
        var nextPurge = time.GetUtcNow();
        using var timer = new PeriodicTimer(Interval, time);
        do
        {
            try
            {
                if (time.GetUtcNow() >= nextPurge)
                {
                    var before = time.GetUtcNow().AddDays(-options.RetentionDays);
                    logs.Purge(before);
                    files.Purge(before);
                    nextPurge = time.GetUtcNow() + PurgeInterval;
                }

                var closed = await sessions.CloseIdleAsync().ConfigureAwait(false);
                if (closed > 0)
                {
                    logger.LogInformation("Closed {Count} idle sessions", closed);
                }
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Maintenance failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
