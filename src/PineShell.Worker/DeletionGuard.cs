using System.Management.Automation;
using System.Management.Automation.Language;
using PineShell.Core.Security;

namespace PineShell.Worker;

/// <summary>誤削除を防ぐため、削除先を許可フォルダー内に限ります。サンドボックスではありません。</summary>
public static class DeletionGuard
{
    private const string FileSystemProvider = "FileSystem";
    private static readonly HashSet<string> SafeProviders = new(StringComparer.OrdinalIgnoreCase) { "Environment", "Variable", "Function", "Alias" };
    private static readonly HashSet<string> CmdDeleteWords = new(StringComparer.OrdinalIgnoreCase) { "del", "erase", "rd", "rmdir" };
    private static readonly char[] CmdSeparators = [' ', '\t', '"', '\'', '&', '|', '(', ')', '@', '\r', '\n'];
    private static DeletePathPolicy _policy = new([]);

    /// <summary><c>Remove-Item</c> の代理関数から呼び出され、許可しない削除先があれば例外を発生させます。</summary>
    public static void Check(PSCmdlet cmdlet, string[]? path, string[]? literalPath)
    {
        ArgumentNullException.ThrowIfNull(cmdlet);
        foreach (var item in path ?? [])
        {
            if (!WildcardPattern.ContainsWildcardCharacters(item))
            {
                CheckLiteral(cmdlet, item);
                continue;
            }

            foreach (var match in cmdlet.SessionState.Path.GetResolvedPSPathFromPSPath(item))
            {
                CheckLiteral(cmdlet, match.Path);
            }
        }

        foreach (var item in literalPath ?? [])
        {
            CheckLiteral(cmdlet, item);
        }
    }

    internal static void Configure(IEnumerable<string> roots) => _policy = new DeletePathPolicy(roots);

    /// <summary>代理関数を迂回する削除を構文から探し、最初に見つけたものを返します。</summary>
    internal static string? FindBypass(Ast script) => script.FindAll(IsBypass, true).FirstOrDefault()?.Extent.Text;

    internal static string CreateProxy(CommandInfo removeItem)
    {
        const string forward = "$steppablePipeline.Process($_)";
        const string check = "[PineShell.Worker.DeletionGuard]::Check($PSCmdlet, $Path, $LiteralPath)\n        ";
        var proxy = ProxyCommand.Create(new CommandMetadata(removeItem));
        return proxy.Contains(forward, StringComparison.Ordinal)
            ? proxy.Replace(forward, check + forward, StringComparison.Ordinal)
            : throw new InvalidOperationException("The Remove-Item proxy has an unexpected format.");
    }

    private static void CheckLiteral(PSCmdlet cmdlet, string item)
    {
        var resolved = cmdlet.SessionState.Path.GetUnresolvedProviderPathFromPSPath(item, out var provider, out _);
        if (SafeProviders.Contains(provider.Name))
        {
            return;
        }

        if (!provider.Name.Equals(FileSystemProvider, StringComparison.OrdinalIgnoreCase) || !_policy.IsAllowed(resolved))
        {
            throw new UnauthorizedAccessException(
                $"PineShell blocked this deletion because it is outside delete_roots: {resolved}");
        }
    }

    private static bool IsBypass(Ast ast) => ast switch
    {
        CommandAst command => IsBypassCommand(command),
        InvokeMemberExpressionAst { Static: true, Expression: TypeExpressionAst type } call =>
            IsFileType(type.TypeName) && call.Member is StringConstantExpressionAst { Value: var name } &&
            name.Equals("Delete", StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    private static bool IsFileType(ITypeName type)
    {
        var name = type.FullName;
        return name.EndsWith("IO.File", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith("IO.Directory", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBypassCommand(CommandAst command)
    {
        var name = command.GetCommandName();
        if (name is null)
        {
            return false;
        }

        if (name.EndsWith("\\Remove-Item", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var file = Path.GetFileNameWithoutExtension(name);
        return file.Equals("cmd", StringComparison.OrdinalIgnoreCase) &&
            command.CommandElements.Skip(1)
                .SelectMany(element => element.Extent.Text.Split(CmdSeparators, StringSplitOptions.RemoveEmptyEntries))
                .Any(CmdDeleteWords.Contains);
    }
}
