# PineShell

[日本語](README.ja.md)

PineShell keeps PowerShell 7 running so that AI clients do not have to start `pwsh` for every command. It is an MCP server for Windows with a log viewer that stays in the notification area.

- Each AI session has its own process. The current folder, variables and environment variables are never shared between sessions.
- Every command is recorded with its folders, output, exit code, time and duration.
- Deletions are limited to the folders you allow.

## Performance

![Total time for one task. Starting pwsh for every command: 1.6 s for 1 command, 4.1 s for 3, 7.6 s for 5, 15.8 s for 10. PineShell: 0.2 s, 3.7 s, 3.8 s and 3.8 s.](docs/images/task-time.svg)

The more commands a task has, the more time PineShell saves. In this measurement, a task of 10 commands took 3.8 seconds instead of 15.8. The median for one command was 27 ms, compared with 1,491 ms for starting `pwsh`.

- One command early in a session can take several seconds, because PineShell starts a spare process for the next session at that time. The totals include this delay.
- Results depend on the PC and its load. To measure your own PC, start the server and run `./scripts/Measure-PineShell.ps1 -DataDirectory <data folder>`.

## Getting Started

1. Install PowerShell 7.6 or later, then install PineShell as described in Installation.
2. Run `pineshell start`.
3. Register the server with your AI client. See [MCP_SETUP.md](MCP_SETUP.md).
4. Open `PineShell.Viewer.exe` to watch the log and control the server.

## Installation

### Installer

Download `PineShell-<version>-win-x64.msi` from [GitHub Releases](https://github.com/katsushoe/PineShell/releases/latest) and run it.

- It installs PineShell for your account only and includes the .NET runtime. PowerShell 7.6 or later is not included and must be installed separately. Administrator rights are not needed, unless the folder you choose requires them.
- The default folder is `%LOCALAPPDATA%\Programs\PineShell`. You can change it on the first screen, or with `msiexec /i <msi> INSTALLFOLDER=<folder>`. Updates keep the folder.
- It adds `pineshell` to your `PATH` and a Start menu shortcut. Automatic start is on by default. `PINESHELL_STARTUP=0` turns it off. Updates keep your current choice.
- A running PineShell is stopped first. Open sessions and running commands end.
- If you install outside `%LOCALAPPDATA%`, a failed update or repair does not restore the previous files. Install PineShell again. Settings and logs are kept.
- With `/qn`, PineShell is not started after the installation. Run `pineshell start`.
- Settings, the access token and logs stay in the data folder after an update or uninstall. Before uninstalling, run `pineshell unconfigure <AI>` to remove PineShell from your AI clients.
- The installer is not signed, so Windows may show a warning.

### Moving from ShellGate

PineShell was previously called `ShellGate`. It installs as a separate product, so ShellGate does not update to it automatically. Remove ShellGate first.

1. Run `shellgate unconfigure <AI>` for each AI client you registered.
2. Uninstall ShellGate from **Installed apps** in Windows Settings.
3. To keep your settings, create the folder `%LOCALAPPDATA%\PineShell` and copy `%LOCALAPPDATA%\ShellGate\config.json` into it.
4. Install PineShell, run `pineshell configure <AI>` and restart the AI client.

Earlier logs stay in `%LOCALAPPDATA%\ShellGate`. If your AI instructions mention `ShellGate`, change it to `PineShell`.

### Updates

About one minute after it starts and then every 24 hours, the tray icon looks for a new official version on GitHub Releases. If there is one, it downloads the MSI, verifies its SHA-256 digest and installs it.

- It does not update while a session or a log window is open. It waits until they are closed.
- PineShell closes during the update and then starts again in its previous state. A notification shows the result.
- A version that failed is not tried again automatically. See `logs/update.log` in the data folder.
- To update at once, choose "更新を確認" (check for updates) in the menu of the tray icon. If you confirm, it updates even while sessions are open.
- To turn automatic updates off, clear "自動で更新" (update automatically) in the same menu.
- Updates are available only when PineShell was installed with the MSI.

### Binary Archive

Not available yet.

### Source Build

The .NET SDK 10.0.301 or later and PowerShell 7.6 or later are required.

```powershell
dotnet test PineShell.slnx
./scripts/Publish-PineShell.ps1 -OutputPath <folder>
```

To build the installer, run this command. It creates `PineShell-<version>-win-x64.msi` in `artifacts/installer`.

```powershell
./scripts/Build-Installer.ps1
```

## Configuration

Settings are stored in `config.json`, which is created on the first start. See [CONFIG.md](CONFIG.md). No folder is allowed for deletion until you set `delete_roots`.

## Usage

`pineshell register` starts the server when you sign in. See [COMMANDS.md](COMMANDS.md) for every command and MCP tool.

In the viewer, select a session and choose **ログ参照** to open its log. The viewer is currently in Japanese only.

`PineShell.Viewer.exe` stays in the notification area and shows the server state with its icon. The icon remains after you close the window.

- Double-click the icon to open the session list.
- Right-click it to start, stop, pause or resume the server, or to switch automatic start on or off.
- Choose **AIに登録（MCPサーバ）** (add to an AI client) in the menu to add PineShell to Claude Code or Codex. A check mark shows the clients that already have it. Choose one of those to add it again or remove it.
- **終了** in the menu exits only this app. The server keeps running.

### Prompt for AI Agents

Registering the server does not make an AI use it for every PowerShell command. Add this text to the instruction file of your AI client, such as `CLAUDE.md` for Claude Code or `AGENTS.md` for Codex.

```markdown
- Run PowerShell via PineShell MCP instead of starting `pwsh` when expecting 3+ commands. Use the built-in shell for one-off commands, Bash/POSIX, interactive or background jobs, or if PineShell is unavailable.
  - `shell_open` once per task with absolute `cwd`, reuse its `session_id`, `shell_close` when finished. Each agent/subagent opens its own session. Never use others’ sessions.
  - Do not start `pwsh` inside a session. If `state` is `running`, wait with `shell_output`, never rerun. Set `timeout_seconds` for commands over 120 seconds.
  - Same approval rules as the built-in shell. Never use PineShell to bypass a denial or sandbox, nor another route to bypass its deletion block.
```

Opening a session has its own cost, so a single command is faster without PineShell. If you changed `default_timeout_seconds`, replace 120 with your value.

## Documentation

- [CONFIG.md](CONFIG.md)
- [COMMANDS.md](COMMANDS.md)
- [MCP_SETUP.md](MCP_SETUP.md)
- [PACKAGES.md](PACKAGES.md)
- [Architecture decision](docs/adr/0001-architecture.md) (Japanese)

## Security

PineShell runs commands with your own permissions and is not a sandbox. See [SECURITY.md](SECURITY.md).

## License

PineShell is released under the [MIT License](LICENSE). The installer also contains third-party components under their own licenses. They are listed in `licenses/THIRD-PARTY-NOTICES.txt` in the installation folder.
