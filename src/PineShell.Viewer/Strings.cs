using System.Globalization;
using System.Resources;

namespace PineShell.Viewer;

/// <summary><c>Strings.resx</c> の表示文字列を返します。</summary>
internal static class Strings
{
    private static readonly ResourceManager Resources = new("PineShell.Viewer.Strings", typeof(Strings).Assembly);

    public static string Get(string name) => Resources.GetString(name, CultureInfo.CurrentUICulture) ?? name;

    public static string Format(string name, params object?[] args) => string.Format(CultureInfo.CurrentCulture, Get(name), args);
}
