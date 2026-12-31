# MCP Setup

[日本語](MCP_SETUP.ja.md)

## Values and Placeholders

Replace the values including the angle brackets.

| Placeholder | Meaning |
|---|---|
| `<data-folder>` | Data folder shown by `pineshell status`. The default is `%LOCALAPPDATA%\PineShell`. |
| `45490` | Default port. Use your value if you changed `port`. |

## Prerequisites

Windows, PowerShell 7.6 or later and PineShell. The .NET 10 runtime (ASP.NET Core and Desktop) is also required unless you use the installer. See [README.md](README.md).

## Authentication and Environment

The server requires an access token. `pineshell configure` stores it in the user environment variable `PINESHELL_TOKEN`. The client settings contain only the variable name.

## Start the Server

```powershell
pineshell start
```

The result contains `"state": "running"`. Run `pineshell register` to start it at every sign-in.

## Register Clients

Right-click the tray icon and choose your AI client under **AIに登録（MCPサーバ）** (add to an AI client). After the notification, restart the AI client.

You can also use the command line. Run the command for each AI client that you use.

```powershell
pineshell configure claude
pineshell configure codex
```

The result contains `"configured": true`. Then restart the AI client. Run the command again after changing `port` or replacing the token. Run `pineshell unconfigure <AI>` to remove PineShell.

The following is added.

### Claude Code

`~/.claude.json` (all projects):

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

`~/.codex/config.toml` (all projects):

```toml
[mcp_servers.pineshell]
url = "http://127.0.0.1:45490/mcp"
bearer_token_env_var = "PINESHELL_TOKEN"
tool_timeout_sec = 660
```

## Multiple Workspaces

One server is shared by all workspaces. Each agent opens its own session with `shell_open` and passes its folder as `cwd`.

## Verify the Connection

1. `http://127.0.0.1:45490/version` returns the name and version.
2. The client lists seven tools.
3. `get_version` returns `PineShell`.
4. `shell_open` followed by `shell_run` with `$PWD` returns the folder you passed.

## Troubleshooting

| Symptom | Action |
|---|---|
| `invalid_token` (401) | Check `PINESHELL_TOKEN` and restart the client. |
| Connection refused | Run `pineshell status`, then `pineshell start`. |
| The server does not start | Read `<data-folder>\logs`. The port may be in use or `config.json` may be invalid. |
| `worker_failed` | Follow the message. PowerShell 7.6 or later may be missing. Install it or set `pwsh_path` in [CONFIG.md](CONFIG.md). |
| `session_not_found` | The session was closed or the server restarted. Call `shell_open` again. |
