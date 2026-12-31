using System.Text;

namespace PineShell.Worker;

/// <summary><c>[Console]::WriteLine</c> などの出力を <see cref="OutputCollector"/> へ渡します。</summary>
internal sealed class CollectorWriter(OutputCollector output, string stream) : TextWriter
{
    public override Encoding Encoding => Encoding.UTF8;

    public override void Write(char value) => output.Write(stream, value.ToString());

    public override void Write(string? value) => output.Write(stream, value ?? string.Empty);

    public override void Write(char[] buffer, int index, int count) => output.Write(stream, new string(buffer, index, count));

    public override void WriteLine(string? value) => output.Write(stream, value + "\n");
}
