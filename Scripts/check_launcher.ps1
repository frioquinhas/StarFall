$f = Join-Path $env:LOCALAPPDATA 'EpicGamesLauncher\Saved\Config\Windows\GameUserSettings.ini'
$o = 'C:\Users\Frias\Desktop\StarFall-Unreal\Saved\launcher_check.txt'
"exists: $(Test-Path $f)" | Out-File $o -Encoding utf8
if (Test-Path $f) { Get-Content $f | Out-File $o -Append -Encoding utf8 }
Get-ChildItem (Join-Path $env:LOCALAPPDATA 'EpicGamesLauncher\Saved\Config') -Recurse -ErrorAction SilentlyContinue | Select-Object -ExpandProperty FullName | Out-File $o -Append -Encoding utf8
Get-ChildItem ([Environment]::GetFolderPath('MyDocuments') + '\Unreal Projects') -ErrorAction SilentlyContinue | Select-Object -ExpandProperty FullName | Out-File $o -Append -Encoding utf8
