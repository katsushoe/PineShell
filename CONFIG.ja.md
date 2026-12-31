# Configuration

[English](CONFIG.md)

PineShellの設定の場所と項目を説明します。

## Configuration Directory

データフォルダーは、次の順で決まります。

1. 引数 `--data-dir <folder>`
2. 環境変数 `PINESHELL_DATA_DIR`
3. `%LOCALAPPDATA%\PineShell`

データフォルダーは本人だけが読める権限で作成します。空でない無関係なフォルダーは使えません。

## File Generation

| ファイル | 作成 | 内容 |
|---|---|---|
| `config.json` | サーバ | 設定 |
| `token` | サーバ | 接続用トークン |
| `data/pineshell.db` | サーバ | 操作記録 |
| `logs/pineshell-*.log` | サーバ | 製品ログ |
| `updates/` | トレイ | 更新用のMSIと、更新を試した版 |
| `server.lock` | サーバ | 二重起動の防止 |

## Main Settings

`config.json` のすべての項目は省略できます。省略時は既定値を使います。変更は、サーバの再起動後に反映します。範囲外の値がある場合、サーバは起動せず、理由を製品ログに記録します。

| 項目 | 型 | 既定値 | 範囲 |
|---|---|---|---|
| [`port`](#port) | integer | `45490` | 1–65535 |
| [`retention_days`](#retention_days) | integer | `30` | 1–3650 |
| [`spare_workers`](#spare_workers) | integer | `1` | 0–4 |
| [`max_sessions`](#max_sessions) | integer | `16` | 1–64 |
| [`idle_timeout_minutes`](#idle_timeout_minutes) | integer | `120` | 1–10080 |
| [`default_timeout_seconds`](#default_timeout_seconds) | integer | `120` | 1–`max_timeout_seconds` |
| [`max_timeout_seconds`](#max_timeout_seconds) | integer | `3600` | 1–86400 |
| [`max_response_chars`](#max_response_chars) | integer | `60000` | 1000–1000000 |
| [`max_log_chars`](#max_log_chars) | integer | `10000000` | 1000–100000000 |
| [`delete_roots`](#delete_roots) | array of strings | `[]` | absolute paths |
| [`auto_update`](#auto_update) | boolean | `true` | `true`, `false` |
| [`pwsh_path`](#pwsh_path) | string | `(detected)` | absolute path |
| [`worker_path`](#worker_path) | string | `(product folder)` | absolute path |

### `port`

サーバが待ち受けるループバックのポートです。変更後は、クライアントの登録も更新します。

```json
{ "port": 45490 }
```

### `retention_days`

操作記録と製品ログを保存する日数です。

```json
{ "retention_days": 30 }
```

### `spare_workers`

次の `shell_open` のために起動済みで待たせるPowerShellプロセスの数です。

```json
{ "spare_workers": 1 }
```

### `max_sessions`

同時に開けるセッションの上限です。

```json
{ "max_sessions": 16 }
```

### `idle_timeout_minutes`

操作のないセッションを閉じるまでの時間です。

```json
{ "idle_timeout_minutes": 120 }
```

### `default_timeout_seconds`

`shell_run` で指定がない場合のタイムアウトです。

```json
{ "default_timeout_seconds": 120 }
```

### `max_timeout_seconds`

クライアントが指定できる `timeout_seconds` の最大値です。

```json
{ "max_timeout_seconds": 3600 }
```

### `max_response_chars`

AIへ返す出力の文字数です。超えた場合は先頭と末尾を残します。

```json
{ "max_response_chars": 60000 }
```

### `max_log_chars`

1コマンドごとに保存する出力の文字数です。

```json
{ "max_log_chars": 10000000 }
```

### `delete_roots`

削除を許可するフォルダーです。フォルダー自体は削除できません。空の場合、ファイルの削除はすべて拒否します。

```json
{ "delete_roots": ["D:\\Work\\Temp"] }
```

### `auto_update`

新しい正式版を自動でインストールするかを決めます。MSIでインストールし、トレイアイコンを表示している場合だけ動きます。トレイの右クリックメニューの「自動で更新」でも切り替えられます。この項目は、再起動しなくても反映します。動作は [README.ja.md](README.ja.md#更新) を参照してください。

```json
{ "auto_update": false }
```

### `pwsh_path`

コマンドを実行する `pwsh.exe` です。PowerShell 7.6以降が必要です。省略すると、`PATH`、`%ProgramFiles%\PowerShell\7`、Microsoft Store版の順に探します。見つからない場合や版が古い場合、`shell_open` は `worker_failed` を返します。この値を変更できる人は、利用者の権限でプログラムを実行できます。

```json
{ "pwsh_path": "C:\\Program Files\\PowerShell\\7\\pwsh.exe" }
```

### `worker_path`

`pwsh` に読み込むワーカーのDLLです。通常は省略します。この値を変更できる人は、利用者の権限でプログラムを実行できます。

```json
{ "worker_path": "D:\\PineShell\\worker\\PineShell.Worker.dll" }
```

## Profile Settings

プロファイルはありません。

## Samples

```json
{
  "port": 45490,
  "retention_days": 30,
  "delete_roots": ["D:\\Work\\Temp"]
}
```
