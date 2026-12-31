using PineShell.Core.Configuration;
using PineShell.Core.Protocol;
using PineShell.Core.Security;
using PineShell.Core.Sessions;

namespace PineShell.Core.Tests;

public sealed class SecurityTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("pineshell-test-");

    public void Dispose() => _folder.Delete(true);

    [Theory]
    [InlineData("key sk-ant-api03-abcdefghijklmnopqrstuvwxyz end", "key (redacted) end")]
    [InlineData("ghp_abcdefghijklmnopqrstuvwxyz0123456789", "(redacted)")]
    [InlineData("AKIAABCDEFGHIJKLMNOP", "(redacted)")]
    [InlineData("Authorization: Bearer abcdefgh12345678", "Authorization: Bearer (redacted)")]
    [InlineData("https://user:hunter22@example.com/x", "https://user:(redacted)@example.com/x")]
    [InlineData("$env:API_KEY = 'very secret value'", "$env:API_KEY = (redacted)")]
    [InlineData("Server=db;Password=hunter22;Database=x", "Server=db;Password=(redacted);Database=x")]
    [InlineData("Get-ChildItem E:\\Workspace", "Get-ChildItem E:\\Workspace")]
    [InlineData("$token = $env:TOKEN", "$token = $env:TOKEN")]
    [InlineData("", "")]
    public void RedactLine_ForKnownFormats_MasksOnlySecrets(string input, string expected) =>
        new SecretRedactor().RedactLine(input).Should().Be(expected);

    [Fact]
    public void RedactText_WhenPrivateKeySpansLines_MasksWholeKey()
    {
        const string text = "a\n-----BEGIN RSA PRIVATE KEY-----\nMIIabc\nxyz\n-----END RSA PRIVATE KEY-----\nb";

        SecretRedactor.RedactText(text).Should().Be("a\n(redacted)\n(redacted)\n(redacted)\n(redacted)\nb");
    }

    [Fact]
    public void IsAllowed_ForVariousPaths_AcceptsOnlyInsideOfRoot()
    {
        var root = _folder.CreateSubdirectory("root").FullName;
        var policy = new DeletePathPolicy([root]);

        policy.IsAllowed(Path.Combine(root, "a", "b.txt")).Should().BeTrue();
        policy.IsAllowed(root).Should().BeFalse();
        policy.IsAllowed(root + "-other").Should().BeFalse();
        policy.IsAllowed(Path.Combine(root, "..", "x")).Should().BeFalse();
        policy.IsAllowed(Path.GetPathRoot(root)!).Should().BeFalse();
        new DeletePathPolicy([]).IsAllowed(Path.Combine(root, "a")).Should().BeFalse();
    }

    [Fact]
    public void Validate_WhenValuesAreOutOfRange_ReturnsEveryProblem()
    {
        new PineShellOptions().Validate().Should().BeEmpty();
        new PineShellOptions { Port = 0, RetentionDays = 0, DeleteRoots = ["relative"], PwshPath = "pwsh.exe" }.Validate().Should().HaveCount(4);
    }

    [Fact]
    public void MakeReadOnly_BeforeFirstUse_DoesNotThrow()
    {
        var options = new System.Text.Json.JsonSerializerOptions(JsonDefaults.Compact);

        var act = () => options.MakeReadOnly();

        act.Should().NotThrow();
    }

    [Fact]
    public void Read_WhenOutputExceedsLimit_KeepsHeadAndTail()
    {
        var buffer = new OutputBuffer(100);
        buffer.Add([.. Enumerable.Range(0, 100).Select(i => new OutputLine(OutputStreams.Out, $"line{i:000}"))]);

        var (text, omitted) = buffer.Read();

        text.Should().StartWith("line000\n").And.EndWith("line099").And.Contain($"{omitted} characters omitted");
        omitted.Should().BeInRange(700, 800);
    }
}
