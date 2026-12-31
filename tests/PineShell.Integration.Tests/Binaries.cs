using System.Reflection;
using PineShell.Infrastructure.Workers;

namespace PineShell.Integration.Tests;

/// <summary>テスト対象の実行ファイルの場所です。</summary>
internal static class Binaries
{
    private const string Framework = "net10.0-windows";

    public static string Worker { get; } = Find("PineShell.Worker", "PineShell.Worker.dll");

    public static string PowerShell { get; } = PowerShellLocator.Find() ?? throw new FileNotFoundException("PowerShell 7 was not found.");

    public static string Server { get; } = Find("PineShell.Server", "PineShell.Server.exe");

    public static string Cli { get; } = Find("PineShell.Cli", "pineshell.exe");

    public static string Viewer { get; } = Find("PineShell.Viewer", "PineShell.Viewer.exe");

    private static string Find(string project, string file) =>
        Path.GetFullPath(Path.Combine(Read("SourceRoot"), project, "bin", Read("Configuration"), Framework, file));

    private static string Read(string key) => typeof(Binaries).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .First(attribute => attribute.Key == key).Value!;
}
