#Requires -Version 7.0
<#
.SYNOPSIS
    Builds per-user Setup.exe (Inno) and MSI (WiX) from the single-file publish.

.DESCRIPTION
    Expects artifacts/singlefile/QuickProxy.App.exe (run publish-singlefile.ps1
    first). Produces:
      artifacts/setup/QuickProxy-Setup-1.0.1.exe
      artifacts/msi/QuickProxy-1.0.1-x64.msi
    Installs default to %LOCALAPPDATA%\Programs\QuickProxy so config stays writable.

.EXAMPLE
    pwsh -NoProfile -File scripts/publish-singlefile.ps1
    pwsh -NoProfile -File scripts/publish-installers.ps1
#>
[CmdletBinding()]
param(
    [string]$Version = '1.0.1',
    [string]$SingleFileDirectory = 'artifacts/singlefile',
    [string]$SetupOutputDirectory = 'artifacts/setup',
    [string]$MsiOutputDirectory = 'artifacts/msi'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$env:DOTNET_NOLOGO = '1'

$repoRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))

function Resolve-RepoPath([string]$Path) {
    if ([IO.Path]::IsPathRooted($Path)) {
        return [IO.Path]::GetFullPath($Path)
    }
    return [IO.Path]::GetFullPath((Join-Path $repoRoot $Path))
}

function Write-Step([string]$Message) {
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Find-Iscc {
    $cmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($cmd) {
        return $cmd.Source
    }

    $candidates = @(
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 7\ISCC.exe"
    )
    foreach ($path in $candidates) {
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            return $path
        }
    }

    throw 'Inno Setup compiler (ISCC.exe) not found. Install JRSoftware.InnoSetup via winget.'
}

function Find-Wix {
    $cmd = Get-Command wix -ErrorAction SilentlyContinue
    if ($cmd) {
        return $cmd.Source
    }

    throw 'WiX CLI (wix) not found. Install WiXToolset.WiXCLI via winget or: dotnet tool install -g wix'
}

$singleFilePath = Resolve-RepoPath $SingleFileDirectory
$setupOut = Resolve-RepoPath $SetupOutputDirectory
$msiOut = Resolve-RepoPath $MsiOutputDirectory
$exePath = Join-Path $singleFilePath 'QuickProxy.App.exe'
$issPath = Join-Path $repoRoot 'packaging/QuickProxy.iss'
$wxsPath = Join-Path $repoRoot 'packaging/QuickProxy.wxs'

if (-not (Test-Path -LiteralPath $exePath -PathType Leaf)) {
    throw "Missing single-file exe: $exePath (run scripts/publish-singlefile.ps1 first)"
}

New-Item -ItemType Directory -Path $setupOut -Force | Out-Null
New-Item -ItemType Directory -Path $msiOut -Force | Out-Null

Write-Step 'Compiling Setup.exe with Inno Setup'
$iscc = Find-Iscc
& $iscc `
    "/DMyAppVersion=$Version" `
    "/DSourceDir=$singleFilePath" `
    "/DOutputDir=$setupOut" `
    $issPath
if ($LASTEXITCODE -ne 0) {
    throw "ISCC failed with exit code $LASTEXITCODE"
}

$setupExe = Join-Path $setupOut "QuickProxy-Setup-$Version.exe"
if (-not (Test-Path -LiteralPath $setupExe -PathType Leaf)) {
    throw "Setup.exe was not produced at $setupExe"
}

Write-Step 'Building MSI with WiX'
$wix = Find-Wix
$msiPath = Join-Path $msiOut "QuickProxy-$Version-x64.msi"
Push-Location (Join-Path $repoRoot 'packaging')
try {
    & $wix eula accept wix7 | Out-Null
    & $wix build .\QuickProxy.wxs -arch x64 -o $msiPath --acceptEula wix7 --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "wix build failed with exit code $LASTEXITCODE"
    }
}
finally {
    Pop-Location
}

if (-not (Test-Path -LiteralPath $msiPath -PathType Leaf)) {
    throw "MSI was not produced at $msiPath"
}

$setupHash = (Get-FileHash -LiteralPath $setupExe -Algorithm SHA256).Hash
$msiHash = (Get-FileHash -LiteralPath $msiPath -Algorithm SHA256).Hash
Set-Content -LiteralPath ($setupExe + '.sha256') -Value "$setupHash  $(Split-Path $setupExe -Leaf)" -NoNewline -Encoding ascii
Set-Content -LiteralPath ($msiPath + '.sha256') -Value "$msiHash  $(Split-Path $msiPath -Leaf)" -NoNewline -Encoding ascii

Write-Host ''
Write-Host 'Installer artifacts ready'
Write-Host ("  Setup     {0}" -f $setupExe)
Write-Host ("  Setup SHA {0}" -f $setupHash)
Write-Host ("  MSI       {0}" -f $msiPath)
Write-Host ("  MSI SHA   {0}" -f $msiHash)

[pscustomobject]@{
    SetupPath = $setupExe
    SetupSha256 = $setupHash
    MsiPath = $msiPath
    MsiSha256 = $msiHash
}
