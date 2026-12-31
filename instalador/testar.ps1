# Abre o app instalado com um filme de teste, fotografa a tela e confere o resultado.
param([string]$App, [string]$Filme, [string]$Saida, [string]$Modo = '--autoteste', [int]$Limite = 420)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
New-Item -ItemType Directory -Force $Saida | Out-Null
$env:PLAYNATOR_ARTE = (Resolve-Path "$PSScriptRoot\..\tests\media\arte").Path
# Tela maior, para as fotos mostrarem o app como num monitor de verdade.
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force; Start-Sleep 2 } catch { Write-Host "resolução: $_" }
$p = Start-Process $App -ArgumentList $Modo, "`"$Saida`"", "`"$Filme`"" -PassThru
$fim = (Get-Date).AddSeconds($Limite)
while (-not $p.HasExited -and (Get-Date) -lt $fim) {
  Get-ChildItem $Saida -Filter *.pedir | ForEach-Object {
    $r = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $b = New-Object System.Drawing.Bitmap $r.Width, $r.Height
    $g = [System.Drawing.Graphics]::FromImage($b)
    $g.CopyFromScreen($r.Location, [System.Drawing.Point]::Empty, $r.Size)
    $b.Save((Join-Path $Saida ($_.BaseName + '.jpg')), [System.Drawing.Imaging.ImageFormat]::Jpeg)
    $g.Dispose(); $b.Dispose(); Remove-Item $_.FullName
  }
  Start-Sleep -Milliseconds 100
}
if (-not $p.HasExited) { $p.Kill(); Write-Host 'TRAVOU' }
Get-Content "$Saida\resultado.json" -Encoding utf8 -ErrorAction SilentlyContinue
Write-Host '--- playnator.log'; Get-Content "$env:LOCALAPPDATA\Playnator\playnator.log" -Encoding utf8 -ErrorAction SilentlyContinue
Write-Host '--- mpv.log'; Get-Content "$env:LOCALAPPDATA\Playnator\mpv.log" -Encoding utf8 -ErrorAction SilentlyContinue | Select-String '\]\[[efw]\]|\[ao/' | Select-Object -First 25
Get-ChildItem $Saida -Filter *.jpg | ForEach-Object {
  Write-Host "FOTO $($_.Name)"
  $t = [Convert]::ToBase64String([IO.File]::ReadAllBytes($_.FullName))
  for ($i = 0; $i -lt $t.Length; $i += 4000) { Write-Host ("B64 " + $t.Substring($i, [Math]::Min(4000, $t.Length - $i))) }
}
$ok = (Get-Content "$Saida\resultado.json" -Raw -Encoding utf8 -ErrorAction SilentlyContinue | ConvertFrom-Json).ok
if ($p.ExitCode -ne 0 -or -not $ok) { exit 1 }
