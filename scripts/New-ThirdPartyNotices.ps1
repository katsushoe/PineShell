#Requires -Version 7
<#
.SYNOPSIS
発行したファイルに含まれる外部の部品を調べ、ライセンスの一覧と全文を1つのフォルダーへまとめます。
.DESCRIPTION
発行先の *.deps.json から部品を集め、NuGetのパッケージにあるライセンス情報を使います。ライセンスを特定できない部品がある場合は失敗します。
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PublishPath,
    [Parameter(Mandatory)] [string] $OutputPath
)

$ErrorActionPreference = 'Stop'
$standardTexts = Join-Path $PSScriptRoot '..' 'installer' 'licenses'
$packageRoot = $env:NUGET_PACKAGES ? $env:NUGET_PACKAGES : (Join-Path $HOME '.nuget' 'packages')
$null = New-Item -ItemType Directory -Path $OutputPath -Force

# 実行時のファイルを持つ部品だけを対象にします。
$packages = foreach ($file in Get-ChildItem -LiteralPath $PublishPath -Filter '*.deps.json' -Recurse) {
    $deps = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json -AsHashtable
    $target = $deps.targets[$deps.runtimeTarget.name]
    foreach ($id in $deps.libraries.Keys) {
        $assets = $target[$id]
        if ($deps.libraries[$id].type -ne 'project' -and ($assets.runtime -or $assets.native -or $assets.resources -or $assets.runtimeTargets)) { $id }
    }
}

$written = @{}
$lines = foreach ($id in $packages | Sort-Object -Unique) {
    $name, $version = ($id -replace '^runtimepack\.', '') -split '/'
    $folder = Join-Path $packageRoot $name.ToLowerInvariant() $version.ToLowerInvariant()
    $metadata = ([xml](Get-Content -LiteralPath (Get-ChildItem -LiteralPath $folder -Filter '*.nuspec').FullName -Raw)).package.metadata
    $texts = @(Get-ChildItem -LiteralPath $folder -File | Where-Object Name -Match 'licen[sc]e|notice')
    $license = $metadata.license.type -eq 'expression' ? $metadata.license.'#text' : 'See the license file'
    $files = @(foreach ($text in $texts) {
        # 同じ内容の文書は1つだけ置きます。
        $hash = (Get-FileHash -LiteralPath $text.FullName).Hash
        if (-not $written.ContainsKey($hash)) {
            $written[$hash] = "$name.$($text.Name)"
            Copy-Item -LiteralPath $text.FullName -Destination (Join-Path $OutputPath $written[$hash])
        }
        $written[$hash]
    })
    if ($metadata.license.type -eq 'expression') {
        $standard = Join-Path $standardTexts "$license.txt"
        if (-not (Test-Path -LiteralPath $standard)) { throw "No license text for $license ($id). Add it to installer/licenses." }
        Copy-Item -LiteralPath $standard -Destination $OutputPath
        $files = @("$license.txt") + $files
    }
    elseif (-not ($texts.Name -match 'licen[sc]e')) { throw "The license of $id could not be identified." }
    else { Write-Warning "$id has its own license terms. Check that they allow distribution: $($files -join ', ')" }

    "$name $version"
    "  License: $license"
    "  Copyright: $($metadata.copyright ? $metadata.copyright : $metadata.authors)"
    if ($metadata.projectUrl) { "  Project: $($metadata.projectUrl)" }
    "  Files: $($files -join ', ')"
    ''
}

@('PineShell includes the following third-party components.', 'The license texts and notices are in this folder.', '') + $lines |
    Set-Content -LiteralPath (Join-Path $OutputPath 'THIRD-PARTY-NOTICES.txt') -Encoding utf8
