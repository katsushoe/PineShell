# Configuration

[日本語](CONFIG.ja.md)

This document describes where PineShell stores its settings and what they mean.

## Configuration Directory

The data folder is chosen in this order.

1. The `--data-dir <folder>` argument
2. The `PINESHELL_DATA_DIR` environment variable
3. `%LOCALAPPDATA%\PineShell`

The folder is created so that only your account can read it. A non-empty folder that does not belong to PineShell is refused.

## File Generation

| File | Created by | Contents |
|---|---|---|
| `config.json` | Server | Settings |
| `token` | Server | Access token |
| `data/pineshell.db` | Server | Operation log |
| `logs/pineshell-*.log` | Server | Product log |
| `updates/` | Tray | Installer for updates and the last attempted version |
| `server.lock` | Server | Prevents two servers from using the folder |

## Main Settings

Every setting in `config.json` is optional and falls back to its default. Restart the server after a change. The server does not start when a value is out of range and writes the reason to the product log.

| Setting | Type | Default | Range |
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

Loopback port the server listens on. Update the client registration after changing it.

```json
{ "port": 45490 }
```

### `retention_days`

Days to keep operation and product logs.

```json
{ "retention_days": 30 }
```

### `spare_workers`

PowerShell processes kept ready for the next `shell_open`.

```json
{ "spare_workers": 1 }
```

### `max_sessions`

Maximum number of open sessions.

```json
{ "max_sessions": 16 }
```

### `idle_timeout_minutes`

A session without any operation is closed after this time.

```json
{ "idle_timeout_minutes": 120 }
```

### `default_timeout_seconds`

Command timeout used when `shell_run` does not specify one.

```json
{ "default_timeout_seconds": 120 }
```

### `max_timeout_seconds`

Largest `timeout_seconds` a client may request.

```json
{ "max_timeout_seconds": 3600 }
```

### `max_response_chars`

Output characters returned to the AI. The head and tail are kept when it is exceeded.

```json
{ "max_response_chars": 60000 }
```

### `max_log_chars`

Output characters saved per command.

```json
{ "max_log_chars": 10000000 }
```

### `delete_roots`

Folders in which deletions are allowed. The folders themselves cannot be deleted. When empty, every file deletion is refused.

```json
{ "delete_roots": ["D:\\Work\\Temp"] }
```

### `auto_update`

Whether new official versions are installed automatically. This works only when PineShell was installed with the MSI and the tray icon is shown. You can also switch it with "自動で更新" in the menu of the tray icon. This setting takes effect without a restart. See [README.md](README.md#updates) for the behavior.

```json
{ "auto_update": false }
```

### `pwsh_path`

`pwsh.exe` that runs the commands. PowerShell 7.6 or later is required. When omitted, PineShell looks in `PATH`, then `%ProgramFiles%\PowerShell\7`, then the Microsoft Store version. If none is found or the version is too old, `shell_open` returns `worker_failed`. Anyone who can change this value can run a program as you.

```json
{ "pwsh_path": "C:\\Program Files\\PowerShell\\7\\pwsh.exe" }
```

### `worker_path`

Worker DLL that is loaded into `pwsh`. Normally omitted. Anyone who can change this value can run a program as you.

```json
{ "worker_path": "D:\\PineShell\\worker\\PineShell.Worker.dll" }
```

## Profile Settings

PineShell has no profiles.

## Samples

```json
{
  "port": 45490,
  "retention_days": 30,
  "delete_roots": ["D:\\Work\\Temp"]
}
```
