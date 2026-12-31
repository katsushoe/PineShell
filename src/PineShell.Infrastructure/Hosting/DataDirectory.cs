using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Nodes;
using PineShell.Core.Configuration;

namespace PineShell.Infrastructure.Hosting;

/// <summary>設定、トークン、ログを置くフォルダーです。</summary>
public sealed class DataDirectory
{
    /// <summary>場所を変更する環境変数です。</summary>
    public const string EnvironmentVariable = "PINESHELL_DATA_DIR";

    /// <summary>場所を変更する引数です。</summary>
    public const string Argument = "--data-dir";

    private const int TokenBytes = 32;

    /// <summary>フォルダーを指定して作成します。</summary>
    public DataDirectory(string path) => Root = Path.GetFullPath(path);

    /// <summary>フォルダーのパスです。</summary>
    public string Root { get; }

    /// <summary>設定ファイルです。</summary>
    public string ConfigPath => Path.Combine(Root, "config.json");

    /// <summary>接続用トークンのファイルです。</summary>
    public string TokenPath => Path.Combine(Root, "token");

    /// <summary>操作記録のデータベースです。</summary>
    public string DatabasePath => Path.Combine(Root, "data", "pineshell.db");

    /// <summary>製品ログのフォルダーです。</summary>
    public string LogDirectory => Path.Combine(Root, "logs");

    /// <summary>更新用のMSIを置くフォルダーです。</summary>
    public string UpdateDirectory => Path.Combine(Root, "updates");

    /// <summary>二重起動を防ぐファイルです。</summary>
    public string LockPath => Path.Combine(Root, "server.lock");

    /// <summary>引数、環境変数、既定値の順に場所を決めます。</summary>
    public static DataDirectory Resolve(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i] == Argument)
            {
                return i + 1 < args.Count ? new DataDirectory(args[i + 1]) : throw new ArgumentException($"{Argument} requires a folder.");
            }
        }

        var configured = Environment.GetEnvironmentVariable(EnvironmentVariable);
        return new DataDirectory(string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PineShell")
            : configured);
    }

    /// <summary>本人だけが読める権限で作成します。</summary>
    public void Create()
    {
        var user = WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("The current user could not be identified.");
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(
            user, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        var root = new DirectoryInfo(Root);
        if (root.Exists)
        {
            // 既存の無関係なフォルダーの権限を変えないよう、空か、PineShellのフォルダーだけを受け付けます。
            if (root.EnumerateFileSystemInfos().Any() && !File.Exists(TokenPath) && !File.Exists(ConfigPath))
            {
                throw new InvalidOperationException($"The data folder is not empty and does not belong to PineShell: {Root}");
            }

            root.SetAccessControl(security);
        }
        else
        {
            root.Create(security);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        Directory.CreateDirectory(LogDirectory);
    }

    /// <summary>設定を読みます。ファイルがない場合は既定値で作成します。</summary>
    public PineShellOptions LoadOptions()
    {
        if (!File.Exists(ConfigPath))
        {
            var defaults = new PineShellOptions();
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(defaults, JsonDefaults.Indented) + "\n");
            return defaults;
        }

        return ReadOptions();
    }

    /// <summary>設定を読みます。ファイルがない場合は既定値を返します。</summary>
    public PineShellOptions ReadOptions()
    {
        if (!File.Exists(ConfigPath))
        {
            return new PineShellOptions();
        }

        PineShellOptions options;
        try
        {
            options = JsonSerializer.Deserialize<PineShellOptions>(File.ReadAllText(ConfigPath), JsonDefaults.Compact) ?? new PineShellOptions();
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"{ConfigPath} is not valid JSON: {exception.Message}", exception);
        }

        var errors = options.Validate();
        return errors.Count == 0 ? options : throw new InvalidDataException($"{ConfigPath} is invalid: {string.Join("; ", errors)}");
    }

    /// <summary>自動で更新するかを設定ファイルに保存します。ほかの項目は変えません。</summary>
    public void SaveAutoUpdate(bool enabled)
    {
        // 正しく読めない設定ファイルは書き換えません。
        LoadOptions();
        var config = JsonNode.Parse(File.ReadAllText(ConfigPath)) as JsonObject ?? [];
        config["auto_update"] = enabled;
        var temporary = ConfigPath + ".tmp";
        File.WriteAllText(temporary, config.ToJsonString(JsonDefaults.Indented) + "\n");
        File.Move(temporary, ConfigPath, overwrite: true);
    }

    /// <summary>接続用トークンを読みます。ない場合は作成します。</summary>
    public string LoadToken()
    {
        if (!File.Exists(TokenPath))
        {
            File.WriteAllText(TokenPath, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(TokenBytes)));
        }

        return ReadToken() ?? throw new InvalidDataException($"The token file is empty: {TokenPath}");
    }

    /// <summary>接続用トークンを読みます。ない場合は <see langword="null"/> を返します。</summary>
    public string? ReadToken()
    {
        var token = File.Exists(TokenPath) ? File.ReadAllText(TokenPath).Trim() : string.Empty;
        return token.Length == 0 ? null : token;
    }
}
