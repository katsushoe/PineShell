using System.Text;
using System.Text.Json;
using PineShell.Core.Configuration;

namespace PineShell.Core.Protocol;

/// <summary>ストリーム上で <see cref="WorkerMessage"/> を送受信します。</summary>
public sealed class MessageChannel : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(false);
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    /// <summary>双方向ストリームから作成します。</summary>
    public MessageChannel(Stream stream)
    {
        _reader = new StreamReader(stream, Utf8, false, 16384, leaveOpen: true);
        _writer = new StreamWriter(stream, Utf8, 16384, leaveOpen: true) { NewLine = "\n" };
    }

    /// <summary>1件送信します。</summary>
    public async Task SendAsync(WorkerMessage message, CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(message, JsonDefaults.Compact);
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _writer.WriteLineAsync(json.AsMemory(), cancellationToken).ConfigureAwait(false);
            await _writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <summary>1件受信します。相手が閉じた場合は <see langword="null"/> を返します。</summary>
    public async Task<WorkerMessage?> ReceiveAsync(CancellationToken cancellationToken = default)
    {
        var line = await _reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        return line is null ? null : JsonSerializer.Deserialize<WorkerMessage>(line, JsonDefaults.Compact);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _reader.Dispose();
        _writeLock.Dispose();
    }
}
