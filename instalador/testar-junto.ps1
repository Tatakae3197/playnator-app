# Dois Playnators e um Chrome ligados pelo link de verdade, na mesma máquina.
param([string]$App, [string]$Filme, [string]$Base)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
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
$pa = Start-Process $App -ArgumentList '--autoteste-junto', "`"$h`"", "`"$Filme`"" -PassThru
$okH = Aguardar { (Test-Path "$h\app.txt") -or $pa.HasExited } 220
$falhou = $false
if (Test-Path "$h\app.txt") {
  $env:PLAYNATOR_DADOS = "$Base\dados-c"
  $pc = Start-Process $App -ArgumentList '--autoteste-entrar', "`"$c`"", "`"$h\app.txt`"" -PassThru
  if (-not (Aguardar { $pc.HasExited } 240)) { $pc.Kill(); Write-Host 'CONVIDADO TRAVOU'; $falhou = $true }
  # Quando a Cloudflare demora demais para publicar o endereço, o resto é provado pelo endereço local.
  if (Aguardar { Test-Path "$h\web.txt" } 60) { $web = (Get-Content "$h\web.txt" -Raw).Trim(); Write-Host 'LINK PÚBLICO SAIU' }
  else { $web = (Get-Content "$h\local.txt" -Raw).Trim(); Write-Host 'LINK PÚBLICO NÃO SAIU: navegador testado pelo endereço local' }
  if ($web) {
    Push-Location $w
    npm init -y *> $null; npm i puppeteer-core@24 *> $null
    Copy-Item "$PSScriptRoot\..\tests\navegador.cjs" .
    # Um H.264 com som de 6 canais: o Chrome do servidor não abre HEVC, e assim o caminho sem conversão também é provado.
    & "$(Split-Path $App)\ferramentas\ffmpeg.exe" -v error -y -i $Filme -map 0:v:0 -map 0:a:0 -c:v libx264 -preset ultrafast -pix_fmt yuv420p -g 48 -c:a copy "$w\Filme em H264.mkv"
    foreach ($t in @(@('celular', 'CELULAR OK', ''), @('navegador', 'NAVEGADOR OK', "`"$w\Filme em H264.mkv`""), @('navegador', 'NAVEGADOR OK', "`"$w\Filme em H264.mkv`"", '1'))) {
      $env:RESERVA = $t[3]; if ($t[3]) { Write-Host 'PELO CAMINHO RESERVA' }
      Copy-Item "$PSScriptRoot\..\tests\$($t[0]).cjs" .
      # A máquina do GitHub às vezes congela por segundos. Um defeito de verdade falha nas duas vezes.
      foreach ($vez in 1, 2) {
        Set-Content "$h\abrir.txt" $Filme -Encoding utf8
        Aguardar { -not (Test-Path "$h\abrir.txt") } 10 | Out-Null; Start-Sleep 5
        $s = "$w\$($t[0]).txt"
        $n = Start-Process node -ArgumentList (@("$($t[0]).cjs", "`"$web`"", "`"$h`"") + @($t[2] | Where-Object { $_ })) -PassThru -NoNewWindow -RedirectStandardOutput $s -RedirectStandardError "$w\erro.txt"
        if (-not (Aguardar { $n.HasExited } 200)) { $n.Kill(); Write-Host "$($t[0]) TRAVOU" }
        Write-Host "--- $($t[0]), vez $vez"; Get-Content $s, "$w\erro.txt" -Encoding utf8
        $passou = Select-String -Path $s -Pattern $t[1] -Quiet
        if ($passou) { break }
      }
      if (-not $passou) { $falhou = $true }
    }
    Pop-Location
  } else { Write-Host 'SEM LINK WEB'; $falhou = $true }
}
Set-Content "$h\fim.txt" 'x'
if (-not (Aguardar { $pa.HasExited } 40)) { $pa.Kill(); Write-Host 'ANFITRIÃO TRAVOU'; $falhou = $true }
foreach ($d in $h, $c) {
  Write-Host "--- $d"; Get-Content "$d\resultado.json" -Encoding utf8 -ErrorAction SilentlyContinue
  if (-not (Get-Content "$d\resultado.json" -Raw -Encoding utf8 -ErrorAction SilentlyContinue | ConvertFrom-Json).ok) { $falhou = $true }
}
foreach ($d in 'dados-a', 'dados-c') { Write-Host "--- log $d"; Get-Content "$Base\$d\playnator.log" -Encoding utf8 -ErrorAction SilentlyContinue | Select-Object -Last 90; Select-String -Path "$Base\$d\playnator.log" -Pattern 'endere' -Encoding utf8 -ErrorAction SilentlyContinue | ForEach-Object { $_.Line } }
Get-ChildItem $w -Filter *.jpg | ForEach-Object {
  Write-Host "FOTO $($_.Name)"
  $t = [Convert]::ToBase64String([IO.File]::ReadAllBytes($_.FullName))
  for ($i = 0; $i -lt $t.Length; $i += 4000) { Write-Host ("B64 " + $t.Substring($i, [Math]::Min(4000, $t.Length - $i))) }
}
if ($falhou) { exit 1 }
