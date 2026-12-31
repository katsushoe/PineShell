namespace PineShell.Core.Configuration;

/// <summary><c>config.json</c> の内容です。</summary>
public sealed class PineShellOptions
{
    /// <summary>待ち受けるループバックのポート番号です。</summary>
    public int Port { get; set; } = 45490;

    /// <summary>ログの保存日数です。</summary>
    public int RetentionDays { get; set; } = 30;

    /// <summary>起動済みで待たせておく予備ワーカーの数です。</summary>
    public int SpareWorkers { get; set; } = 1;

    /// <summary>同時に開けるセッションの上限です。</summary>
    public int MaxSessions { get; set; } = 16;

    /// <summary>操作のないセッションを閉じるまでの分数です。</summary>
    public int IdleTimeoutMinutes { get; set; } = 120;

    /// <summary>コマンドのタイムアウトの既定秒数です。</summary>
    public int DefaultTimeoutSeconds { get; set; } = 120;

    /// <summary>コマンドに指定できるタイムアウトの最大秒数です。</summary>
    public int MaxTimeoutSeconds { get; set; } = 3600;

    /// <summary>AIへの1回の応答に含める出力の最大文字数です。</summary>
    public int MaxResponseChars { get; set; } = 60_000;

    /// <summary>1コマンドについてログへ保存する出力の最大文字数です。</summary>
    public int MaxLogChars { get; set; } = 10_000_000;

    /// <summary>削除を許可するフォルダーです。空の場合、削除はすべて拒否します。</summary>
    public List<string> DeleteRoots { get; set; } = [];

    /// <summary>新しい版を自動でインストールするかを示します。</summary>
    public bool AutoUpdate { get; set; } = true;

    /// <summary>コマンドの実行に使う <c>pwsh.exe</c> です。省略時はPCにあるPowerShell 7を探します。</summary>
    public string? PwshPath { get; set; }

    /// <summary>ワーカーのDLLです。省略時は製品フォルダー内のものを使います。</summary>
    public string? WorkerPath { get; set; }

    /// <summary>設定値を検査し、問題の一覧を返します。</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        CheckRange(errors, "port", Port, 1, 65535);
        CheckRange(errors, "retention_days", RetentionDays, 1, 3650);
        CheckRange(errors, "spare_workers", SpareWorkers, 0, 4);
        CheckRange(errors, "max_sessions", MaxSessions, 1, 64);
        CheckRange(errors, "idle_timeout_minutes", IdleTimeoutMinutes, 1, 10080);
        CheckRange(errors, "max_timeout_seconds", MaxTimeoutSeconds, 1, 86400);
        CheckRange(errors, "default_timeout_seconds", DefaultTimeoutSeconds, 1, MaxTimeoutSeconds);
        CheckRange(errors, "max_response_chars", MaxResponseChars, 1000, 1_000_000);
        CheckRange(errors, "max_log_chars", MaxLogChars, 1000, 100_000_000);
        foreach (var root in DeleteRoots ?? [])
        {
            if (!Path.IsPathFullyQualified(root))
            {
                errors.Add($"delete_roots must contain absolute paths: {root}");
            }
        }

        if (PwshPath is not null && !Path.IsPathFullyQualified(PwshPath))
        {
            errors.Add($"pwsh_path must be an absolute path: {PwshPath}");
        }

        return errors;
    }

    private static void CheckRange(List<string> errors, string name, int value, int min, int max)
    {
        if (value < min || value > max)
        {
            errors.Add($"{name} must be between {min} and {max}: {value}");
        }
    }
}
