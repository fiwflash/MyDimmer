[CmdletBinding()]
param(
    [string]$InstallDir = '',
    [switch]$RemoveSettings,
    [switch]$Quiet
)

$ErrorActionPreference = 'Stop'

function Write-Step([string]$Message) {
    if (-not $Quiet) { Write-Host $Message }
}

if ([string]::IsNullOrWhiteSpace($InstallDir)) { $InstallDir = $PSScriptRoot }
if ([string]::IsNullOrWhiteSpace($InstallDir)) { throw 'Install directory could not be determined. Pass -InstallDir explicitly.' }
$InstallDir = [IO.Path]::GetFullPath($InstallDir).TrimEnd('\')
$appExe = Join-Path $InstallDir 'MyDimmer.exe'
$cliExe = Join-Path $InstallDir 'MyDimmer.Cli.exe'

if (Get-Process -Name MyDimmer -ErrorAction SilentlyContinue) {
    Write-Step 'Stopping running MyDimmer...'
    if (Test-Path -LiteralPath $cliExe) {
        try { & $cliExe --exit-app --timeout 2000 2>$null | Out-Null } catch { }
    }
    $deadline = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $deadline -and (Get-Process -Name MyDimmer -ErrorAction SilentlyContinue)) {
        Start-Sleep -Milliseconds 200
    }
    Get-Process -Name MyDimmer -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 400
}

$shell = New-Object -ComObject WScript.Shell
function Remove-AppShortcut([string]$LinkPath, [string]$ExpectedTarget) {
    if (-not (Test-Path -LiteralPath $LinkPath)) { return }
    $remove = $false
    try {
        $shortcut = $shell.CreateShortcut($LinkPath)
        if ([string]::IsNullOrWhiteSpace($shortcut.TargetPath) -or $shortcut.TargetPath -ieq $ExpectedTarget) { $remove = $true }
    }
    catch {
        $remove = $true
    }
    if ($remove) {
        Remove-Item -LiteralPath $LinkPath -Force -ErrorAction SilentlyContinue
        Write-Step "Removed shortcut: $LinkPath"
    }
}

$programsDir = [Environment]::GetFolderPath('Programs')
Remove-AppShortcut (Join-Path $programsDir 'MyDimmer.lnk') $appExe
$desktopDir = [Environment]::GetFolderPath('Desktop')
Remove-AppShortcut (Join-Path $desktopDir 'MyDimmer.lnk') $appExe

$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\MyDimmer'
if (Test-Path $uninstallKey) {
    Remove-Item -Path $uninstallKey -Recurse -Force
    Write-Step 'Removed Settings > Apps registration.'
}

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$runValue = (Get-ItemProperty -Path $runKey -Name MyDimmer -ErrorAction SilentlyContinue).MyDimmer
if ($runValue) {
    $runPath = ([string]$runValue).Trim('"')
    if ($runPath.StartsWith($InstallDir, [System.StringComparison]::OrdinalIgnoreCase)) {
        Remove-ItemProperty -Path $runKey -Name MyDimmer -ErrorAction SilentlyContinue
        Write-Step 'Removed Start with Windows entry.'
    }
}

if (Test-Path -LiteralPath $InstallDir) {
    if ($InstallDir.Length -le 3 -or $InstallDir -ieq $env:USERPROFILE -or $InstallDir -ieq $env:LOCALAPPDATA -or $InstallDir -ieq $env:APPDATA -or $InstallDir -ieq $env:SystemRoot) {
        throw "Refusing to remove unsafe directory: $InstallDir"
    }
    $cwd = (Get-Location).ProviderPath
    if ($cwd -and $cwd.StartsWith($InstallDir, [System.StringComparison]::OrdinalIgnoreCase)) {
        Set-Location $env:TEMP
    }
    for ($attempt = 0; $attempt -lt 5; $attempt++) {
        try {
            Remove-Item -LiteralPath $InstallDir -Recurse -Force -ErrorAction Stop
            break
        }
        catch {
            if ($attempt -eq 4) { throw }
            Start-Sleep -Milliseconds 500
        }
    }
    Write-Step "Removed install directory: $InstallDir"
}

if ($RemoveSettings) {
    $settingsDir = Join-Path $env:LOCALAPPDATA 'MyDimmer'
    if (Test-Path -LiteralPath $settingsDir) {
        Remove-Item -LiteralPath $settingsDir -Recurse -Force
        Write-Step "Removed settings directory: $settingsDir"
    }
}
else {
    $settingsDir = Join-Path $env:LOCALAPPDATA 'MyDimmer'
    if (Test-Path -LiteralPath $settingsDir) {
        Write-Step "Kept settings in $settingsDir (use -RemoveSettings to delete them)."
    }
}

Write-Step 'MyDimmer uninstalled.'
