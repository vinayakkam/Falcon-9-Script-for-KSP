# Installs the Jaguar missions into Kerbal Space Program, or removes them again (-Uninstall).
# Finds KSP by itself (Steam, Epic, GOG or the usual folders) and otherwise asks for the folder. Only needs the files beside it.
param([string]$Ksp, [switch]$Uninstall)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path

function Test-Ksp([string]$dir) { $dir -and (Test-Path -LiteralPath (Join-Path $dir 'GameData\Squad')) }

function Find-Ksp {
    $places = @()
    try {
        $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction Stop).SteamPath
        $libraries = @($steam)
        $list = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $list) {
            $libraries += [regex]::Matches((Get-Content -LiteralPath $list -Raw), '"path"\s+"([^"]+)"') | ForEach-Object { $_.Groups[1].Value -replace '\\\\', '\' }
        }
        $places += $libraries | ForEach-Object { Join-Path $_ 'steamapps\common\Kerbal Space Program' }
    } catch { }
    foreach ($file in Get-ChildItem "$env:ProgramData\Epic\EpicGamesLauncher\Data\Manifests\*.item" -ErrorAction SilentlyContinue) {
        try { $places += (Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json).InstallLocation } catch { }
    }
    foreach ($key in Get-ChildItem 'HKLM:\SOFTWARE\WOW6432Node\GOG.com\Games' -ErrorAction SilentlyContinue) {
        $game = Get-ItemProperty $key.PSPath
        if ("$($game.gameName)" -like '*Kerbal Space Program*') { $places += $game.path }
    }
    foreach ($drive in Get-PSDrive -PSProvider FileSystem) {
        foreach ($p in 'Program Files\Epic Games\KerbalSpaceProgram', 'Epic Games\KerbalSpaceProgram', 'GOG Games\Kerbal Space Program',
            'Program Files (x86)\Steam\steamapps\common\Kerbal Space Program', 'SteamLibrary\steamapps\common\Kerbal Space Program', 'Kerbal Space Program', 'KSP') {
            $places += $drive.Root + $p
        }
    }
    $found = @()
    foreach ($p in $places | Where-Object { $_ -and (Test-Path -LiteralPath $_) }) {
        # Epic keeps the game in a folder for its language
        $dirs = @($p) + @(Get-ChildItem -LiteralPath $p -Directory -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName })
        $found += $dirs | Where-Object { Test-Ksp $_ }
    }
    @($found | ForEach-Object { (Resolve-Path -LiteralPath $_).ProviderPath.TrimEnd('\') } | Sort-Object -Unique)
}

function Select-Ksp {
    $found = @(Find-Ksp)
    if ($found.Count -eq 1) { return $found[0] }
    if ($found.Count -gt 1) {
        Write-Host 'Kerbal Space Program is installed more than once:'
        for ($i = 0; $i -lt $found.Count; $i++) { Write-Host "  $($i + 1)  $($found[$i])" }
        $n = 0
        while ($n -lt 1 -or $n -gt $found.Count) { [void][int]::TryParse((Read-Host 'Which one? Type its number'), [ref]$n) }
        return $found[$n - 1]
    }
    Write-Host 'Please choose the folder of Kerbal Space Program (the one that contains GameData).'
    Add-Type -AssemblyName System.Windows.Forms
    $ask = New-Object System.Windows.Forms.FolderBrowserDialog
    $ask.Description = 'Folder of Kerbal Space Program (the one that contains GameData)'
    if ($ask.ShowDialog() -ne 'OK') { throw 'No folder chosen, nothing was changed.' }
    return $ask.SelectedPath
}

# needed: folder in GameData -> name of the mod; the rest is optional
$needed = [ordered]@{
    'kOS' = 'kOS'; 'TundraExploration' = 'Tundra Exploration'; 'KerbalReusabilityExpansion' = 'Kerbal Reusability Expansion'
    'ModularLaunchPads' = 'Modular Launch Pads'; 'StagedAnimation' = 'StagedAnimation'; 'HullCameraVDS' = 'HullcamVDS Continued'
}
$optional = [ordered]@{
    'KerbalKonstructs' = 'Kerbal Konstructs (droneship, landing zones, Launch Complex 39A)'; 'KSCExtended' = 'KSC Extended (landing zones, Launch Complex 39A)'
    'TundraSpaceCenter' = 'Tundra Space Center (the droneship)'; 'Waterfall' = 'Waterfall (better engine flames)'; 'Trajectories' = 'Trajectories (better landing prediction)'
}

try {
    if (-not $Ksp) { $Ksp = Select-Ksp }
    if (-not (Test-Ksp $Ksp)) { throw "This is not a folder of Kerbal Space Program: $Ksp" }
    $Ksp = (Resolve-Path -LiteralPath $Ksp).ProviderPath.TrimEnd('\')
    Write-Host "Kerbal Space Program: $Ksp"
    if (Get-Process KSP_x64 -ErrorAction SilentlyContinue) { throw 'Kerbal Space Program is running. Please close it and start this again. Nothing was changed.' }
    $data = Join-Path $Ksp 'GameData'

    if ($Uninstall) {
        foreach ($p in 'GameData\FalconTools', 'Ships\Script\falcon', 'Ships\Script\boot\falcon.ks') {
            $full = Join-Path $Ksp $p
            if (Test-Path -LiteralPath $full) { Remove-Item -LiteralPath $full -Recurse -Force; Write-Host "removed $p" }
        }
        Write-Host 'Done. The Jaguar crafts in your saves are still there.' -ForegroundColor Green
        return
    }

    if (-not (Test-Path -LiteralPath (Join-Path $here 'GameData\FalconTools\Plugins\FalconTools.dll'))) {
        throw 'The files to install are missing. Please unpack the whole zip first and start Install.cmd from there.'
    }
    Copy-Item -Path (Join-Path $here 'GameData\*') -Destination $data -Recurse -Force
    $scripts = Join-Path $Ksp 'Ships\Script'
    New-Item -ItemType Directory -Force $scripts | Out-Null
    Copy-Item -Path (Join-Path $here 'Ships\Script\*') -Destination $scripts -Recurse -Force
    # Windows marks downloaded files, and KSP then may not load the plugin
    Get-ChildItem -LiteralPath (Join-Path $data 'FalconTools') -Recurse -File | Unblock-File

    # The crafts go into every save. One you have changed yourself is kept under another name.
    $saves = @(Get-ChildItem -LiteralPath (Join-Path $Ksp 'saves') -Directory -ErrorAction SilentlyContinue |
        Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'persistent.sfs') } | ForEach-Object { Join-Path $_.FullName 'Ships\VAB' })
    $targets = @($saves) + (Join-Path $Ksp 'Ships\VAB')
    foreach ($to in $targets) {
        New-Item -ItemType Directory -Force $to | Out-Null
        foreach ($craft in Get-ChildItem -LiteralPath (Join-Path $here 'Ships\VAB') -Filter *.craft) {
            $old = Join-Path $to $craft.Name
            if ((Test-Path -LiteralPath $old) -and (Get-FileHash -LiteralPath $old).Hash -ne (Get-FileHash -LiteralPath $craft.FullName).Hash) {
                $keep = Join-Path $to ('{0} (before {1:yyyy-MM-dd HHmmss}).craft' -f $craft.BaseName, (Get-Date))
                Move-Item -LiteralPath $old -Destination $keep
            }
            Copy-Item -LiteralPath $craft.FullName -Destination $old -Force
        }
    }
    Write-Host "Installed: plugin, scripts, and the Jaguar rockets in $($saves.Count) save(s)." -ForegroundColor Green

    $missing = @($needed.Keys | Where-Object { -not (Test-Path -LiteralPath (Join-Path $data $_)) } | ForEach-Object { $needed[$_] })
    if (-not (Get-ChildItem -LiteralPath $data -Filter 'ModuleManager*.dll')) { $missing += 'ModuleManager' }
    $could = @($optional.Keys | Where-Object { -not (Test-Path -LiteralPath (Join-Path $data $_)) } | ForEach-Object { $optional[$_] })
    if ($missing) {
        Write-Host "`nStill needed, the rockets do not load without these mods:" -ForegroundColor Yellow
        $missing | ForEach-Object { Write-Host "  - $_" }
    }
    if ($could) {
        Write-Host "`nOptional mods you do not have:"
        $could | ForEach-Object { Write-Host "  - $_" }
    }
    if ($missing -or $could) {
        Write-Host "`nThe easy way to get them: in CKAN choose File > Install from .ckan and open Jaguar-mods.ckan from this folder."
    } else { Write-Host 'All needed and optional mods are there.' }
    if (-not $missing) { Write-Host "`nStart KSP, load 'Jaguar 9 ComSat' or 'Jaguar Heavy ComSat' in the VAB and launch it. Do not press Space, the script does the rest." }
} catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}
