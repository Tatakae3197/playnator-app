#!/bin/bash
# Monta o caminho reserva do navegador em libs/ponte. Precisa do Rust com o alvo wasm32-unknown-unknown e do clang.
set -euo pipefail
cd "$(dirname "$0")"
versao=$(grep -A1 'name = "wasm-bindgen"' Cargo.lock | tail -1 | cut -d'"' -f2)
export CC_wasm32_unknown_unknown=clang
command -v llvm-ar > /dev/null && export AR_wasm32_unknown_unknown=llvm-ar || export AR_wasm32_unknown_unknown=$(ls /usr/bin/llvm-ar-* | sort -V | tail -1)
cargo build --locked --release --target wasm32-unknown-unknown
wasm-bindgen --version 2> /dev/null | grep -qx "wasm-bindgen $versao" || cargo install wasm-bindgen-cli --version "$versao" --locked
wasm-bindgen --target web --no-typescript --remove-name-section --remove-producers-section --out-dir target/saida "${CARGO_TARGET_DIR:-target}/wasm32-unknown-unknown/release/ponte.wasm"
mkdir -p ../libs/ponte
gzip -9nc target/saida/ponte.js > ../libs/ponte/ponte.js.gz
gzip -9nc target/saida/ponte_bg.wasm > ../libs/ponte/ponte.wasm.gz
ls -l ../libs/ponte
