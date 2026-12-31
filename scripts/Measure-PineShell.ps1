#Requires -Version 7
<#
.SYNOPSIS
毎回のpwsh起動とPineShell経由の所要時間を比べ、同時利用時に状態が混ざらないことを確認します。
.DESCRIPTION
起動済みのサーバへ接続します。先に pineshell start を実行してください。
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $DataDirectory,
    [int] $Trials = 5,
    [int] $Commands = 10,
    [int] $Sessions = 4
)

$ErrorActionPreference = 'Stop'
$port = (Get-Content (Join-Path $DataDirectory 'config.json') -Raw | ConvertFrom-Json).port
$headers = @{
    Authorization = 'Bearer ' + (Get-Content (Join-Path $DataDirectory 'token') -Raw).Trim()
    Accept        = 'application/json, text/event-stream'
}
$client = {
    param($Port, $Headers, $Tool, $Arguments)
    $body = @{ jsonrpc = '2.0'; id = 1; method = 'tools/call'; params = @{ name = $Tool; arguments = $Arguments } } | ConvertTo-Json -Depth 5
    $response = Invoke-WebRequest "http://127.0.0.1:$Port/mcp" -Method Post -Headers $Headers -Body $body -ContentType 'application/json'
    $text = $response.Content -is [byte[]] ? [Text.Encoding]::UTF8.GetString($response.Content) : $response.Content
    $json = ($text -split "`n" | Where-Object { $_ -like 'data:*' } | Select-Object -Last 1) -replace '^data:\s*'
    $reply = ($json ? $json : $text) | ConvertFrom-Json
    if ($reply.error -or $reply.result.isError) { throw ($reply | ConvertTo-Json -Depth 9) }
    $reply.result.structuredContent
}

function Get-Summary([string] $Name, [double[]] $Values) {
    $sorted = $Values | Sort-Object
    [pscustomobject]@{
        対象     = $Name
        回数     = $sorted.Count
        中央値ms = [math]::Round($sorted[[int][math]::Floor(($sorted.Count - 1) / 2)], 1)
        最小ms   = [math]::Round($sorted[0], 1)
        最大ms   = [math]::Round($sorted[-1], 1)
    }
}

function Measure-Pwsh {
    1..$Commands | ForEach-Object { (Measure-Command { pwsh -NoProfile -Command '1 + 1' }).TotalMilliseconds }
}

function Measure-Gate {
    $open = Measure-Command { $script:session = & $client $port $headers 'shell_open' @{ client_name = 'measure'; cwd = $PSScriptRoot } }
    $runs = 1..$Commands | ForEach-Object {
        (Measure-Command { & $client $port $headers 'shell_run' @{ session_id = $session.session_id; command = '1 + 1' } }).TotalMilliseconds
    }
    $close = Measure-Command { & $client $port $headers 'shell_close' @{ session_id = $session.session_id } }
    [pscustomobject]@{ Runs = $runs; OpenClose = $open.TotalMilliseconds + $close.TotalMilliseconds }
}

# PCの負荷の変化が片方だけに影響しないよう、交互に測り、順番も毎回入れ替えます。
$results = foreach ($trial in 1..$Trials) {
    # 予備のワーカーがそろうのを待ちます。
    Start-Sleep -Seconds 5
    if ($trial % 2) { $pwsh = Measure-Pwsh; $gate = Measure-Gate } else { $gate = Measure-Gate; $pwsh = Measure-Pwsh }
    [pscustomobject]@{ Pwsh = $pwsh; Gate = $gate.Runs; OpenClose = $gate.OpenClose }
}
Get-Summary '1コマンド: pwshを毎回起動' $results.Pwsh
Get-Summary '1コマンド: PineShell（shell_run）' $results.Gate
Get-Summary 'セッションの開始と終了: PineShell' $results.OpenClose
foreach ($count in 1, 3, 5, 10, 20 | Where-Object { $_ -le $Commands }) {
    Get-Summary "作業全体（${count}コマンド）: pwshを毎回起動" @($results | ForEach-Object { ($_.Pwsh | Select-Object -First $count | Measure-Object -Sum).Sum })
    Get-Summary "作業全体（${count}コマンド）: PineShell" @($results | ForEach-Object { $_.OpenClose + ($_.Gate | Select-Object -First $count | Measure-Object -Sum).Sum })
}

$clientText = $client.ToString()
$mixed = 1..$Sessions | ForEach-Object -ThrottleLimit $Sessions -Parallel {
    $call = [scriptblock]::Create($using:clientText)
    $opened = & $call $using:port $using:headers 'shell_open' @{ client_name = "measure $_"; cwd = $using:PSScriptRoot }
    $id = @{ session_id = $opened.session_id }
    $null = & $call $using:port $using:headers 'shell_run' ($id + @{ command = "`$n = $_; `$env:SG_MEASURE = $_; `$sum = 0" })
    foreach ($i in 1..10) {
        $result = & $call $using:port $using:headers 'shell_run' ($id + @{ command = "`$sum += `$n; `"`$n `$env:SG_MEASURE `$sum`"" })
        if ($result.output -ne "$_ $_ $($_ * $i)") { "session ${_}: $($result.output)" }
    }
    $null = & $call $using:port $using:headers 'shell_close' $id
}
[pscustomobject]@{ 同時セッション = $Sessions; 実行回数 = $Sessions * 10; 状態の混在 = @($mixed).Count }
$mixed
