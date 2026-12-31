using System.Text.RegularExpressions;

namespace PineShell.Core.Security;

/// <summary>既知の形式の秘密情報を伏せ字にします。複数行の秘密鍵を追跡するため、コマンドごとに作成します。</summary>
public sealed partial class SecretRedactor
{
    /// <summary>置き換え後の文字列です。</summary>
    public const string Mask = "(redacted)";

    private bool _insidePrivateKey;

    /// <summary>1行を伏せ字にします。</summary>
    public string RedactLine(string line)
    {
        if (_insidePrivateKey)
        {
            var end = PrivateKeyEnd().Match(line);
            if (!end.Success)
            {
                return Mask;
            }

            _insidePrivateKey = false;
            return Mask + RedactInline(line[(end.Index + end.Length)..]);
        }

        var begin = PrivateKeyBegin().Match(line);
        if (!begin.Success)
        {
            return RedactInline(line);
        }

        var head = RedactInline(line[..begin.Index]) + Mask;
        var rest = line[(begin.Index + begin.Length)..];
        var close = PrivateKeyEnd().Match(rest);
        if (close.Success)
        {
            return head + RedactInline(rest[(close.Index + close.Length)..]);
        }

        _insidePrivateKey = true;
        return head;
    }

    /// <summary>複数行の文字列を伏せ字にします。</summary>
    public static string RedactText(string text)
    {
        var redactor = new SecretRedactor();
        return string.Join('\n', text.ReplaceLineEndings("\n").Split('\n').Select(redactor.RedactLine));
    }

    private static string RedactInline(string text)
    {
        if (text.Length == 0)
        {
            return text;
        }

        text = KnownToken().Replace(text, Mask);
        text = AuthorizationValue().Replace(text, "$1" + Mask);
        text = UrlCredential().Replace(text, "$1" + Mask + "@");
        return NamedSecret().Replace(text, "$1" + Mask);
    }

    [GeneratedRegex(@"-----BEGIN [A-Z0-9 ]*PRIVATE KEY( BLOCK)?-----")]
    private static partial Regex PrivateKeyBegin();

    [GeneratedRegex(@"-----END [A-Z0-9 ]*PRIVATE KEY( BLOCK)?-----")]
    private static partial Regex PrivateKeyEnd();

    // Anthropic/OpenAI、GitHub、GitLab、AWS、Slack、Google、npm、JWTの順です。
    [GeneratedRegex(@"\b(sk-[A-Za-z0-9_\-]{16,}|gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|glpat-[A-Za-z0-9_\-]{16,}|(AKIA|ASIA)[A-Z0-9]{16}|xox[abeoprs]-[A-Za-z0-9\-]{10,}|AIza[A-Za-z0-9_\-]{30,}|npm_[A-Za-z0-9]{30,}|eyJ[A-Za-z0-9_\-]{8,}\.eyJ[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]+)")]
    private static partial Regex KnownToken();

    [GeneratedRegex(@"(\b(?:Bearer|Basic)\s+)[A-Za-z0-9._~+/\-]{8,}=*", RegexOptions.IgnoreCase)]
    private static partial Regex AuthorizationValue();

    [GeneratedRegex(@"(\b[a-z][a-z0-9+.\-]*://[^\s/:@]*:)[^\s/@]+@", RegexOptions.IgnoreCase)]
    private static partial Regex UrlCredential();

    // 変数やコマンドの参照（$name、(…)）は値そのものではないため対象外です。
    [GeneratedRegex(@"((?:password|passwd|pwd|secret|api[_-]?key|access[_-]?key|client[_-]?secret|(?:access|refresh|auth|api|bot)[_-]?token|(?<![A-Za-z])token)[""']?\s*[=:]\s*)(?:""[^""$(]+""|'[^'$(]+'|[^\s""'$(;,&]{4,})", RegexOptions.IgnoreCase)]
    private static partial Regex NamedSecret();
}
