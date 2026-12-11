$f = 'C:\Users\Frias\AppData\Local\EpicGamesLauncher\Saved\Config\WindowsEditor\GameUserSettings.ini'
Copy-Item $f "$f.bak_starfall" -Force
$exe = (Get-Process EpicGamesLauncher -ErrorAction SilentlyContinue | Select-Object -First 1).Path
Get-Process EpicGamesLauncher -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 3
$lines = Get-Content $f
if (-not ($lines -match '^CreatedProjectPaths=C:/Users/Frias/Desktop$')) {
    $out = foreach ($l in $lines) { $l; if ($l -eq '[Launcher]') { 'CreatedProjectPaths=C:/Users/Frias/Desktop' } }
    Set-Content $f $out -Encoding UTF8
}
Select-String -Path $f -Pattern 'CreatedProjectPaths' | ForEach-Object { 'OK: ' + $_.Line }
if (-not $exe) { $exe = 'C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe' }
Start-Process $exe
'launcher restarted'
