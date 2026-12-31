# PineShell

[English](README.md)

PineShellは、PowerShell 7を起動したままにして、AIがコマンドごとに `pwsh` を起動する待ち時間をなくします。Windows用のMCPサーバと、トレイに常駐するログ閲覧アプリで構成します。

- AIのセッションごとに別のプロセスで動きます。現在のフォルダー、変数、環境変数はセッション間で共有しません。
- すべてのコマンドについて、フォルダー、出力、終了コード、時刻、所要時間を記録します。
- 削除できる場所を、許可したフォルダーに限ります。

## Performance

![作業1回の合計時間。コマンドごとにpwshを起動した場合は、1コマンドで1.6秒、3コマンドで4.1秒、5コマンドで7.6秒、10コマンドで15.8秒。PineShellは0.2秒、3.7秒、3.8秒、3.8秒。](docs/images/task-time.ja.svg)

1回の作業で実行するコマンドが多いほど、短縮できる時間が増えます。この計測では、10コマンドの作業が15.8秒から3.8秒になりました。1コマンドの中央値は、`pwsh` の起動が1,491ms、PineShellが27msです。

- セッションを開始した直後は、1つのコマンドに数秒かかることがあります。次のセッションのために、予備のプロセスを起動するためです。合計時間には、この遅れも含みます。
- 結果はPCと負荷によって変わります。自分のPCで測るには、サーバを起動して `./scripts/Measure-PineShell.ps1 -DataDirectory <データフォルダー>` を実行します。

## Getting Started

1. PowerShell 7.6以降を入れ、Installationの手順でPineShellをインストールします。
2. `pineshell start` を実行します。
3. AIクライアントにサーバを登録します。[MCP_SETUP.ja.md](MCP_SETUP.ja.md) を参照してください。
4. `PineShell.Viewer.exe` を開くと、ログの確認とサーバの操作ができます。

## Installation

### Installer

