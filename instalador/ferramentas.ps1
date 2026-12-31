# Junta em libs/ferramentas os programas auxiliares, sempre nas mesmas versões.
$ErrorActionPreference = 'Stop'
$d = 'libs/ferramentas'; $t = "$env:RUNNER_TEMP/f"
New-Item -ItemType Directory -Force "$d/llama", $t | Out-Null
function Pegar($repo, $tag, $arquivo, $sha) {
  gh release download $tag -R $repo -p $arquivo -D $t --clobber
  if ($LASTEXITCODE) { throw "Não baixou $arquivo" }
  $h = (Get-FileHash "$t/$arquivo").Hash.ToLower()
  Write-Host "$arquivo $h"
  if ($sha -and $h -ne $sha) { throw "$arquivo não confere." }
  Expand-Archive "$t/$arquivo" "$t/$arquivo.d" -Force
}
# Tradução
Pegar 'ggml-org/llama.cpp' 'b13588' 'llama-b13588-bin-win-vulkan-x64.zip' '2de2b90df2467e5b2172f8bfb9a125e036e518a6a8dba7521e86e67a15312e6e'
$raiz = (Get-ChildItem "$t/llama-b13588-bin-win-vulkan-x64.zip.d" -Recurse -Filter llama-server.exe | Select-Object -First 1).Directory.FullName
Get-ChildItem $raiz -Filter *.dll | Copy-Item -Destination "$d/llama"
Copy-Item "$raiz/llama-server.exe" "$d/llama"
# Áudio, imagem e sincronia
# O ffmpeg vai em bibliotecas separadas, porque o transmissor de tela usa as mesmas.
Pegar 'GyanD/codexffmpeg' '9.1' 'ffmpeg-9.1-full_build-shared.zip' 'd010a19b78d5eae62dca8d4c7f195acd56dae8ed6fb85f72821edd9437da2898'
$ff = "$t/ffmpeg-9.1-full_build-shared.zip.d/ffmpeg-9.1-full_build-shared"
Get-ChildItem "$ff/bin" -File | Where-Object { $_.Name -notin 'ffplay.exe', 'ffprobe.exe' } | Copy-Item -Destination $d
New-Item -ItemType Directory -Force 'libs/ff' | Out-Null
Copy-Item "$ff/include", "$ff/lib" 'libs/ff' -Recurse -Force
# Assistir junto: ligação direta entre dois PCs, endereço para o navegador e WebRTC
Pegar 'n0-computer/dumbpipe' 'v0.40.4' 'dumbpipe-v0.40.4-windows-x86_64.zip' 'aee3d236629c7d6858a41880b82e840a374ad69080adc004ef94834114f5a10a'
Copy-Item (Get-ChildItem "$t/dumbpipe-v0.40.4-windows-x86_64.zip.d" -Recurse -Filter dumbpipe.exe).FullName $d
gh release download '2026.12.2' -R cloudflare/cloudflared -p 'cloudflared-windows-amd64.exe' -D $t --clobber
if ($LASTEXITCODE -or (Get-FileHash "$t/cloudflared-windows-amd64.exe").Hash -ne '6957105acaf646bd45a85f651057bde93738a7124dc41d6324f8abfe530a7264') { throw 'cloudflared não confere.' }
Copy-Item "$t/cloudflared-windows-amd64.exe" "$d/cloudflared.exe"
./instalador/webrtc.ps1
# Bibliotecas do Visual C++ que um Windows limpo pode não ter.
foreach ($n in 'msvcp140.dll','vcruntime140.dll','vcruntime140_1.dll','vcomp140.dll') { Copy-Item "C:\Windows\System32\$n" "$d/llama" }
Get-ChildItem $d -Recurse -File | ForEach-Object { "{0,10} {1}" -f $_.Length, $_.FullName.Substring((Resolve-Path $d).Path.Length) }
