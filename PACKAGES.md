# PACKAGES.md Version
2026.12.31

# 変更履歴

- 2026.12.31: `Microsoft.PowerShell.SDK` をやめ、ビルド専用の `System.Management.Automation` に変更
- 2026.12.30: 同梱部品のライセンスの扱いを追加
- 2026.12.30: インストーラー用のWiX Toolsetを追加
- 2026.12.30: `Tomlyn` を追加
- 2026.12.30: 初版

# PineShell パッケージ一覧

直接参照しているパッケージと、その更新方針を示します。

# 対象プロジェクト

すべて `net10.0-windows` です。

- `src/`: `PineShell.Core`、`PineShell.Infrastructure`、`PineShell.Server`、`PineShell.Worker`、`PineShell.Cli`、`PineShell.Viewer`
- `tests/`: `PineShell.Core.Tests`、`PineShell.Integration.Tests`

# Package Sources

`https://api.nuget.org/v3/index.json`

# 直接参照パッケージ

| Package | Version | 用途 | 更新方針 |
|---|---|---|---|
| `System.Management.Automation` | 7.6.11 | ワーカーのビルド専用。配布物に含めない | 7.6系の最新。系列を上げると、必要なPowerShellの版も上がる |
| `ModelContextProtocol.AspNetCore` | 2.5.0 | MCPサーバ | 2系の最新 |
| `Microsoft.Data.Sqlite` | 10.0.16 | 操作記録 | 10系の最新 |
| `Tomlyn` | 2.10.1 | Codexの設定（TOML）の解析 | 2系の最新 |
| `Microsoft.Extensions.Logging.Abstractions` | 10.0.9 | ログの抽象 | 10系の最新 |
| `ModelContextProtocol.Core` | 2.5.0 | テスト用クライアント | サーバと同じ版 |
| `Microsoft.NET.Test.Sdk` | 18.13.0 | テスト | 最新 |
| `xunit` | 2.9.3 | テスト | 2系の最新 |
| `xunit.runner.visualstudio` | 3.1.5 | テスト | 3系の最新 |
| `WixToolset.Sdk`、`WixToolset.UI.wixext`、`WixToolset.Util.wixext` | 5.0.2 | MSIインストーラー | 5系に固定（3つを同じ版にする） |
| `FluentAssertions` | 7.2.0 | テスト | 7系に固定（8系は商用利用が有償） |

# 推移的依存パッケージ

直接参照へは追加しません。確認コマンドで調べます。

# 更新ルール

インストーラーに含める部品のライセンス一覧は、`scripts/New-ThirdPartyNotices.ps1` が発行物から作ります。新しい種類のライセンスの部品を追加した場合は、標準の文面を `installer/licenses` に加えます。独自条件の部品がある場合は警告が出るので、配布できるかを確かめます。

PowerShell本体は配布物に含めません。依存する `Microsoft.Management.Infrastructure.Runtime.Win` に、第三者への配布を禁じる条項（3.e）があるためです。`Microsoft.PowerShell.SDK` を参照に加えないでください。

更新後に、全テストと `scripts/Measure-PineShell.ps1` を実行します。

# 確認コマンド

```powershell
dotnet list PineShell.slnx package --include-transitive --vulnerable
```
