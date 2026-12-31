param([string]$Ff)
$b = "$Ff\bin"; $t = "$env:RUNNER_TEMP\t"; New-Item -ItemType Directory -Force $t | Out-Null
# Uma janela de vídeo em movimento, com cores conhecidas, e som.
$j = Start-Process "$b\ffplay.exe" -ArgumentList '-hide_banner','-loglevel','error','-window_title','alvo','-x','640','-y','360','-left','100','-top','100','-f','lavfi','-i','testsrc2=s=640x360:r=60' -PassThru
Start-Sleep 4
$h = (Get-Process -Id $j.Id).MainWindowHandle
Write-Host "janela $h"
function Gravar($nome, $seg, [string[]]$o) {
  Write-Host "--- $nome"
  $p = Start-Process "$b\transmissor.exe" -ArgumentList $o -PassThru -NoNewWindow -RedirectStandardOutput "$t\$nome.mp4" -RedirectStandardError "$t\$nome.txt"
  Start-Sleep $seg; if (-not $p.HasExited) { $p.Kill() } else { Write-Host "saiu sozinho $($p.ExitCode)" }; Start-Sleep 1
  Get-Content "$t\$nome.txt" | Select-Object -First 40
  & "$b\ffprobe.exe" -v error -count_packets -show_entries stream=codec_name,profile,pix_fmt,width,height,color_space,color_transfer,color_range,nb_read_packets,sample_rate,bits_per_raw_sample "$t\$nome.mp4" 2>&1 | Select-Object -First 40
  $ts = & "$b\ffprobe.exe" -v error -select_streams v -show_entries packet=pts_time,duration_time -of csv=p=0 "$t\$nome.mp4" | ForEach-Object { [double]($_.Split(',')[0]) }
  $d = for ($i = 1; $i -lt $ts.Count; $i++) { [math]::Round(1000 * ($ts[$i] - $ts[$i-1])) }
  Write-Host ("quadros {0}, começo {1:0.00}, fim {2:0.00}, intervalos: {3}" -f $ts.Count, $ts[0], $ts[-1], (($d | Group-Object | Sort-Object Count -Descending | Select-Object -First 6 | ForEach-Object { "$($_.Name)ms x$($_.Count)" }) -join ', '))
  & "$b\ffmpeg.exe" -y -v error -ss 3 -i "$t\$nome.mp4" -frames:v 1 -vf scale=960:-2 "$t\$nome.jpg"
  if (Test-Path "$t\$nome.jpg") { Write-Host "FOTO $nome.jpg"; $x = [Convert]::ToBase64String([IO.File]::ReadAllBytes("$t\$nome.jpg")); for ($i = 0; $i -lt $x.Length; $i += 4000) { Write-Host "B64 $($x.Substring($i, [math]::Min(4000, $x.Length - $i)))" } }
}
& "$b\transmissor.exe" --prova 1 2>&1 | ForEach-Object { "$_" }
Gravar tela-av1 9 '--quadros','60','--processador','1','--codecs','av1','--mbps','15'
Gravar janela-hevc 9 '--janela',"$h",'--quadros','30','--processador','1','--codecs','hevc','--mbps','8','--som','aac','--som-de',"$($j.Id)"
Gravar tela-reserva 9 '--quadros','24','--altura','480','--mbps','5','--som','opus'
$j.Kill()
