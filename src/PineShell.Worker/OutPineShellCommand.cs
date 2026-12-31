using System.Management.Automation;
using System.Reflection;

namespace PineShell.Worker;

/// <summary>
/// 結果を <c>Out-Default</c> で整形してホストへ渡します。
/// 末尾が <c>Out-Default</c> だと外部コマンドの出力がコンソールへ直接流れるため、このコマンドを間に置いて捕捉します。
/// </summary>
[Cmdlet("Out", "PineShell")]
public sealed class OutPineShellCommand : PSCmdlet, IDisposable
{
    // 整形後の行をエラー出力へ渡す公開APIがないため、PowerShell自身が使う内部の印を設定します。
    private static readonly PropertyInfo StreamProperty =
        typeof(PSObject).GetProperty("WriteStream", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new MissingMemberException(nameof(PSObject), "WriteStream");

    private static readonly object ErrorStream = Enum.Parse(StreamProperty.PropertyType, "Error");
    private SteppablePipeline? _pipeline;

    /// <summary>出力するオブジェクトです。</summary>
    [Parameter(ValueFromPipeline = true)]
    [AllowNull]
    public PSObject? InputObject { get; set; }

    /// <inheritdoc />
    public void Dispose() => _pipeline?.Dispose();

    /// <inheritdoc />
    protected override void BeginProcessing()
    {
        _pipeline = ScriptBlock.Create("Microsoft.PowerShell.Core\\Out-Default").GetSteppablePipeline(CommandOrigin.Internal);
        _pipeline.Begin(true);
    }

    /// <inheritdoc />
    protected override void ProcessRecord()
    {
        if (InputObject?.BaseObject is ErrorRecord)
        {
            StreamProperty.SetValue(InputObject, ErrorStream);
        }

        _pipeline?.Process(InputObject);
    }

    /// <inheritdoc />
    protected override void EndProcessing() => _pipeline?.End();
}
