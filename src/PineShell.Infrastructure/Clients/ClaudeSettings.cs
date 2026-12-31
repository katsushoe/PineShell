using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PineShell.Core.Configuration;

namespace PineShell.Infrastructure.Clients;

/// <summary>Claude Codeの <c>.claude.json</c> のうち、PineShellの項目だけを書き換えます。</summary>
public static class ClaudeSettings
{
    private const string Servers = "mcpServers";

    /// <summary>登録済みかを返します。</summary>
    public static bool Contains(string text) => FindEntry(Parse(text)) is not null;

    /// <summary>登録した内容を返します。利用者が追加した項目は残します。</summary>
    public static string Configure(string text, string url)
    {
        var source = string.IsNullOrWhiteSpace(text) ? "{}" : text;
        var current = FindEntry(Parse(source));
        var entry = current?.DeepClone().AsObject() ?? [];
        entry["type"] = "http";
        entry["url"] = url;
        if (entry["headers"] is not JsonObject headers)
        {
            entry["headers"] = headers = [];
        }

        headers["Authorization"] = $"Bearer ${{{ClientRegistration.TokenVariable}}}";
        if (JsonNode.DeepEquals(current, entry))
        {
            return text;
        }

        var json = Encoding.UTF8.GetBytes(source);
        var newLine = source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var root = Array.IndexOf(json, (byte)'{');
        if (FindMember(json, root, Servers) is not { } servers)
        {
            return Insert(json, root, 1, Servers, new JsonObject { [ClientRegistration.ServerName] = entry }, newLine);
        }

        return FindMember(json, servers.ValueStart, ClientRegistration.ServerName) is { } member
            ? Splice(json, member.ValueStart, member.End, Format(entry, 2, newLine))
            : Insert(json, servers.ValueStart, 2, ClientRegistration.ServerName, entry, newLine);
    }

    /// <summary>登録を除いた内容を返します。</summary>
    public static string Unconfigure(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || !Contains(text))
        {
            return text;
        }

        var json = Encoding.UTF8.GetBytes(text);
        var servers = FindMember(json, Array.IndexOf(json, (byte)'{'), Servers)!.Value;
        var member = FindMember(json, servers.ValueStart, ClientRegistration.ServerName)!.Value;
        var next = SkipSpace(json, member.End);
        if (json[next] == ',')
        {
            return Splice(json, member.Start, SkipSpace(json, next + 1), string.Empty);
        }

        var previous = member.Start - 1;
        while (IsSpace(json[previous]))
        {
            previous--;
        }

        return json[previous] == ','
            ? Splice(json, previous, member.End, string.Empty)
            : Splice(json, previous + 1, next, string.Empty);
    }

    private static JsonObject Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        try
        {
            return JsonNode.Parse(text) as JsonObject ?? throw Invalid("The root must be a JSON object.");
        }
        catch (JsonException exception)
        {
            throw Invalid(exception.Message, exception);
        }
    }

    private static JsonObject? FindEntry(JsonObject root)
    {
        try
        {
            return AsObject(AsObject(root[Servers], Servers)?[ClientRegistration.ServerName], ClientRegistration.ServerName);
        }
        catch (ArgumentException exception)
        {
            // 同じ名前の項目が重複していると、どちらを変えるべきか決められません。
            throw Invalid(exception.Message, exception);
        }
    }

    private static JsonObject? AsObject(JsonNode? node, string name) =>
        node is null or JsonObject ? (JsonObject?)node : throw Invalid($"{name} must be a JSON object.");

    private static ClientConfigException Invalid(string message, Exception? inner = null) =>
        new("invalid_client_config", $"The Claude Code settings could not be read: {message}", inner);

    private static Member? FindMember(byte[] json, int objectStart, string name)
    {
        var reader = new Utf8JsonReader(json.AsSpan(objectStart));
        reader.Read();
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var start = objectStart + (int)reader.TokenStartIndex;
            var found = reader.ValueTextEquals(name);
            reader.Read();
            var valueStart = objectStart + (int)reader.TokenStartIndex;
            reader.Skip();
            if (found)
            {
                return new Member(start, valueStart, objectStart + (int)reader.BytesConsumed);
            }
        }

        return null;
    }

    private static string Insert(byte[] json, int objectStart, int depth, string name, JsonObject value, string newLine)
    {
        var member = $"{newLine}{Indent(depth)}\"{name}\": {Format(value, depth, newLine)}";
        var next = SkipSpace(json, objectStart + 1);
        return json[next] == '}'
            ? Splice(json, objectStart + 1, next, member + newLine + Indent(depth - 1))
            : Splice(json, objectStart + 1, objectStart + 1, member + ",");
    }

    private static string Format(JsonObject value, int depth, string newLine) =>
        value.ToJsonString(JsonDefaults.Indented).ReplaceLineEndings(newLine + Indent(depth));

    private static string Indent(int depth) => new(' ', depth * 2);

    private static string Splice(byte[] json, int start, int end, string text) =>
        Encoding.UTF8.GetString(json, 0, start) + text + Encoding.UTF8.GetString(json, end, json.Length - end);

    private static int SkipSpace(byte[] json, int index)
    {
        while (IsSpace(json[index]))
        {
            index++;
        }

        return index;
    }

    private static bool IsSpace(byte value) => value is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';

    private readonly record struct Member(int Start, int ValueStart, int End);
}
