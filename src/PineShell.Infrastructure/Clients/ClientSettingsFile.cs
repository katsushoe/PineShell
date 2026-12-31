using System.Text;

namespace PineShell.Infrastructure.Clients;

/// <summary>AIクライアントの設定ファイルを、途中の状態を残さずに書き換えます。</summary>
internal static class ClientSettingsFile
{
    private const int MaxAttempts = 5;
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>内容を読みます。ファイルがない場合は空文字を返します。</summary>
    public static string Read(string path) => Decode(ReadBytes(path)).Text;

    /// <summary>内容を書き換えます。変更がない場合は書き込まず <see langword="false"/> を返します。</summary>
    public static bool Update(string path, Func<string, string> edit)
    {
        // シンボリックリンクの場合は、リンクを残して実体を書き換えます。
        var target = File.Exists(path) ? File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path : path;
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var original = ReadBytes(target);
            var (text, hasBom) = Decode(original);
            var updated = edit(text);
            if (updated == text)
            {
                return false;
            }

            if (TryReplace(target, original, [.. hasBom ? Encoding.UTF8.Preamble : [], .. Strict.GetBytes(updated)]))
            {
                return true;
            }
        }

        throw new ClientConfigException("client_config_busy", $"Another program keeps changing the file. Close the AI client and try again: {path}");
    }

    private static bool TryReplace(string path, byte[]? original, byte[] updated)
    {
        var temporary = $"{path}.pineshell-{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(updated);
                stream.Flush(flushToDisk: true);
            }

            // 読んだ後にAIクライアントが書き込んだ内容を消さないよう、置き換える直前に比べます。
            var current = ReadBytes(path);
            if (original is null ? current is not null : current is null || !current.AsSpan().SequenceEqual(original))
            {
                return false;
            }

            if (original is null)
            {
                File.Move(temporary, path);
            }
            else
            {
                File.Replace(temporary, path, destinationBackupFileName: null);
            }

            return true;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static byte[]? ReadBytes(string path) => File.Exists(path) ? File.ReadAllBytes(path) : null;

    private static (string Text, bool HasBom) Decode(byte[]? bytes)
    {
        var hasBom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        try
        {
            return (Strict.GetString(bytes.AsSpan(hasBom ? Encoding.UTF8.Preamble.Length : 0)), hasBom);
        }
        catch (DecoderFallbackException exception)
        {
            throw new ClientConfigException("invalid_client_config", "The settings file is not UTF-8.", exception);
        }
    }
}
