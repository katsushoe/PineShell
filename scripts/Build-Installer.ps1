#Requires -Version 7
<#
.SYNOPSIS
PineShellのMSIインストーラーを作ります。
#>
[CmdletBinding()]
param(
    [string] $OutputPath = (Join-Path $PSScriptRoot '..' 'artifacts' 'installer')
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$output = [IO.Path]::GetFullPath($OutputPath, $PWD.Path)
# 前回のファイルが混ざらないよう、毎回新しいフォルダーへ発行します。
$payload = Join-Path ([IO.Path]::GetTempPath()) "pineshell-payload-$([guid]::NewGuid().ToString('N'))"
try {
    $bin = Join-Path $payload 'bin'
    $licenses = Join-Path $payload 'licenses'
    $null = & (Join-Path $PSScriptRoot 'Publish-PineShell.ps1') -OutputPath $bin -SelfContained
    & (Join-Path $PSScriptRoot 'New-ThirdPartyNotices.ps1') -PublishPath $bin -OutputPath $licenses
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..' 'LICENSE') -Destination (Join-Path $licenses 'PineShell.LICENSE.txt')
    # MSIが更新、修復、削除の前に消すファイルの一覧です。インストール先からの相対パスで、一覧自身も含めます。
    $files = Get-ChildItem -LiteralPath $payload -Recurse -File |
        Where-Object { $_.Extension -ne '.pdb' -and $_.Name -notlike 'PineShell.*.xml' } |
        ForEach-Object { [IO.Path]::GetRelativePath($payload, $_.FullName) }
    if ($files -match '[^\x20-\x7E]') { throw 'ファイル名に使えるのはASCII文字だけです。' }
    Set-Content -LiteralPath (Join-Path $payload 'installed-files.txt') -Value (@($files) + 'installed-files.txt') -Encoding ascii
    dotnet build (Join-Path $PSScriptRoot '..' 'installer' 'PineShell.Installer.wixproj') --configuration Release --output $output "-p:Payload=$payload" --verbosity quiet --nologo
}
finally {
    Remove-Item -LiteralPath $payload -Recurse -Force -ErrorAction Ignore
}

Get-ChildItem -LiteralPath $output -Filter '*.msi' -Recurse | Get-FileHash -Algorithm SHA256
