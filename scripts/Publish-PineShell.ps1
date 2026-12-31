#Requires -Version 7
<#
.SYNOPSIS
PineShellの実行ファイルを1つのフォルダーへ発行します。
#>
[CmdletBinding()]
param(
    [string] $OutputPath = (Join-Path $PSScriptRoot '..' 'artifacts' 'publish'),
    # .NETランタイムを同梱します。インストーラー用です。ワーカーは利用者のpwshの中で動くため、対象外です。
    [switch] $SelfContained,
    # 同梱するランタイムの版です。リリースのたびに、10.0系の最新へ上げます。
    [ValidatePattern('^10\.0\.\d+$')] [string] $RuntimeVersion = '10.0.16'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$source = Join-Path $PSScriptRoot '..' 'src'
$targets = [ordered]@{
    'PineShell.Server' = $OutputPath
    'PineShell.Cli'    = $OutputPath
    'PineShell.Viewer' = $OutputPath
    'PineShell.Worker' = Join-Path $OutputPath 'worker'
}

# アプリごとに発行してから、1つのフォルダーへまとめます。
# 同じ名前のファイルはアプリによって版が違うため、.NETと同じく、アセンブリの版、ファイルの版の順に新しいものを残します。
function Get-FileRank([IO.FileInfo] $File) {
    $assembly = try { [Reflection.AssemblyName]::GetAssemblyName($File.FullName).Version } catch [BadImageFormatException] { [version]'0.0' }
    $info = $File.VersionInfo
    [ValueTuple]::Create($assembly, [version]::new($info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart, $info.FilePrivatePart))
}

function Merge-Folder([string] $Source, [string] $Destination) {
    foreach ($file in Get-ChildItem -LiteralPath $Source -File -Recurse) {
        $target = Join-Path $Destination ([IO.Path]::GetRelativePath($Source, $file.FullName))
        if ($merged.Contains($target) -and ([IComparable](Get-FileRank $file)).CompareTo((Get-FileRank (Get-Item -LiteralPath $target))) -le 0) { continue }
        $null = New-Item -ItemType Directory -Path (Split-Path $target) -Force
        Copy-Item -LiteralPath $file.FullName -Destination $target -Force
        $null = $merged.Add($target)
    }
}

$options = $SelfContained ? @('--runtime', 'win-x64', '--self-contained', "-p:RuntimeFrameworkVersion=$RuntimeVersion") : @()
$staging = Join-Path ([IO.Path]::GetTempPath()) "pineshell-publish-$([guid]::NewGuid().ToString('N'))"
$merged = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
try {
    foreach ($name in $targets.Keys) {
        $folder = Join-Path $staging $name
        dotnet publish (Join-Path $source $name) --configuration Release --output $folder --verbosity quiet --nologo @($name -eq 'PineShell.Worker' ? @() : $options)
        Merge-Folder $folder $targets[$name]
    }
}
finally {
    Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction Ignore
}

foreach ($file in 'PineShell.Server.exe', 'pineshell.exe', 'PineShell.Viewer.exe', 'worker/PineShell.Worker.dll') {
    Get-Item (Join-Path $OutputPath $file) | Select-Object FullName, @{ Name = 'Version'; Expression = { $_.VersionInfo.FileVersion } }
}
