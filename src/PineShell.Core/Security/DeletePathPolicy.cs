namespace PineShell.Core.Security;

/// <summary>削除してよいパスかを判定します。</summary>
public sealed class DeletePathPolicy
{
    private readonly string[] _roots;

    /// <summary>許可フォルダーを指定して作成します。</summary>
    public DeletePathPolicy(IEnumerable<string> roots)
    {
        _roots = [.. roots.Select(root => ResolveLinks(Path.GetFullPath(root)))];
    }

    /// <summary>許可フォルダーの内側にある場合だけ <see langword="true"/> を返します。許可フォルダー自体は対象外です。</summary>
    public bool IsAllowed(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var parent = Path.GetDirectoryName(full);
        if (parent is null)
        {
            return false;
        }

        // 末尾がリンクの場合に消えるのはリンク自体なので、親だけを実体のパスへ変換します。
        var target = Path.Combine(ResolveLinks(parent), Path.GetFileName(full));
        return _roots.Any(root => IsInside(root, target));
    }

    private static bool IsInside(string root, string target)
    {
        var prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        return target.Length > prefix.Length && target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static string ResolveLinks(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath) ?? string.Empty;
        var current = root;
        foreach (var part in fullPath[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            var info = new DirectoryInfo(current);
            if (info.Exists && info.LinkTarget is not null)
            {
                current = info.ResolveLinkTarget(true)?.FullName ?? current;
            }
        }

        return current;
    }
}
