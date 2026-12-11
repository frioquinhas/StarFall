param([string]$Tag = "b", [string]$Only = "")
$R = "C:\Users\Frias\Desktop\StarFall-Unreal"
$exe = "C:\Program Files\Epic Games\UE_5.8\Engine\Binaries\Win64\UnrealEditor.exe"
$views = @(
  @{n="direita";  a="-sfcamyaw=-90 -sfarm=420 -sfsockz=100"},
  @{n="frente";   a="-sfcamyaw=180 -sfarm=420 -sfsockz=100"},
  @{n="esquerda"; a="-sfcamyaw=90 -sfarm=420 -sfsockz=100"},
  @{n="curva";    a="-sfcamyaw=-90 -sfarm=420 -sfsockz=100 -sfsteer=1"},
  @{n="parado";   a="-sfcamyaw=-90 -sfarm=420 -sfsockz=100 -sfthr=0"}
)
foreach ($v in $views) {
  if ($Only -and $v.n -ne $Only) { continue }
  $shot = "$R\Saved\Shots\${Tag}_$($v.n).png"
  $p = Start-Process $exe -ArgumentList "`"$R\StarFall.uproject`" -game -windowed -ResX=1920 -ResY=1080 -nosplash -sfshot=`"$shot`" -sfcam=None -sfride=20 -sfdelay=24 -sfgrippts $($v.a) -log=shots.log" -PassThru
  if (-not $p.WaitForExit(600000)) { $p.Kill() }
  $l = Select-String -Path "$R\Saved\Logs\shots.log" -Pattern "sock L=" | Select-Object -Last 1
  "$($v.n): $($l.Line)"
}
