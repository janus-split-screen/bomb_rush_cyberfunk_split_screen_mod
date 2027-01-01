# Tests remote-play\remote-play.ps1 on Windows: Steam's start of the other game, and --undo. Nothing of a real Steam is used.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$t = Join-Path ([IO.Path]::GetTempPath()) "remote play test $([Guid]::NewGuid().ToString('N'))"
$failed = $false
function Check($what, $ok) { if ($ok) { Write-Host "  ok    $what" } else { Write-Host "  FAIL  $what"; $script:failed = $true } }

$env:BRCRP_STEAM = $steam = Join-Path $t 'Steam'; $env:BRCRP_HOME = $h = Join-Path $t 'home'
$game = Join-Path $steam 'steamapps\common\BombRushCyberfunk'; $config = Join-Path $steam 'userdata\111\config\localconfig.vdf'
New-Item -ItemType Directory -Force -Path (Join-Path $game 'BepInEx\plugins'), (Split-Path $config), (Join-Path $steam 'userdata\111\1353230\remote'), $h | Out-Null
Set-Content (Join-Path $steam 'steamapps\appmanifest_1353230.acf') "`"AppState`"`n{`n`t`"installdir`"`t`t`"BombRushCyberfunk`"`n}"
Copy-Item "$env:SystemRoot\System32\whoami.exe" (Join-Path $game 'Bomb Rush Cyberfunk.exe')    # a program that starts and ends
Set-Content (Join-Path $game 'winhttp.dll') ''; Set-Content (Join-Path $game 'BepInEx\plugins\SplitScreen.dll') ''
Set-Content (Join-Path $steam 'userdata\111\1353230\remote\save') 'save'
$launcher = (Join-Path $h 'launch.cmd').Replace('\', '\\')
$q = [char]34
Set-Content $config ("`"UserLocalConfigStore`"`n{`n`"Software`"`n{`n`"Valve`"`n{`n`"Steam`"`n{`n`"apps`"`n{`n`"1306180`"`n{`n`"LaunchOptions`"`t`t`"\$q$launcher\$q %command%`"`n}`n}`n}`n}`n}`n}")
Set-Content (Join-Path $h 'chosen') "1306180`nRetrocycles`n-x"
Set-Content (Join-Path $h 'start-game') ''
try {
    $script = Join-Path $repo 'remote-play\remote-play.ps1'
    # Steam Input off for the other game, so that no steam:// address is opened.
    Add-Content $config "`"UserLocalConfigStore`"`n{`n`"apps`"`n{`n`"1306180`"`n{`n`"UseSteamControllerConfig`"`t`t`"0`"`n}`n}`n}"
    & powershell -NoProfile -ExecutionPolicy Bypass -File $script --start
    Check 'starts the game' (($LASTEXITCODE -eq 0) -and -not (Test-Path (Join-Path $h 'start-game')) -and -not (Test-Path (Join-Path $h 'last-run.log')))
    Check 'saves backed up' (Test-Path (Join-Path $h 'saves-before-last-session\save'))
    & powershell -NoProfile -ExecutionPolicy Bypass -File $script --undo
    Check 'undo' (($LASTEXITCODE -eq 0) -and ((Get-Content $config -Raw) -match '"LaunchOptions"\s+"-x"') -and -not (Test-Path $h))
} finally { Remove-Item $t -Recurse -Force -ErrorAction SilentlyContinue }
if ($failed) { Write-Host 'Something failed.'; exit 1 }
Write-Host 'All passed.'
