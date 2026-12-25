#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 1 ]]; then
  echo "Usage: languages/python/build-launcher.sh <output directory>" >&2
  exit 2
fi

python="$(cd "$(dirname "$0")" && pwd)"
native="$python/../../native"
work="$(mktemp -d)"
trap 'rm -r "$work"' EXIT

build() {
  local platform="$1" compiler="$2"
  mkdir -p "$work/$platform" "$out/$platform"
  "$compiler" -shared -nostdlib -fPIC -O2 -Wl,-soname,libreeve.so.1 -o "$work/$platform/libreeve.so.1" "$native/stub/reeve.c"
  "$compiler" -std=gnu17 -O2 -s -Wall -Wextra -Werror -I "$native/include" -o "$out/$platform/python-plugin" \
    "$python/launcher/launcher.c" -L "$work/$platform" -Wl,--no-as-needed -l:libreeve.so.1
  echo "BUILT: $out/$platform/python-plugin"
}

mkdir -p "$1"
out="$(cd "$1" && pwd)"
case "$(uname -m)" in
  x86_64) build linux-x64 "${CC:-cc}" ;;
  aarch64) build linux-arm64 "${CC:-cc}" ;;
  *) echo "No plugin platform for $(uname -m)" >&2; exit 1 ;;
esac
