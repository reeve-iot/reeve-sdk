#!/usr/bin/env bash
set -euo pipefail

if [[ $# -lt 1 ]]; then
  echo "Usage: languages/python/build-launcher.sh <output directory> [linux-x64] [linux-arm64]" >&2
  exit 2
fi

python="$(cd "$(dirname "$0")" && pwd)"
native="$python/../../native"
work="$(mktemp -d)"
trap 'rm -r "$work"' EXIT

build() {
  local platform="$1" compiler="$2"
  if ! command -v "$compiler" > /dev/null; then
    echo "The launcher for $platform needs the compiler $compiler, which is not installed" >&2
    exit 1
  fi
  mkdir -p "$work/$platform" "$out/$platform"
  "$compiler" -shared -nostdlib -fPIC -O2 -Wl,-soname,libreeve.so.1 -o "$work/$platform/libreeve.so.1" "$native/stub/reeve.c"
  "$compiler" -std=gnu17 -O2 -s -Wall -Wextra -Werror -I "$native/include" -o "$out/$platform/python-plugin" \
    "$python/launcher/launcher.c" -L "$work/$platform" -Wl,--no-as-needed -l:libreeve.so.1
  echo "BUILT: $out/$platform/python-plugin"
}

mkdir -p "$1"
out="$(cd "$1" && pwd)"
shift
[[ $# -gt 0 ]] || set -- linux-x64 linux-arm64
for platform in "$@"; do
  case "$platform" in
    linux-x64) build linux-x64 x86_64-linux-gnu-gcc ;;
    linux-arm64) build linux-arm64 aarch64-linux-gnu-gcc ;;
    *) echo "No plugin runs on the platform $platform" >&2; exit 2 ;;
  esac
done
