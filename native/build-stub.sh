#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 1 ]]; then
  echo "Usage: native/build-stub.sh <output directory>" >&2
  exit 2
fi

source="$(cd "$(dirname "$0")" && pwd)/stub/reeve.c"

build() {
  mkdir -p "$1"
  clang --target="$2" -shared -nostdlib -fuse-ld=lld -fPIC -O2 -fno-ident \
    -Wl,-soname,libreeve.so.1 -Wl,--build-id=none -Wl,--strip-all \
    -o "$1/libreeve.so.1" "$source"
  echo "BUILT: $1/libreeve.so.1"
}

build "$1/linux-x64" x86_64-linux-gnu
build "$1/linux-arm64" aarch64-linux-gnu
