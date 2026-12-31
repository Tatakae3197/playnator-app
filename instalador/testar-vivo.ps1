# Um Playnator transmite a tela; outro Playnator e um Chrome assistem.
param([string]$App, [string]$Base)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$env:PLAYNATOR_TRANSMITIR_CPU = '1'  # sem placa de vídeo, o processador codifica
# As fotos das telas usam Full HD, mas sem placa de vídeo a máquina de teste não transmite nesse tamanho em tempo real.
Set-DisplayResolution -Width 1024 -Height 768 -Force | Out-Null
Start-Sleep 3
Write-Host "tela de teste: $([System.Windows.Forms.SystemInformation]::VirtualScreen.Size)"
$h = "$Base\anfitriao"; $c = "$Base\convidado"; $w = "$Base\web"
New-Item -ItemType Directory -Force $h, $c, $w, "$Base\dados-a", "$Base\dados-c" | Out-Null
function Fotos {
  Get-ChildItem $h, $c -Filter *.pedir | ForEach-Object {
    $r = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $b = New-Object System.Drawing.Bitmap $r.Width, $r.Height
    $g = [System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($r.Location, [System.Drawing.Point]::Empty, $r.Size)
    $b.Save((Join-Path $w ('j' + $_.BaseName + '.jpg')), [System.Drawing.Imaging.ImageFormat]::Jpeg)
    $g.Dispose(); $b.Dispose(); Remove-Item $_.FullName
  }
}
function Aguardar($teste, $limite) { $fim = (Get-Date).AddSeconds($limite); while (-not (& $teste) -and (Get-Date) -lt $fim) { Fotos; Start-Sleep -Milliseconds 100 }; [bool](& $teste) }
$env:PLAYNATOR_DADOS = "$Base\dados-a"
$falhou = $false
$pa = Start-Process $App -ArgumentList '--autoteste-transmitir', "`"$h`"", 'x' -PassThru
Aguardar { (Test-Path "$h\app.txt") -or $pa.HasExited } 120 | Out-Null
if (Test-Path "$h\app.txt") {
  Push-Location $w
  npm init -y *> $null; npm i puppeteer-core@24 *> $null
  Copy-Item "$PSScriptRoot\..\tests\vivo.cjs" .
  foreach ($vez in 1, 2) {
    $n = Start-Process node -ArgumentList 'vivo.cjs', (Get-Content "$h\local.txt" -Raw), "`"$w`"" -PassThru -NoNewWindow -RedirectStandardOutput "$w\vivo.txt" -RedirectStandardError "$w\erro.txt"
    if (-not (Aguardar { $n.HasExited } 120)) { $n.Kill(); Write-Host 'NAVEGADOR TRAVOU' }
    Write-Host "--- navegador, vez $vez"; Get-Content "$w\vivo.txt", "$w\erro.txt" -Encoding utf8
    $passou = Select-String -Path "$w\vivo.txt" -Pattern 'VIVO OK' -Quiet
    if ($passou) { break }
  }
  if (-not $passou) { $falhou = $true }
  Pop-Location
  foreach ($vez in 1, 2) {
    $env:PLAYNATOR_DADOS = "$Base\dados-c"; Remove-Item "$c\resultado.json" -ErrorAction SilentlyContinue
    $pc = Start-Process $App -ArgumentList '--autoteste-ao-vivo', "`"$c`"", "`"$h\app.txt`"" -PassThru
    if (-not (Aguardar { $pc.HasExited } 150)) { $pc.Kill(); Write-Host 'CONVIDADO TRAVOU' }
    if ((Get-Content "$c\resultado.json" -Raw -Encoding utf8 -ErrorAction SilentlyContinue | ConvertFrom-Json).ok) { break }
    Write-Host "--- convidado, vez $vez"; Get-Content "$c\resultado.json" -Encoding utf8 -ErrorAction SilentlyContinue
  }
}
Set-Content "$h\fim.txt" 'x'
if (-not (Aguardar { $pa.HasExited } 40)) { $pa.Kill(); Write-Host 'ANFITRIÃO TRAVOU'; $falhou = $true }
foreach ($d in $h, $c) {
  Write-Host "--- $d"; Get-Content "$d\resultado.json" -Encoding utf8 -ErrorAction SilentlyContinue
  if (-not (Get-Content "$d\resultado.json" -Raw -Encoding utf8 -ErrorAction SilentlyContinue | ConvertFrom-Json).ok) { $falhou = $true }
}
foreach ($d in 'dados-a', 'dados-c') { Write-Host "--- log $d"; Get-Content "$Base\$d\playnator.log" -Encoding utf8 -ErrorAction SilentlyContinue | Select-Object -Last 90 }
Get-ChildItem $w -Filter *.jpg | ForEach-Object {
  Write-Host "FOTO $($_.Name)"
  $t = [Convert]::ToBase64String([IO.File]::ReadAllBytes($_.FullName))
  for ($i = 0; $i -lt $t.Length; $i += 4000) { Write-Host ("B64 " + $t.Substring($i, [Math]::Min(4000, $t.Length - $i))) }
}
if ($falhou) { exit 1 }
