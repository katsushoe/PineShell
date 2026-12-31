using System.Globalization;
using Tomlyn;
using Tomlyn.Model;
using Tomlyn.Parsing;
using Tomlyn.Syntax;

namespace PineShell.Infrastructure.Clients;

/// <summary>Codexの <c>config.toml</c> のうち、PineShellの項目だけを書き換えます。</summary>
public static class CodexSettings
{
    private const string Servers = "mcp_servers";

    // shell_runが待てる最大600秒に、通信の余裕を加えた値です。
    private const long ToolTimeoutSeconds = 660;

    /// <summary>登録済みかを返します。</summary>
    public static bool Contains(string text) => HasEntry(Read(text));

    /// <summary>登録した内容を返します。利用者が追加した項目は残します。</summary>
    public static string Configure(string text, string url)
    {
        var tables = FindTables(text);
        var newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        (string Key, string Value)[] settings =
        [
            ("url", $"\"{url}\""),
            ("bearer_token_env_var", $"\"{ClientRegistration.TokenVariable}\""),
            ("tool_timeout_sec", ToolTimeoutSeconds.ToString(CultureInfo.InvariantCulture)),
        ];
        var table = tables.FirstOrDefault(candidate => Path(candidate.Name).Count == 2);
        string result;
        if (table is null)
        {
            var separator = text.Length == 0 ? string.Empty : text.EndsWith('\n') ? newLine : newLine + newLine;
            var lines = settings.Select(setting => $"{setting.Key} = {setting.Value}{newLine}");
            result = $"{text}{separator}[{Servers}.{ClientRegistration.ServerName}]{newLine}{string.Concat(lines)}";
        }
        else
        {
            result = Update(text, table, settings, newLine);
        }

        // 想定外の書き方で壊れた設定を残さないよう、書き込む前に読み直します。
        return HasEntry(Read(result)) ? result : throw Unsupported();
    }

    /// <summary>登録を除いた内容を返します。</summary>
    public static string Unconfigure(string text)
    {
        foreach (var table in FindTables(text).OrderByDescending(table => table.OpenBracket!.Span.Offset))
        {
            var start = LineStart(text, table.OpenBracket!.Span.Offset);
            var last = table.Items.LastOrDefault()?.Value?.Span ?? table.CloseBracket!.Span;
            var end = NextLine(text, last.Offset + last.Length - 1);
            var previous = start == 0 ? 0 : LineStart(text, start - 1);
            if (string.IsNullOrWhiteSpace(text[previous..start]))
            {
                start = previous;
            }

            text = text.Remove(start, end - start);
        }

        return HasEntry(Read(text)) ? throw Unsupported() : text;
    }

    private static string Update(string text, TableSyntaxBase table, (string Key, string Value)[] settings, string newLine)
    {
        var edits = new List<(int Start, int Length, string Text)>();
        var added = string.Empty;
        foreach (var (key, value) in settings)
        {
            if (table.Items.FirstOrDefault(item => Path(item.Key) is [var name] && name == key)?.Value is not { } current)
            {
                added += $"{key} = {value}{newLine}";
            }
            else if (text.Substring(current.Span.Offset, current.Span.Length) != value)
            {
                edits.Add((current.Span.Offset, current.Span.Length, value));
            }
        }

        if (added.Length > 0)
        {
            var header = NextLine(text, table.CloseBracket!.Span.Offset);
            edits.Add((header, 0, text[header - 1] == '\n' ? added : newLine + added));
        }

        foreach (var (start, length, value) in edits.OrderByDescending(edit => edit.Start))
        {
            text = text.Remove(start, length).Insert(start, value);
        }

        return text;
    }

    private static List<TableSyntaxBase> FindTables(string text)
    {
        var exists = HasEntry(Read(text));
        var document = SyntaxParser.Parse(text);
        var tables = document.Tables
            .Where(table => Path(table.Name) is [Servers, ClientRegistration.ServerName, ..])
            .ToList();

        // インライン表やドット付きのキーで書かれた登録は、安全に書き換えられません。
        return exists && tables.Count == 0 || document.KeyValues.Any(item => Path(item.Key) is [Servers, ..])
            ? throw Unsupported()
            : tables;
    }

    private static TomlTable Read(string text)
    {
        try
        {
            return TomlSerializer.Deserialize<TomlTable>(text) ?? [];
        }
        catch (TomlException exception)
        {
            throw new ClientConfigException("invalid_client_config", $"The Codex settings could not be read: {exception.Message}", exception);
        }
    }

    private static bool HasEntry(TomlTable root) =>
        root.TryGetValue(Servers, out var servers) && servers is TomlTable table && table.ContainsKey(ClientRegistration.ServerName);

    private static ClientConfigException Unsupported() => new(
        "unsupported_client_config",
        $"{Servers}.{ClientRegistration.ServerName} is written in a form that PineShell cannot edit. Edit the Codex settings yourself.");

    private static List<string?> Path(KeySyntax? key) =>
        key is null ? [] : [Name(key.Key), .. key.DotKeys.Select(item => Name(item.Key))];

    private static string? Name(BareKeyOrStringValueSyntax? key) => key switch
    {
        BareKeySyntax bare => bare.Key?.Text,
        StringValueSyntax quoted => quoted.Value,
        _ => null,
    };

    private static int LineStart(string text, int index) => index == 0 ? 0 : text.LastIndexOf('\n', index - 1) + 1;

    private static int NextLine(string text, int index)
    {
        var end = text.IndexOf('\n', index);
        return end < 0 ? text.Length : end + 1;
    }
}
