namespace PineShell.Infrastructure.Clients;

/// <summary>サインイン中の利用者の環境変数です。</summary>
public interface IUserEnvironment
{
    /// <summary>値を読みます。ない場合は <see langword="null"/> を返します。</summary>
    string? Get(string name);

    /// <summary>値を保存します。<see langword="null"/> を渡すと削除します。</summary>
    void Set(string name, string? value);
}

/// <summary>Windowsに保存する利用者の環境変数です。</summary>
public sealed class UserEnvironment : IUserEnvironment
{
    /// <inheritdoc/>
    public string? Get(string name) => Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);

    /// <inheritdoc/>
    public void Set(string name, string? value) => Environment.SetEnvironmentVariable(name, value, EnvironmentVariableTarget.User);
}
