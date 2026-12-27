[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$distRoot = Join-Path $root 'dist'
$stage = Join-Path $distRoot 'MyDimmer'
$appProj = Join-Path $root 'src\MyDimmer.App\MyDimmer.App.csproj'
$cliProj = Join-Path $root 'src\MyDimmer.Cli\MyDimmer.Cli.csproj'
$setupProj = Join-Path $root 'src\MyDimmer.Setup\MyDimmer.Setup.csproj'

if (Test-Path -LiteralPath $stage) {
    Remove-Item -LiteralPath $stage -Recurse -Force
}
New-Item -ItemType Directory -Path $stage -Force | Out-Null

$publishArgs = @(
    '-c', $Configuration,
    '-r', $Runtime,
    '--self-contained', 'true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true',
    '-p:DebugType=None',
    '-p:DebugSymbols=false',
    '-nologo'
)

Write-Host 'Publishing MyDimmer.App (self-contained single-file)...'
& dotnet publish $appProj @publishArgs '-o' $stage
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for MyDimmer.App (exit code $LASTEXITCODE)." }

Write-Host 'Publishing MyDimmer.Cli (self-contained single-file)...'
& dotnet publish $cliProj @publishArgs '-o' $stage
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for MyDimmer.Cli (exit code $LASTEXITCODE)." }

foreach ($name in @('install.ps1', 'uninstall.ps1', 'Install.cmd', 'Uninstall.cmd')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $stage -Force
}
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $stage -Force

$appExe = Join-Path $stage 'MyDimmer.exe'
$cliExe = Join-Path $stage 'MyDimmer.Cli.exe'
$appIco = Join-Path $stage 'MyDimmer.ico'
if (-not (Test-Path -LiteralPath $appExe)) { throw 'MyDimmer.exe was not produced.' }
if (-not (Test-Path -LiteralPath $cliExe)) { throw 'MyDimmer.Cli.exe was not produced.' }
if (-not (Test-Path -LiteralPath $appIco)) {
    Copy-Item -LiteralPath (Join-Path $root 'src\MyDimmer.App\Assets\MyDimmer.ico') -Destination $appIco -Force
}

$version = [string](Get-Item -LiteralPath $appExe).VersionInfo.ProductVersion
if ($version -match '^(\d+\.\d+\.\d+)') { $version = $Matches[1] } else { $version = '1.0.0' }

$zipPath = Join-Path $distRoot ("MyDimmer-{0}-{1}.zip" -f $version, $Runtime)
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
Compress-Archive -Path $stage -DestinationPath $zipPath -CompressionLevel Optimal

$buildTemp = Join-Path $distRoot '.setup-build'
if (Test-Path -LiteralPath $buildTemp) { Remove-Item -LiteralPath $buildTemp -Recurse -Force }
New-Item -ItemType Directory -Path $buildTemp -Force | Out-Null
$payloadZip = Join-Path $buildTemp 'payload.zip'
$payloadFiles = @(
    (Join-Path $stage 'MyDimmer.exe'),
    (Join-Path $stage 'MyDimmer.Cli.exe'),
    (Join-Path $stage 'MyDimmer.ico'),
    (Join-Path $stage 'uninstall.ps1'),
    (Join-Path $stage 'README.md')
)
Compress-Archive -LiteralPath $payloadFiles -DestinationPath $payloadZip -CompressionLevel Optimal

$setupStage = Join-Path $buildTemp 'setup'
Write-Host 'Publishing MyDimmer.Setup (self-contained single-file installer)...'
& dotnet publish $setupProj @publishArgs ("-p:PayloadZip={0}" -f $payloadZip) '-o' $setupStage
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for MyDimmer.Setup (exit code $LASTEXITCODE)." }
$setupBuilt = Join-Path $setupStage 'MyDimmer-Setup.exe'
if (-not (Test-Path -LiteralPath $setupBuilt)) { throw 'MyDimmer-Setup.exe was not produced.' }
$setupPath = Join-Path $distRoot ("MyDimmer-Setup-{0}.exe" -f $version)
Copy-Item -LiteralPath $setupBuilt -Destination $setupPath -Force
Remove-Item -LiteralPath $buildTemp -Recurse -Force

$zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
$zipSizeMb = [Math]::Round((Get-Item -LiteralPath $zipPath).Length / 1MB, 1)
$setupHash = (Get-FileHash -LiteralPath $setupPath -Algorithm SHA256).Hash
$setupSizeMb = [Math]::Round((Get-Item -LiteralPath $setupPath).Length / 1MB, 1)

Write-Host ''
Write-Host ("Package folder : {0}" -f $stage)
Write-Host ("Zip package    : {0} ({1} MB)" -f $zipPath, $zipSizeMb)
Write-Host ("Zip SHA256     : {0}" -f $zipHash)
Write-Host ("Installer exe  : {0} ({1} MB)" -f $setupPath, $setupSizeMb)
Write-Host ("Setup SHA256   : {0}" -f $setupHash)
Write-Host ("Version        : {0}" -f $version)
Write-Host ''
Write-Host 'Run the installer exe, or run install.ps1 (or Install.cmd) from the package folder or extracted zip.'
