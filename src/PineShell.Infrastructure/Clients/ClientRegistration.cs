using PineShell.Infrastructure.Hosting;

namespace PineShell.Infrastructure.Clients;

/// <summary>登録または解除の結果です。</summary>
/// <param name="Client">AIクライアントの名前です。</param>
/// <param name="Configured">処理後に登録されているかです。</param>
/// <param name="Changed">設定か環境変数を変更したかです。</param>
/// <param name="ConfigPath">AIクライアントの設定ファイルです。</param>
/// <param name="RestartRequired">AIクライアントの再起動が必要かです。</param>
public sealed record ClientRegistrationResult(string Client, bool Configured, bool Changed, string ConfigPath, bool RestartRequired);

/// <summary>AIクライアントの設定にPineShellを登録、解除します。</summary>
public sealed class ClientRegistration
{
    /// <summary>設定に登録する名前です。</summary>
    public const string ServerName = "pineshell";

    /// <summary>接続用トークンを渡す環境変数です。設定ファイルにはこの名前だけを書きます。</summary>
    public const string TokenVariable = "PINESHELL_TOKEN";

    private readonly IUserEnvironment _environment;
    private readonly Client[] _clients;

    /// <summary>設定の場所を指定して作成します。</summary>
    /// <param name="environment">利用者の環境変数です。</param>
    /// <param name="userProfile">利用者のホームフォルダーです。</param>
    /// <param name="claudeDirectory"><c>CLAUDE_CONFIG_DIR</c> の値です。</param>
    /// <param name="codexDirectory"><c>CODEX_HOME</c> の値です。</param>
    public ClientRegistration(IUserEnvironment environment, string userProfile, string? claudeDirectory = null, string? codexDirectory = null)
    {
        _environment = environment;
        var claude = string.IsNullOrWhiteSpace(claudeDirectory) ? null : Path.GetFullPath(claudeDirectory);
        var codex = string.IsNullOrWhiteSpace(codexDirectory) ? Path.Combine(userProfile, ".codex") : Path.GetFullPath(codexDirectory);
        _clients =
        [
            new("claude", Path.Combine(claude ?? userProfile, ".claude.json"), claude ?? Path.Combine(userProfile, ".claude"),
                ClaudeSettings.Contains, ClaudeSettings.Configure, ClaudeSettings.Unconfigure),
            new("codex", Path.Combine(codex, "config.toml"), codex,
                CodexSettings.Contains, CodexSettings.Configure, CodexSettings.Unconfigure),
        ];
    }

    /// <summary>対応するAIクライアントの名前です。</summary>
    public static IReadOnlyList<string> ClientNames { get; } = ["claude", "codex"];

    /// <summary>サインイン中の利用者の設定を対象にして作成します。</summary>
    public static ClientRegistration ForCurrentUser() => new(
        new UserEnvironment(),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR"),
        Environment.GetEnvironmentVariable("CODEX_HOME"));

    /// <summary>登録されているかを返します。設定を読めない場合は <see cref="ClientConfigException"/> が発生します。</summary>
    public bool IsConfigured(string name) => IsConfigured(Find(name));

    /// <summary>データフォルダーのポートとトークンで登録します。どちらもない場合は作成します。</summary>
    public ClientRegistrationResult Configure(string name, DataDirectory data)
    {
        data.Create();
        return Configure(name, data.LoadOptions().Port, data.LoadToken());
    }

    /// <summary>登録します。登録済みの場合は、PineShellの項目だけを最新の値にします。</summary>
    public ClientRegistrationResult Configure(string name, int port, string token)
    {
        var client = Find(name);
        if (!File.Exists(client.ConfigPath) && !Directory.Exists(client.Directory))
        {
            throw new ClientConfigException("client_not_found", $"The settings folder does not exist. Start the AI client once, then try again: {client.Directory}");
        }

        var previous = _environment.Get(TokenVariable);
        var tokenChanged = previous != token;
        if (tokenChanged)
        {
            _environment.Set(TokenVariable, token);
        }

        try
        {
            var fileChanged = ClientSettingsFile.Update(client.ConfigPath, text => client.Configure(text, $"http://127.0.0.1:{port}/mcp"));
            return Result(client, configured: true, fileChanged || tokenChanged);
        }
        catch when (tokenChanged)
        {
            _environment.Set(TokenVariable, previous);
            throw;
        }
    }

    /// <summary>登録を解除します。どのAIクライアントにも登録がなくなると、環境変数も削除します。</summary>
    public ClientRegistrationResult Unconfigure(string name)
    {
        var client = Find(name);
        var changed = File.Exists(client.ConfigPath) && ClientSettingsFile.Update(client.ConfigPath, client.Unconfigure);
        if (_environment.Get(TokenVariable) is not null && !_clients.Any(MayBeConfigured))
        {
            _environment.Set(TokenVariable, null);
            changed = true;
        }

        return Result(client, configured: false, changed);
    }

    private static bool IsConfigured(Client client) => client.Contains(ClientSettingsFile.Read(client.ConfigPath));

    private static bool MayBeConfigured(Client client)
    {
        try
        {
            return IsConfigured(client);
        }
        catch (ClientConfigException)
        {
            // 読めない設定が環境変数を使っている可能性があるため、登録済みとして扱います。
            return true;
        }
    }

    private static ClientRegistrationResult Result(Client client, bool configured, bool changed) =>
        new(client.Name, configured, changed, client.ConfigPath, RestartRequired: changed);

    private Client Find(string name) => _clients.FirstOrDefault(client => client.Name == name)
        ?? throw new ArgumentException($"Unknown AI client: {name}", nameof(name));

    private sealed record Client(
        string Name,
        string ConfigPath,
        string Directory,
        Func<string, bool> Contains,
        Func<string, string, string> Configure,
        Func<string, string> Unconfigure);
}
