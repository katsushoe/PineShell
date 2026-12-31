# Changelog

[日本語](CHANGELOG.ja.md)

## 0.2.0 (unreleased)

- Added: the menu of the tray icon can add PineShell to Claude Code and Codex, update the entry and remove it.
- Changed: the title of the session list shows the version of PineShell.

## 0.1.0 (2027-01-01)

First release under the name PineShell.

- Changed: the product is now called `PineShell` instead of `ShellGate`. The programs, the `pineshell` command, the environment variables, the data folder and the MCP server name change as well. `ShellGate` does not update to `PineShell` automatically. Follow the [migration steps](README.md#moving-from-shellgate).
- Fixed: the server could stop responding for several seconds while a spare worker was starting.
- Fixed: `pineshell stop` returned an error when the server was already stopped. It now succeeds with `"state": "stopped"`.

## 0.1.0.0 (2026-12-31)

First release, under the product name `ShellGate`.

- MCP server that keeps PowerShell 7 running. Each AI session has its own process, folder and variables.
- Every command is recorded with its folders, output, exit code, time and duration. Known forms of secrets are masked.
- Deletions are limited to the folders in `delete_roots`. No folder is allowed by default.
- `shellgate` command to control the server, register automatic start and add ShellGate to Claude Code and Codex.
- Log viewer that stays in the notification area and controls the server.
- MSI installer for one user account. It requires PowerShell 7.6 or later, which is not included.
- Automatic updates from GitHub Releases.
