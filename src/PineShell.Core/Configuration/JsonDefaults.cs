using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace PineShell.Core.Configuration;

/// <summary>JSONの共通設定です。</summary>
public static class JsonDefaults
{
    /// <summary>1行で出力するsnake_caseの設定です。</summary>
    public static JsonSerializerOptions Compact { get; } = Create(false);

    /// <summary>設定ファイル用に改行する設定です。</summary>
    public static JsonSerializerOptions Indented { get; } = Create(true);

    private static JsonSerializerOptions Create(bool indented) => new()
    {
        // MCPのSDKは、一度も使っていない設定に解決方法の明示を求めます。
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = indented,
    };
}
