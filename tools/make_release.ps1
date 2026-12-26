# Builds both programs and packs everything a player needs into dist\Jaguar-<version>.zip, with Install.cmd to double-click.
param([Parameter(Mandatory)][string]$Version, [Parameter(Mandatory)][string]$Ksp)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
Push-Location $root
try {
    dotnet build tools\FalconTools -c Release "-p:KSPDIR=$Ksp" --nologo -v q
    if ($LASTEXITCODE) { throw 'FalconTools does not build' }
    dotnet build tools\LaunchControl -c Release --nologo -v q
    if ($LASTEXITCODE) { throw 'LaunchControl does not build' }
    $out = "dist\Jaguar-$Version"
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    $tools = "$out\GameData\FalconTools"
    New-Item -ItemType Directory -Force "$tools\Plugins", "$tools\LaunchControl", "$out\Ships\VAB" | Out-Null
    # Only files that are in the repository, plus the two programs
    foreach ($f in git ls-files GameData Script) {
        $to = Join-Path $out (($f -replace '^Script/', 'Ships/Script/') -replace '/', '\')
        New-Item -ItemType Directory -Force (Split-Path -Parent $to) | Out-Null
        Copy-Item -LiteralPath $f $to
    }
    Copy-Item tools\FalconTools\bin\Release\FalconTools.dll "$tools\Plugins"
    Copy-Item tools\LaunchControl\bin\Release\LaunchControl.exe "$tools\LaunchControl"
    Copy-Item craft\*.craft "$out\Ships\VAB"
    Copy-Item tools\Installer\*, LICENSE, README.md $out
    $zip = "dist\Jaguar-$Version.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Compress-Archive -Path "$out\*" -DestinationPath $zip
    Write-Host "$zip, $([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB"
} finally { Pop-Location }
