using PineShell.Infrastructure.Hosting;

namespace PineShell.Infrastructure.Updates;

/// <summary>新しい版を定期的に探し、セッションを使っていないときに更新します。</summary>
/// <param name="data">データフォルダーです。</param>
/// <param name="control">サーバの操作です。</param>
/// <param name="releases">公開された版の取得元です。</param>
/// <param name="installer">更新の適用です。</param>
/// <param name="time">時刻です。</param>
public sealed class AutoUpdater(
    DataDirectory data, ServerControl control, ReleaseSource releases, UpdateInstaller installer, TimeProvider time) : IDisposable
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromHours(1);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset _nextCheck;
    private ReleasePackage? _pending;
    private bool _started;

    /// <summary>更新できる環境かを示します。MSIでインストールした場合だけ更新できます。</summary>
    public bool IsSupported { get; } = installer.IsInstalled;

    /// <summary>今の版です。</summary>
    public Version Current => releases.Current;

    /// <summary>自動で更新するかを示します。</summary>
    public bool IsEnabled
    {
        get => data.ReadOptions().AutoUpdate;
        set => data.SaveAutoUpdate(value);
    }

    /// <summary>必要なら新しい版を探して取得し、セッションがなければ更新します。短い間隔で繰り返し呼び出します。</summary>
    public async Task RunScheduledAsync()
    {
        if (!IsSupported || !await _gate.WaitAsync(0).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            var now = time.GetUtcNow();
            if (_started || (_pending is null && now < _nextCheck))
            {
                return;
            }

            if (!IsEnabled)
            {
                _pending = null;
                return;
            }

            if (_pending is null)
            {
                _nextCheck = now + RetryInterval;
                var found = await releases.FindAsync().ConfigureAwait(false);
                if (found is not null && !installer.WasAttempted(found.Version))
                {
                    await releases.DownloadAsync(found).ConfigureAwait(false);
                    _pending = found;
                }

                _nextCheck = now + CheckInterval;
            }

            if (_pending is not null)
            {
                await InstallWhenIdleAsync(_pending).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>新しい版を探します。ない場合は <see langword="null"/> を返します。</summary>
    public Task<ReleasePackage?> FindAsync() => releases.FindAsync();

    /// <summary>セッションの有無にかかわらず更新します。</summary>
    public async Task InstallAsync(ReleasePackage package)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_started)
            {
                var path = await releases.DownloadAsync(package).ConfigureAwait(false);
                Start(path, package, (await ReadServerAsync().ConfigureAwait(false)).Restore);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    private async Task InstallWhenIdleAsync(ReleasePackage package)
    {
        var (restore, sessions) = await ReadServerAsync().ConfigureAwait(false);
        if (sessions > 0)
        {
            return;
        }

        // 確認してから終了するまでの間に、新しいセッションが始まらないようにします。
        var paused = restore == ServerRestore.Running;
        if (paused)
        {
            await control.PostAsync("pause").ConfigureAwait(false);
        }

        try
        {
            if ((await ReadServerAsync().ConfigureAwait(false)).Sessions == 0)
            {
                // 取得してから時間がたっている場合があるため、適用する直前にもう一度確かめます。
                Start(await releases.DownloadAsync(package).ConfigureAwait(false), package, restore);
            }
        }
        finally
        {
            if (paused && !_started)
            {
                await control.PostAsync("resume").ConfigureAwait(false);
            }
        }
    }

    private void Start(string path, ReleasePackage package, ServerRestore restore)
    {
        installer.Start(path, package.Version, restore);
        _started = true;
    }

    private async Task<(ServerRestore Restore, int Sessions)> ReadServerAsync()
    {
        var status = await control.TryGetStatusAsync().ConfigureAwait(false);
        return status is null
            ? (ServerRestore.Stopped, 0)
            : (status["state"]?.GetValue<string>() == "paused" ? ServerRestore.Paused : ServerRestore.Running, status["sessions"]?.GetValue<int>() ?? 0);
    }
}
