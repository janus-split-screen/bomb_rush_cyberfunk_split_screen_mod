# Installs the Split Screen mod for Bomb Rush Cyberfunk on Windows: finds the game, puts BepInEx and the mod beside this script in.
# Run a newer installer to update. Keep it working with Windows PowerShell 5.1.
param(
    [string]$GameDir,   # the game's folder, if it isn't found by itself
    [switch]$Uninstall, # take the mod out again
    [switch]$Yes        # don't ask anything
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue' # the progress bar makes downloads many times slower
try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch {}

$name = 'Bomb Rush Cyberfunk'
$appid = '1353230'
$folderName = 'BombRushCyberfunk'
$exe = 'Bomb Rush Cyberfunk.exe'

$bepinex = '5.4.23.6'
$bepinexUrl = if ($env:BEPINEX_URL) { $env:BEPINEX_URL } else { "https://github.com/BepInEx/BepInEx/releases/download/v$bepinex" }
$bepinexSha = '6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755'
$mod = Join-Path $PSScriptRoot 'SplitScreen.dll'
$mark = 'BepInEx\.installed-by-splitscreen'

function Fail($text) { Write-Host ""; Write-Host $text -ForegroundColor Red; exit 1 }

function Test-Game($dir) { $dir -and (Test-Path -LiteralPath (Join-Path $dir $exe) -PathType Leaf) }

function Get-SteamRoots {
    foreach ($key in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam') {
        try {
            $p = Get-ItemProperty -Path $key -ErrorAction Stop
            foreach ($v in $p.SteamPath, $p.InstallPath) { if ($v) { $v -replace '/', '\' } }
        } catch {}
    }
    if (${env:ProgramFiles(x86)}) { Join-Path ${env:ProgramFiles(x86)} 'Steam' }
}

function Find-Games {
    $found = @()
    foreach ($root in Get-SteamRoots) {
        if (-not (Test-Path -LiteralPath (Join-Path $root 'steamapps'))) { continue }
        $libs = @($root)
        $vdf = Join-Path $root 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            foreach ($m in Select-String -LiteralPath $vdf -Pattern '^\s*"path"\s*"(.*)"\s*$') { $libs += $m.Matches[0].Groups[1].Value -replace '\\\\', '\' }
        }
        foreach ($lib in $libs) {
            $manifest = Join-Path $lib "steamapps\appmanifest_$appid.acf"
            if (-not (Test-Path -LiteralPath $manifest)) { continue }
            $folder = $folderName
            $m = Select-String -LiteralPath $manifest -Pattern '^\s*"installdir"\s*"(.*)"\s*$' | Select-Object -First 1
            if ($m) { $folder = $m.Matches[0].Groups[1].Value }
            $found += Join-Path $lib "steamapps\common\$folder"
        }
    }
    # GOG
    foreach ($key in 'HKLM:\SOFTWARE\WOW6432Node\GOG.com\Games', 'HKLM:\SOFTWARE\GOG.com\Games') {
        try {
            foreach ($k in Get-ChildItem -Path $key -ErrorAction Stop) {
                $g = Get-ItemProperty -Path $k.PSPath
                if ($g.gameName -eq $name) { $found += $g.path }
            }
        } catch {}
    }
    $found | Where-Object { Test-Game $_ } | ForEach-Object { (Get-Item -LiteralPath $_).FullName } | Sort-Object -Unique
}

function Install-BepInEx($dir, $tmp) {
    foreach ($six in 'BepInEx\core\BepInEx.Unity.Mono.dll', 'BepInEx\core\BepInEx.Core.dll') {
        if (Test-Path -LiteralPath (Join-Path $dir $six)) { Fail "BepInEx 6 is installed in $dir. This mod needs BepInEx 5: remove BepInEx 6 first." }
    }
    if ((Test-Path -LiteralPath (Join-Path $dir 'BepInEx\core\BepInEx.dll')) -and (Test-Path -LiteralPath (Join-Path $dir 'winhttp.dll'))) { Write-Host 'BepInEx is there already.'; return }
    Write-Host "Downloading BepInEx $bepinex (the mod loader)..."
    $zip = Join-Path $tmp 'bepinex.zip'
    if (-not (Test-Path -LiteralPath $zip)) {
        try { Invoke-WebRequest -Uri "$bepinexUrl/BepInEx_win_x64_$bepinex.zip" -OutFile $zip -UseBasicParsing }
        catch { Fail "BepInEx can't be downloaded. Check the internet connection." }
    }
    if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $bepinexSha) { Fail 'The BepInEx download is damaged (wrong checksum). Run the installer again.' }
    # Only what was not there before is ours to remove later.
    $ours = -not (Test-Path -LiteralPath (Join-Path $dir 'BepInEx'))
    $unpacked = Join-Path $tmp 'bepinex'
    if (-not (Test-Path -LiteralPath $unpacked)) { Expand-Archive -LiteralPath $zip -DestinationPath $unpacked }
    Get-ChildItem -LiteralPath $unpacked -Force | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $dir -Recurse -Force }
    if ($ours) { Set-Content -LiteralPath (Join-Path $dir $mark) -Value '' }
}

# The mod, wherever it is among the plugins: some have it in a folder of its own.
function Get-Copies($dir) {
    $plugins = Join-Path $dir 'BepInEx\plugins'
    if (Test-Path -LiteralPath $plugins) { Get-ChildItem -LiteralPath $plugins -Filter SplitScreen.dll -Recurse | ForEach-Object { $_.FullName } }
}

# Replaces every copy, so that no old one is left to be loaded instead.
function Install-Mod($dir, $mod) {
    $had = @(Get-Copies $dir)
    if (-not $had) {
        New-Item -ItemType Directory -Force -Path (Join-Path $dir 'BepInEx\plugins') | Out-Null
        Copy-Item -LiteralPath $mod -Destination (Join-Path $dir 'BepInEx\plugins\SplitScreen.dll') -Force
        Write-Host 'The mod is installed.'; return
    }
    foreach ($f in $had) { Copy-Item -LiteralPath $mod -Destination $f -Force }
    Write-Host 'The mod is installed.'
}

# Story saves are in Steam's cloud folder: a copy of them beside it, once.
function Backup-Saves {
    foreach ($root in @(Get-SteamRoots | Sort-Object -Unique)) {
        $userdata = Join-Path $root 'userdata'
        if (-not (Test-Path -LiteralPath $userdata)) { continue }
        foreach ($user in Get-ChildItem -LiteralPath $userdata -Directory) {
            $saves = Join-Path $user.FullName "$appid\remote"
            $backup = "$saves-before-split-screen"
            if ((Test-Path -LiteralPath $saves) -and -not (Test-Path -LiteralPath $backup)) {
                Copy-Item -LiteralPath $saves -Destination $backup -Recurse
                Write-Host "Your saves are backed up in: $backup"
            }
        }
    }
}

Write-Host "Split Screen for $name"
if (-not $Uninstall -and -not (Test-Path -LiteralPath $mod)) { Fail 'SplitScreen.dll is missing beside this installer. Unpack the whole zip first.' }
if ($GameDir) {
    if (-not (Test-Game $GameDir)) { Fail "$name is not in $GameDir" }
    $games = @((Get-Item -LiteralPath $GameDir).FullName)
} else {
    $games = @(Find-Games)
    if (-not $games -and -not $Yes) {
        Write-Host "$name wasn't found. Drag the game's folder into this window (in Steam: Manage, Browse local files) and press Enter:"
        $typed = "$(Read-Host)".Trim().Trim('"')
        if (Test-Game $typed) { $games = @($typed) }
    }
    if (-not $games) { Fail "$name wasn't found. Run again with -GameDir followed by the game's folder." }
}

$tmp = Join-Path ([IO.Path]::GetTempPath()) ("splitscreen-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    foreach ($dir in $games) {
        Write-Host ""; Write-Host "== $dir"
        if ($Uninstall) {
            try { Get-Copies $dir | ForEach-Object { Remove-Item -LiteralPath $_ -Force } }
            catch { Fail "Can't remove the mod. Is the game still running?" }
            $others = Get-ChildItem -LiteralPath (Join-Path $dir 'BepInEx\plugins') -Filter *.dll -Recurse -ErrorAction SilentlyContinue
            if ((Test-Path -LiteralPath (Join-Path $dir $mark)) -and -not $others) {
                foreach ($f in 'BepInEx', 'winhttp.dll', 'doorstop_config.ini', '.doorstop_version', 'changelog.txt') {
                    $p = Join-Path $dir $f
                    if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force }
                }
                Write-Host 'Removed the mod and BepInEx.'
            } else { Write-Host 'Removed the mod. BepInEx stays: it was there before, or other mods use it.' }
            continue
        }
        try {
            Backup-Saves
            Install-BepInEx $dir $tmp
            Install-Mod $dir $mod
        } catch { Fail "Can't write to $dir. Close the game and try again; if it is under Program Files, right click install_windows.bat and Run as administrator.`n$($_.Exception.Message)" }
    }
} finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }

Write-Host ""
if ($Uninstall) { Write-Host 'Done.' }
else { Write-Host 'Done. Start the game as usual: Split screen is in the main menu.' -ForegroundColor Green }
exit 0
