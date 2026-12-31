# Security

## Supported Versions

Only the latest version is supported.

## Reporting a Vulnerability

Report vulnerabilities privately to the repository owner. Do not include real secrets in a report.

## Security Model

- PineShell runs any command that a connected client sends, with your Windows permissions. Connect only clients you trust.
- The server listens on `127.0.0.1` only. It rejects foreign `Host` and `Origin` headers and requires an access token on every endpoint except `/version`.
- The data folder is readable only by your account.
- The deletion limit prevents mistakes and is not a sandbox. It checks `Remove-Item` and its aliases, `cmd` deletions, and `[IO.File]::Delete` and `[IO.Directory]::Delete`. It does not check other programs such as `git clean` or a child `pwsh`, nor overwriting or moving files.

## Updates

- The tray icon contacts GitHub (`api.github.com`, and `github.com` with its download hosts) to look for new versions. It sends no credentials, only the PineShell version. Set `auto_update` to `false` to stop the automatic check.
- An update is installed only if it comes from the official repository and matches the SHA-256 digest published by GitHub. The installer is not signed, so this does not protect against a compromised repository account.

## Secrets Handling

- Known secret formats (common API tokens, JWTs, authorization values, URL passwords, private keys and values assigned to names such as `password` or `api_key`) are masked before a log entry is saved. Unknown formats are saved as they are.
- The response to the AI client is not masked.
- The access token is stored in the `token` file in the data folder. `pineshell configure` also copies it to the user environment variable `PINESHELL_TOKEN`, which programs running under your account can read. To replace the token, stop the server, delete the file, start the server again and run `pineshell configure <AI>`.

## User Responsibilities

- Keep `delete_roots` as narrow as possible.
- Do not print secrets in commands.
- Do not copy the data folder to a shared location.
