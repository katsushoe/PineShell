# MCP Setup

[English](MCP_SETUP.md)

## Values and Placeholders

山かっこを含めて、実際の値に置き換えてください。

| 表記 | 意味 |
|---|---|
| `<data-folder>` | `pineshell status` が示すデータフォルダーです。既定は `%LOCALAPPDATA%\PineShell` です。 |
| `45490` | 既定のポートです。`port` を変更した場合は、その値を使います。 |

## Prerequisites

Windows、PowerShell 7.6以降、PineShellが必要です。インストーラーを使わない場合は、.NET 10ランタイム（ASP.NET CoreとDesktop）も必要です。[README.ja.md](README.ja.md) を参照してください。

## Authentication and Environment

サーバは接続用トークンを必要とします。`pineshell configure` がトークンをユーザー環境変数 `PINESHELL_TOKEN` に保存します。AIクライアントの設定ファイルには変数名だけを書きます。

## Start the Server

```powershell
pineshell start
```

結果に `"state": "running"` が含まれれば成功です。サインインのたびに起動するには、`pineshell register` を実行します。

## Register Clients

トレイアイコンを右クリックし、「AIに登録（MCPサーバ）」から使うAIを選びます。登録の通知が出たら、AIクライアントを再起動します。

コマンドでも登録できます。使うAIクライアントの分だけ実行します。

```powershell
pineshell configure claude
pineshell configure codex
```

結果に `"configured": true` が含まれれば成功です。その後、AIクライアントを再起動します。`port` を変更した場合や、トークンを作り直した場合は、もう一度実行します。解除するには `pineshell unconfigure <AI>` を実行します。

次の内容が登録されます。

### Claude Code

`~/.claude.json`（全プロジェクト共通）:

```json
{
  "mcpServers": {
    "pineshell": {
      "type": "http",
      "url": "http://127.0.0.1:45490/mcp",
      "headers": { "Authorization": "Bearer ${PINESHELL_TOKEN}" }
    }
  }
}
```

### Codex

`~/.codex/config.toml`（全プロジェクト共通）:

```toml
[mcp_servers.pineshell]
url = "http://127.0.0.1:45490/mcp"
bearer_token_env_var = "PINESHELL_TOKEN"
tool_timeout_sec = 660
```

## Multiple Workspaces

1つのサーバをすべての作業フォルダーで共用します。各エージェントは `shell_open` で自分のセッションを開き、フォルダーを `cwd` に渡します。

## Verify the Connection

1. `http://127.0.0.1:45490/version` が名前とバージョンを返します。
2. クライアントに7つのツールが表示されます。
3. `get_version` が `PineShell` を返します。
4. `shell_open` の後に `shell_run` で `$PWD` を実行すると、渡したフォルダーを返します。

## Troubleshooting

| 症状 | 対処 |
|---|---|
| `invalid_token`（401） | `PINESHELL_TOKEN` を確認し、クライアントを再起動します。 |
| 接続を拒否される | `pineshell status` で確認し、`pineshell start` を実行します。 |
| サーバが起動しない | `<data-folder>\logs` を確認します。ポートが使用中か、`config.json` が不正な可能性があります。 |
| `worker_failed` | メッセージに従ってください。PowerShell 7.6以降がない場合は、入れるか、[CONFIG.ja.md](CONFIG.ja.md) の `pwsh_path` を設定します。 |
| `session_not_found` | セッションが終了したか、サーバが再起動しました。`shell_open` をもう一度呼び出します。 |
