#Requires -Version 7.0
<#
.SYNOPSIS
    Publishes a self-contained single-file win-x64 QuickProxy executable.

.DESCRIPTION
    Builds Release, publishes one QuickProxy.App.exe (native libraries bundled
    for self-extract), copies README / third-party notices beside it, and writes
    SHA-256 next to the artifact under artifacts/singlefile/.

.EXAMPLE
    pwsh -NoProfile -File scripts/publish-singlefile.ps1
#>
[CmdletBinding()]
param(
    [string]$OutputDirectory = 'artifacts/singlefile'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

$repoRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$appProject = Join-Path $repoRoot 'src/QuickProxy.App/QuickProxy.App.csproj'
$readmePath = Join-Path $repoRoot 'README.md'
$noticesPath = Join-Path $repoRoot 'THIRD-PARTY-NOTICES.md'
$outputPath = if ([IO.Path]::IsPathRooted($OutputDirectory)) {
    [IO.Path]::GetFullPath($OutputDirectory)
} else {
    [IO.Path]::GetFullPath((Join-Path $repoRoot $OutputDirectory))
}

function Write-Step([string]$Message) {
    Write-Host "==> $Message" -ForegroundColor Cyan
}

Write-Step 'dotnet publish (win-x64, self-contained, single-file)'
if (Test-Path -LiteralPath $outputPath) {
    Remove-Item -LiteralPath $outputPath -Recurse -Force
}
New-Item -ItemType Directory -Path $outputPath -Force | Out-Null

& dotnet publish $appProject `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:PublishTrimmed=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -p:IncludeSourceRevisionInInformationalVersion=false `
    -o $outputPath `
    --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$exePath = Join-Path $outputPath 'QuickProxy.App.exe'
if (-not (Test-Path -LiteralPath $exePath -PathType Leaf)) {
    throw "Single-file publish did not produce QuickProxy.App.exe in $outputPath"
}

Copy-Item -LiteralPath $readmePath -Destination (Join-Path $outputPath 'README.md') -Force
Copy-Item -LiteralPath $noticesPath -Destination (Join-Path $outputPath 'THIRD-PARTY-NOTICES.md') -Force

$hash = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash
$hashPath = Join-Path $outputPath 'QuickProxy.App.exe.sha256'
Set-Content -LiteralPath $hashPath -Value "$hash  QuickProxy.App.exe" -NoNewline -Encoding ascii

$exe = Get-Item -LiteralPath $exePath
Write-Host ''
Write-Host 'Single-file artifact ready'
Write-Host ("  EXE       {0}" -f $exe.FullName)
Write-Host ("  Size      {0:N0} bytes ({1:N1} MB)" -f $exe.Length, ($exe.Length / 1MB))
Write-Host ("  SHA-256   {0}" -f $hash)
Write-Host '  Config    quickproxy.json beside QuickProxy.App.exe (writable folder)'

[pscustomobject]@{
    ExePath = $exe.FullName
    Bytes   = $exe.Length
    Sha256  = $hash
    OutputDirectory = $outputPath
}
