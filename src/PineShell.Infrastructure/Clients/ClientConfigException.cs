namespace PineShell.Infrastructure.Clients;

/// <summary>AIクライアントの設定を変更できない理由です。設定は変更していません。</summary>
public sealed class ClientConfigException(string code, string message, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>利用者へ返すエラーの種類です。</summary>
    public string Code { get; } = code;
}
