#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 2 ]]; then
  echo "Usage: native/pack.sh <version> <output directory>" >&2
  exit 2
fi

native="$(cd "$(dirname "$0")" && pwd)"
name="reeve-native-$1"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

mkdir -p "$2" "$work/$name"
cp -r "$native"/{README.md,devices.md,operations.json,build-stub.sh,include,example,stub} "$native/../LICENSE" "$work/$name/"
"$native/build-stub.sh" "$work/$name/build"
tar -czf "$2/$name.tar.gz" -C "$work" "$name"
echo "PACKED: $2/$name.tar.gz"
