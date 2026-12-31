# Compila o transmissor com as mesmas bibliotecas do ffmpeg que vão no instalador.
param([string]$Ff, [string]$Saida)
$ErrorActionPreference = 'Stop'
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -property installationPath
cmd /c "call `"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul && cl /nologo /std:c++20 /EHsc /O2 /MT /utf-8 /guard:cf /sdl /DUNICODE /D_UNICODE /I`"$Ff\include`" transmissor\transmissor.cpp /Fo:`"$env:RUNNER_TEMP\\`" /Fe:`"$Saida`" /link /guard:cf /CETCOMPAT /LIBPATH:`"$Ff\lib`" avcodec.lib avformat.lib avutil.lib d3d11.lib dxgi.lib d3dcompiler.lib windowsapp.lib mmdevapi.lib avrt.lib user32.lib winmm.lib ole32.lib"
if ($LASTEXITCODE) { throw 'O transmissor não compilou.' }
