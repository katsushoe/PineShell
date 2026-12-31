# Commands

[日本語](COMMANDS.ja.md)

The `pineshell` command manages the server. AI clients run PowerShell through the MCP tools. The command line intentionally does not run PowerShell commands.

## Command Groups

| Group | Commands |
|---|---|
| [Server](#server) | `start`, `stop`, `shutdown`, `pause`, `resume`, `status` |
| [Automatic start](#automatic-start) | `register`, `unregister` |
| [AI clients](#ai-clients) | `configure`, `unconfigure` |
| [Information](#information) | `version`, `help` |
| [MCP tools](#mcp-tools) | `get_version`, `shell_open`, `shell_run`, `shell_output`, `shell_cancel`, `shell_list`, `shell_close` |

## Common Options

- `--data-dir <folder>`: data folder. See [CONFIG.md](CONFIG.md).
- Results are JSON on standard output. Errors are JSON on standard error.
- Exit codes: `0` success, `1` failure, `2` invalid usage.

```json
{
  "error": "invalid_usage",
  "message": "Unknown command: foo. Run 'pineshell help'."
}
```

| Error | Exit code | Meaning |
|---|---|---|
| `invalid_usage` | `2` | The command, its arguments or the name of the AI client is wrong. Run `pineshell help`. |
| `start_failed` | `1` | The server ended or did not answer within 60 seconds. See the log in the folder shown in `message`. |
| `server_unavailable` | `1` | The server is not running or refused the request. Run `pineshell status`. If you use `--data-dir`, specify the folder of the running server. |
| `shutdown_timeout` | `1` | The server or the tray icon did not end in time. Run `pineshell shutdown` again. |
| `failed` | `1` | Another error, such as an invalid `config.json`. `message` shows the reason. |

`configure` and `unconfigure` have further errors. See [AI clients](#ai-clients).

## Commands

### Server

| Command | Processing |
|---|---|
| `pineshell start` | Starts the server without a window and waits until it answers. Does nothing when it is already running. |
| `pineshell stop` | Ends all sessions, including their processes, and stops the server. Succeeds when it is already stopped. |
| `pineshell shutdown` | Stops the server like `stop`, closes the tray icon and waits until both have ended. Succeeds when nothing is running. The installer uses it before replacing files. |
| `pineshell pause` | Refuses new sessions and commands. Open sessions and running commands continue. |
| `pineshell resume` | Accepts them again. |
| `pineshell status` | Shows `state` (`running`, `paused` or `stopped`), the number of sessions, the port, the data folder and whether automatic start is registered. `failed_log_batches` other than `0` means that part of the log could not be saved. |

Example of `pineshell status`:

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

A stopped server returns only `state` and `registered`. `start` returns the same items as `status`, except `registered`. The other commands return one item.

| Command | Result |
|---|---|
| `stop` | `"stopping": true`. It does not wait until the server has ended. `"state": "stopped"` when it is already stopped. |
| `shutdown` | `"state": "stopped"` |
| `pause` | `"paused": true` |
| `resume` | `"paused": false` |

### Automatic start

`pineshell register` adds PineShell to the sign-in programs of your account, using the current location of `PineShell.Server.exe` and of `PineShell.Viewer.exe`, which shows the tray icon. You can also switch this from the menu of the tray icon. Run it again after moving PineShell. `pineshell unregister` removes it. The result is `"registered": true` or `"registered": false`.

### AI clients

| Command | Processing |
|---|---|
| `pineshell configure <AI>` | Adds PineShell to the settings of the AI client and stores the access token in the user environment variable `PINESHELL_TOKEN`. When PineShell is already there, updates only its own items to the current port. |
| `pineshell unconfigure <AI>` | Removes PineShell. Also deletes `PINESHELL_TOKEN` when no AI client uses PineShell any more. |

You can also add and remove PineShell with **AIに登録（MCPサーバ）** in the menu of the tray icon.

`<AI>` is `claude` or `codex`. These settings files are changed. Other items stay as they are.

| AI | Settings file |
|---|---|
| `claude` | `~/.claude.json`, or `.claude.json` in the folder set in `CLAUDE_CONFIG_DIR` |
| `codex` | `~/.codex/config.toml`, or `config.toml` in the folder set in `CODEX_HOME` |

```json
{
  "client": "codex",
  "configured": true,
  "changed": true,
  "config_path": "C:\\Users\\you\\.codex\\config.toml",
  "restart_required": true
}
```

Restart the AI client when `restart_required` is `true`. The settings are not changed when an error is returned.

| Error | Meaning |
|---|---|
| `client_not_found` | The settings folder of the AI client does not exist. Start the client once and try again. |
| `invalid_client_config` | The settings file cannot be read. Correct it and try again. |
| `unsupported_client_config` | PineShell is written in a form that it cannot edit. Edit the file yourself. |
| `client_config_busy` | Another program keeps changing the file. Close the AI client and try again. |

### Information

`pineshell version` shows the version. `pineshell help` shows the usage.

### MCP tools

| Tool | Arguments | Result |
|---|---|---|
| `get_version` | none | `name`, `version` |
| `shell_open` | `client_name`, `cwd` (absolute path) | `session_id` and session state |
| `shell_run` | `session_id`, `command`, `timeout_seconds` (optional), `wait_seconds` (0–600, default 50) | Command result |
| `shell_output` | `session_id`, `command_id` (optional), `wait_seconds` | Command result |
| `shell_cancel` | `session_id`, `command_id` (optional) | Command result |
| `shell_list` | none | Open sessions |
| `shell_close` | `session_id` | `closed` |

A command result has these fields.

| Field | Meaning |
|---|---|
| `state` | `running`, `completed`, `timed_out`, `cancelled` or `worker_lost` |
| `exit_code` | `0` when the last statement succeeded, otherwise the exit code of the external program or `1`. Omitted unless `state` is `completed`. |
| `cwd` | Current folder after the command |
| `output` | Output, errors and warnings in order |
| `omitted_chars` | Characters left out of the middle of `output` |
| `duration_ms` | Duration |
| `session_reset` | `true` when variables were lost because the process had to be replaced |

Errors begin with a code: `invalid_argument`, `session_not_found`, `command_not_found`, `session_busy`, `too_many_sessions`, `paused` or `worker_failed`.

## Safety Notes

- `shell_run` can change or delete data with your permissions. See [SECURITY.md](SECURITY.md).
- `pineshell stop` and `shell_close` end every process started from the session.
