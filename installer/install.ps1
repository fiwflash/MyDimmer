[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\MyDimmer'),
    [switch]$DesktopShortcut,
    [switch]$NoDesktopShortcut,
    [switch]$NoLaunch,
    [switch]$Quiet
)

$ErrorActionPreference = 'Stop'

function Write-Step([string]$Message) {
    if (-not $Quiet) { Write-Host $Message }
}

$sourceDir = [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
$srcApp = Join-Path $sourceDir 'MyDimmer.exe'
$srcCli = Join-Path $sourceDir 'MyDimmer.Cli.exe'
$srcUninstall = Join-Path $sourceDir 'uninstall.ps1'
if (-not (Test-Path -LiteralPath $srcApp) -or -not (Test-Path -LiteralPath $srcCli) -or -not (Test-Path -LiteralPath $srcUninstall)) {
    throw 'MyDimmer.exe, MyDimmer.Cli.exe, and uninstall.ps1 must be next to install.ps1. Run installer\build-installer.ps1 first, then run install.ps1 from dist\MyDimmer (or an extracted zip).'
}

$InstallDir = [IO.Path]::GetFullPath($InstallDir).TrimEnd('\')
if ($InstallDir.Length -le 3 -or $InstallDir -ieq $env:USERPROFILE -or $InstallDir -ieq $env:LOCALAPPDATA -or $InstallDir -ieq $env:APPDATA -or $InstallDir -ieq $env:SystemRoot) {
    throw "Refusing to install into unsafe directory: $InstallDir"
}

if (Get-Process -Name MyDimmer -ErrorAction SilentlyContinue) {
    Write-Step 'Stopping running MyDimmer...'
    try { & $srcCli --exit-app --timeout 2000 2>$null | Out-Null } catch { }
    $deadline = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $deadline -and (Get-Process -Name MyDimmer -ErrorAction SilentlyContinue)) {
        Start-Sleep -Milliseconds 200
    }
    Get-Process -Name MyDimmer -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 400
}

$sameDirectory = ($InstallDir -ieq $sourceDir)
if (-not $sameDirectory) {
    Write-Step "Installing to $InstallDir"
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
    foreach ($name in @('MyDimmer.exe', 'MyDimmer.Cli.exe', 'MyDimmer.ico', 'uninstall.ps1', 'README.md')) {
        $from = Join-Path $sourceDir $name
        if (Test-Path -LiteralPath $from) {
            Copy-Item -LiteralPath $from -Destination (Join-Path $InstallDir $name) -Force
        }
    }
}
else {
    Write-Step "Package is already in $InstallDir; skipping file copy."
}

$installedApp = Join-Path $InstallDir 'MyDimmer.exe'
$installedCli = Join-Path $InstallDir 'MyDimmer.Cli.exe'
$installedIco = Join-Path $InstallDir 'MyDimmer.ico'
$installedUninstall = Join-Path $InstallDir 'uninstall.ps1'
if (-not (Test-Path -LiteralPath $installedApp)) { throw "Install failed: $installedApp not found." }

$iconLocation = if (Test-Path -LiteralPath $installedIco) { "$installedIco,0" } else { "$installedApp,0" }
$shell = New-Object -ComObject WScript.Shell
$programsDir = [Environment]::GetFolderPath('Programs')
New-Item -ItemType Directory -Path $programsDir -Force | Out-Null
$startMenuLink = Join-Path $programsDir 'MyDimmer.lnk'
$shortcut = $shell.CreateShortcut($startMenuLink)
$shortcut.TargetPath = $installedApp
$shortcut.WorkingDirectory = $InstallDir
$shortcut.Description = 'MyDimmer display dimmer'
$shortcut.IconLocation = $iconLocation
$shortcut.Save()
Write-Step "Start Menu shortcut: $startMenuLink"

if (-not $NoDesktopShortcut) {
    $desktopDir = [Environment]::GetFolderPath('Desktop')
    $desktopLink = Join-Path $desktopDir 'MyDimmer.lnk'
    $shortcut = $shell.CreateShortcut($desktopLink)
    $shortcut.TargetPath = $installedApp
    $shortcut.WorkingDirectory = $InstallDir
    $shortcut.Description = 'MyDimmer display dimmer'
    $shortcut.IconLocation = $iconLocation
    $shortcut.Save()
    Write-Step "Desktop shortcut: $desktopLink"
}

$version = [string](Get-Item -LiteralPath $installedApp).VersionInfo.ProductVersion
if ($version -match '^(\d+\.\d+\.\d+)') { $version = $Matches[1] } elseif ([string]::IsNullOrWhiteSpace($version)) { $version = '1.0.0' }

$totalBytes = 0
Get-ChildItem -LiteralPath $InstallDir -File -Recurse -ErrorAction SilentlyContinue | ForEach-Object { $totalBytes += $_.Length }
$estimatedKb = [int][Math]::Ceiling($totalBytes / 1KB)

$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\MyDimmer'
New-Item -Path $uninstallKey -Force | Out-Null
$uninstallCommand = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + $installedUninstall + '"'
New-ItemProperty -Path $uninstallKey -Name DisplayName -Value 'MyDimmer' -PropertyType String -Force | Out-Null
New-ItemProperty -Path $uninstallKey -Name DisplayVersion -Value $version -PropertyType String -Force | Out-Null
New-ItemProperty -Path $uninstallKey -Name Publisher -Value 'MyDimmer' -PropertyType String -Force | Out-Null
New-ItemProperty -Path $uninstallKey -Name InstallLocation -Value $InstallDir -PropertyType String -Force | Out-Null
New-ItemProperty -Path $uninstallKey -Name DisplayIcon -Value $iconLocation -PropertyType String -Force | Out-Null
New-ItemProperty -Path $uninstallKey -Name UninstallString -Value $uninstallCommand -PropertyType String -Force | Out-Null
New-ItemProperty -Path $uninstallKey -Name QuietUninstallString -Value ($uninstallCommand + ' -Quiet') -PropertyType String -Force | Out-Null
New-ItemProperty -Path $uninstallKey -Name EstimatedSize -Value $estimatedKb -PropertyType DWord -Force | Out-Null
New-ItemProperty -Path $uninstallKey -Name NoModify -Value 1 -PropertyType DWord -Force | Out-Null
New-ItemProperty -Path $uninstallKey -Name NoRepair -Value 1 -PropertyType DWord -Force | Out-Null
Write-Step "Registered in Settings > Apps (HKCU Uninstall\MyDimmer), version $version."

if (-not $NoLaunch) {
    Start-Process -FilePath $installedApp -WorkingDirectory $InstallDir
    Write-Step 'MyDimmer launched.'
}

Write-Step ''
Write-Step "MyDimmer $version installed."
Write-Step "App      : $installedApp"
Write-Step "CLI      : $installedCli"
Write-Step "Uninstall: $installedUninstall"
Write-Step 'Settings are stored in %LOCALAPPDATA%\MyDimmer and are kept by uninstall unless -RemoveSettings is used.'
