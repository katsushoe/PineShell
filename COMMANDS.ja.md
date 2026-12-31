# Commands

[English](COMMANDS.md)

`pineshell` コマンドはサーバを管理します。PowerShellのコマンドは、AIクライアントがMCPツールで実行します。コマンドラインからの実行機能は、意図して設けていません。

## Command Groups

| グループ | コマンド |
|---|---|
| [Server](#server) | `start`、`stop`、`shutdown`、`pause`、`resume`、`status` |
| [Automatic start](#automatic-start) | `register`、`unregister` |
| [AI clients](#ai-clients) | `configure`、`unconfigure` |
| [Information](#information) | `version`、`help` |
| [MCP tools](#mcp-tools) | `get_version`、`shell_open`、`shell_run`、`shell_output`、`shell_cancel`、`shell_list`、`shell_close` |

## Common Options

- `--data-dir <folder>`: データフォルダーです。[CONFIG.ja.md](CONFIG.ja.md) を参照してください。
- 結果は標準出力、エラーは標準エラーへ、JSONで出力します。
- 終了コード: `0` 成功、`1` 失敗、`2` 使い方の誤り。

```json
{
  "error": "invalid_usage",
  "message": "Unknown command: foo. Run 'pineshell help'."
}
```

| エラー | 終了コード | 意味 |
|---|---|---|
| `invalid_usage` | `2` | コマンド、引数、AIクライアントの名前のいずれかが誤っています。`pineshell help` で確認します。 |
| `start_failed` | `1` | サーバが終了したか、60秒以内に応答しませんでした。`message` に示すフォルダーのログを確認します。 |
| `server_unavailable` | `1` | サーバが動いていないか、要求を拒否しました。`pineshell status` で確認します。`--data-dir` を使う場合は、起動中のサーバのフォルダーを指定します。 |
| `shutdown_timeout` | `1` | サーバかトレイアイコンが時間内に終了しませんでした。`pineshell shutdown` をもう一度実行します。 |
| `failed` | `1` | `config.json` の誤りなど、そのほかのエラーです。`message` に理由を示します。 |

`configure` と `unconfigure` には、ほかのエラーもあります。[AI clients](#ai-clients) を参照してください。

## Commands

### Server

| コマンド | 処理 |
|---|---|
| `pineshell start` | ウィンドウを出さずにサーバを起動し、応答するまで待ちます。起動済みの場合は何もしません。 |
| `pineshell stop` | すべてのセッションとそのプロセスを終了し、サーバを止めます。停止済みの場合も成功します。 |
| `pineshell shutdown` | `stop` と同じようにサーバを止め、トレイアイコンも閉じて、両方が終わるまで待ちます。何も起動していない場合も成功します。インストーラーが、ファイルを置き換える前に使います。 |
| `pineshell pause` | 新しいセッションとコマンドを拒否します。開いているセッションと実行中のコマンドは続きます。 |
| `pineshell resume` | 受け付けを再開します。 |
| `pineshell status` | `state`（`running`、`paused`、`stopped`）、セッション数、ポート、データフォルダー、自動起動の登録状況を示します。`failed_log_batches` が `0` 以外の場合、ログの一部を保存できていません。 |

`pineshell status` の例です。

```json
{
  "version": "0.1.0.0",
  "state": "running",
  "sessions": 0,
  "failed_log_batches": 0,
  "process_id": 36940,
  "port": 45490,
  "data_directory": "C:\\Users\\you\\AppData\\Local\\PineShell",
  "registered": true
}
```

停止中は `state` と `registered` だけを返します。`start` は、`registered` を除いて `status` と同じ項目を返します。ほかのコマンドが返す項目は1つです。

| コマンド | 結果 |
|---|---|
| `stop` | `"stopping": true`。サーバの終了は待ちません。停止済みの場合は `"state": "stopped"` |
| `shutdown` | `"state": "stopped"` |
| `pause` | `"paused": true` |
| `resume` | `"paused": false` |

### Automatic start

`pineshell register` は、現在の `PineShell.Server.exe` と、トレイアイコンを表示する `PineShell.Viewer.exe` の場所を、利用者のサインイン時に起動するプログラムへ登録します。トレイの右クリックメニューからも切り替えられます。PineShellを移動した場合は、もう一度実行します。`pineshell unregister` で解除します。結果は `"registered": true` か `"registered": false` です。

### AI clients

| コマンド | 処理 |
|---|---|
| `pineshell configure <AI>` | AIクライアントの設定にPineShellを登録し、接続用トークンをユーザー環境変数 `PINESHELL_TOKEN` に保存します。登録済みの場合は、PineShellの項目だけを現在のポートに合わせます。 |
| `pineshell unconfigure <AI>` | 登録を解除します。どのAIクライアントにも登録がなくなると、`PINESHELL_TOKEN` も削除します。 |

トレイの右クリックメニューの「AIに登録（MCPサーバ）」でも、同じ登録と解除ができます。

`<AI>` は `claude` か `codex` です。変更する設定ファイルは次のとおりです。ほかの項目は変更しません。

| AI | 設定ファイル |
|---|---|
| `claude` | `~/.claude.json`。`CLAUDE_CONFIG_DIR` がある場合は、そのフォルダーの `.claude.json` |
| `codex` | `~/.codex/config.toml`。`CODEX_HOME` がある場合は、そのフォルダーの `config.toml` |

```json
{
  "client": "codex",
  "configured": true,
  "changed": true,
  "config_path": "C:\\Users\\you\\.codex\\config.toml",
  "restart_required": true
}
```

`restart_required` が `true` の場合は、AIクライアントを再起動します。エラーの場合、設定は変更しません。

| エラー | 意味 |
|---|---|
| `client_not_found` | AIクライアントの設定フォルダーがありません。一度起動してから、やり直します。 |
| `invalid_client_config` | 設定ファイルを読めません。内容を直してから、やり直します。 |
| `unsupported_client_config` | PineShellが編集できない書き方で登録されています。手作業で編集します。 |
| `client_config_busy` | ほかのプログラムが設定を書き換え続けています。AIクライアントを終了してから、やり直します。 |

### Information

`pineshell version` はバージョン、`pineshell help` は使い方を表示します。

### MCP tools

| ツール | 引数 | 結果 |
|---|---|---|
| `get_version` | なし | `name`、`version` |
| `shell_open` | `client_name`、`cwd`（絶対パス） | `session_id` とセッションの状態 |
| `shell_run` | `session_id`、`command`、`timeout_seconds`（省略可）、`wait_seconds`（0〜600、既定50） | コマンドの結果 |
| `shell_output` | `session_id`、`command_id`（省略可）、`wait_seconds` | コマンドの結果 |
| `shell_cancel` | `session_id`、`command_id`（省略可） | コマンドの結果 |
| `shell_list` | なし | 開いているセッション |
| `shell_close` | `session_id` | `closed` |

コマンドの結果の項目は次のとおりです。

| 項目 | 意味 |
|---|---|
| `state` | `running`、`completed`、`timed_out`、`cancelled`、`worker_lost` のいずれか |
| `exit_code` | 最後の文が成功した場合は `0`、それ以外は外部プログラムの終了コードか `1` です。`state` が `completed` でない場合は省略します。 |
| `cwd` | 実行後のフォルダー |
| `output` | 出力、エラー、警告を順に並べたもの |
| `omitted_chars` | `output` の途中で省略した文字数 |
| `duration_ms` | 所要時間 |
| `session_reset` | プロセスを作り直し、変数が失われた場合は `true` |

エラーは種類の名前で始まります: `invalid_argument`、`session_not_found`、`command_not_found`、`session_busy`、`too_many_sessions`、`paused`、`worker_failed`。

## Safety Notes

- `shell_run` は、利用者の権限でデータを変更または削除できます。[SECURITY.md](SECURITY.md)（英語）を参照してください。
- `pineshell stop` と `shell_close` は、セッションから起動したすべてのプロセスを終了します。
