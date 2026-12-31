# Compila a biblioteca de WebRTC com duas mudanças (webrtc.patch): o freio de envio próprio fica desligado,
# porque quem dosa é o Ritmo.cs, e cada pacote sai espaçado, inclusive os reenviados.
# Com o freio padrão, medi de 5 a 60 Mbps em conexões simuladas de 100 a 300 Mbps, com paradas de segundos.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$f = "$env:RUNNER_TEMP\ldc"
git init -q $f
git -C $f config core.autocrlf false
git -C $f fetch -q --depth 1 https://github.com/paullouisageneau/libdatachannel a782fe7d2863baa2c1221801e61476c6c2e4f6cf
git -C $f checkout -q FETCH_HEAD
git -C $f submodule update -q --init --depth 1 deps/usrsctp deps/libjuice deps/plog
git -c core.autocrlf=false -C $f apply --verbose --ignore-whitespace (Resolve-Path instalador/webrtc.patch).Path
$ssl = 'C:\Program Files\OpenSSL', 'C:\Program Files\OpenSSL-Win64' | Where-Object { Test-Path "$_\include\openssl" } | Select-Object -First 1
cmake -S $f -B "$f\b" -A x64 -DNO_MEDIA=ON -DNO_WEBSOCKET=ON -DNO_EXAMPLES=ON -DNO_TESTS=ON "-DOPENSSL_ROOT_DIR=$ssl"
cmake --build "$f\b" --config Release --target datachannel -j 4
New-Item -ItemType Directory -Force 'libs/rtc' | Out-Null
Copy-Item (Get-ChildItem "$f\b" -Recurse -Filter datachannel.dll | Select-Object -First 1).FullName 'libs/rtc'
Copy-Item "$ssl\bin\libcrypto-*-x64.dll", "$ssl\bin\libssl-*-x64.dll" 'libs/rtc'
Get-ChildItem 'libs/rtc' | Select-Object Name, Length