[GitHub Releases](https://github.com/katsushoe/PineShell/releases/latest) から `PineShell-<版>-win-x64.msi` をダウンロードし、実行します。

- 利用者のアカウントだけにインストールします。.NETランタイムは同梱しています。PowerShell 7.6以降は同梱していないため、別に入れてください。管理者の権限は、権限が必要なフォルダーを選んだ場合を除いて不要です。
- 既定のインストール先は `%LOCALAPPDATA%\Programs\PineShell` です。最初の画面か、`msiexec /i <msi> INSTALLFOLDER=<フォルダー>` で変更できます。更新では同じ場所を使います。
- `pineshell` を `PATH` に加え、スタートメニューに登録します。自動起動は既定で登録します。`PINESHELL_STARTUP=0` を付けると登録しません。更新では、今の設定を変えません。
- 起動中のPineShellは、先に終了させます。開いているセッションと、実行中のコマンドも終了します。
- 既定の `%LOCALAPPDATA%` 以外にインストールした場合は、更新や修復が途中で失敗しても、前の状態には戻りません。もう一度インストールしてください。設定とログは残ります。
- `/qn` を付けた場合は、インストール後に起動しません。`pineshell start` を実行してください。
- 設定、トークン、ログは、更新や削除をしてもデータフォルダーに残ります。削除する前に `pineshell unconfigure <AI>` を実行し、AIクライアントの登録を解除してください。
- 署名していないため、Windowsが警告を表示することがあります。

### ShellGateからの移行

PineShellの以前の名前は `ShellGate` です。別の製品としてインストールされるため、自動では更新されません。先にShellGateを削除してください。

1. `shellgate unconfigure <AI>` を、登録したAIクライアントごとに実行します。
2. Windowsの設定の「インストールされているアプリ」で、ShellGateをアンインストールします。
3. 設定を引き継ぐ場合は、`%LOCALAPPDATA%\PineShell` フォルダーを作り、`%LOCALAPPDATA%\ShellGate\config.json` をコピーします。
4. PineShellをインストールし、`pineshell configure <AI>` を実行して、AIクライアントを再起動します。

以前のログは `%LOCALAPPDATA%\ShellGate` に残ります。AIへの指示文に `ShellGate` と書いている場合は、`PineShell` に直してください。

### 更新

トレイアイコンは、起動の約1分後と、その後24時間ごとに、GitHub Releasesで新しい正式版を確認します。新しい版があればMSIを取得し、SHA-256を照合してからインストールします。

- 開いているセッションがある間と、ログ画面を開いている間は更新しません。閉じられるまで待ちます。
- 更新中はPineShellを終了し、終わると元の状態で起動し直します。結果は通知で知らせます。
- 失敗した版は、自動では再び試しません。詳細はデータフォルダーの `logs/update.log` にあります。
- すぐに更新する場合は、右クリックメニューの「更新を確認」を選びます。確認画面で「OK」を押すと、セッションを開いていても更新します。
- 自動更新を止める場合は、右クリックメニューの「自動で更新」のチェックを外します。
- MSIでインストールした場合だけ使えます。

### Binary Archive

まだ提供していません。

### Source Build

.NET SDK 10.0.301以降とPowerShell 7.6以降が必要です。

```powershell
dotnet test PineShell.slnx
./scripts/Publish-PineShell.ps1 -OutputPath <folder>
```

インストーラーを作るには、次のコマンドを実行します。`artifacts/installer` に `PineShell-<版>-win-x64.msi` ができます。

```powershell
./scripts/Build-Installer.ps1
```

## Configuration

設定は、初回起動時に作成される `config.json` に保存します。[CONFIG.ja.md](CONFIG.ja.md) を参照してください。`delete_roots` を設定するまで、削除はどのフォルダーでも許可しません。

## Usage

`pineshell register` を実行すると、サインイン時にサーバとトレイアイコンが起動します。すべてのコマンドとMCPツールは [COMMANDS.ja.md](COMMANDS.ja.md) にあります。

ログ画面では、セッションを選んで「ログ参照」を押すと、そのログが別ウィンドウで開きます。

`PineShell.Viewer.exe` はトレイに常駐し、サーバの状態をアイコンで示します。ウィンドウを閉じても、アイコンは残ります。

- ダブルクリックすると、セッション一覧を開きます。
- 右クリックすると、サーバの起動、停止、一時停止、再開と、自動起動の切り替えができます。
- 右クリックの「AIに登録（MCPサーバ）」から、Claude CodeとCodexに登録できます。登録済みのAIにはチェックが付きます。チェックが付いたAIを選ぶと、登録し直すか、解除できます。
- 右クリックの「終了」は、このアプリだけを終了します。サーバは止まりません。

### AIへの指示文

サーバを登録しただけでは、AIがPowerShellの実行に必ずPineShellを使うとは限りません。次の文を、AIクライアントの指示ファイル（Claude Codeは `CLAUDE.md`、Codexは `AGENTS.md` など）に追加してください。

```markdown
- Run PowerShell via PineShell MCP instead of starting `pwsh` when expecting 3+ commands. Use the built-in shell for one-off commands, Bash/POSIX, interactive or background jobs, or if PineShell is unavailable.
  - `shell_open` once per task with absolute `cwd`, reuse its `session_id`, `shell_close` when finished. Each agent/subagent opens its own session. Never use others’ sessions.
  - Do not start `pwsh` inside a session. If `state` is `running`, wait with `shell_output`, never rerun. Set `timeout_seconds` for commands over 120 seconds.
  - Same approval rules as the built-in shell. Never use PineShell to bypass a denial or sandbox, nor another route to bypass its deletion block.
```

セッションの開始にも負荷がかかるため、1回だけのコマンドはPineShellを使わないほうが軽く済みます。`default_timeout_seconds` を変えた場合は、120をその値に置き換えてください。

## Documentation

- [CONFIG.ja.md](CONFIG.ja.md)
- [COMMANDS.ja.md](COMMANDS.ja.md)
- [MCP_SETUP.ja.md](MCP_SETUP.ja.md)
- [PACKAGES.md](PACKAGES.md)
- [構成の設計判断](docs/adr/0001-architecture.md)

## Security

PineShellは利用者自身の権限でコマンドを実行します。サンドボックスではありません。[SECURITY.md](SECURITY.md)（英語）を参照してください。

## License

[MITライセンス](LICENSE) で提供します。インストーラーには、それぞれのライセンスに従う外部の部品も含みます。一覧は、インストール先の `licenses/THIRD-PARTY-NOTICES.txt` にあります。
