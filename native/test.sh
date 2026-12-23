#!/usr/bin/env bash
set -euo pipefail

native="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

fail() {
  echo "FAIL: $1" >&2
  exit 1
}

needs_the_library() {
  local program="$1"
  readelf -d "$program" | grep -q 'NEEDED.*\[libreeve\.so\.1\]' || fail "$program does not need libreeve.so.1"
}

"$native/build-stub.sh" "$work/stub"
"$native/build-stub.sh" "$work/again" > "$work/log"
diff -r "$work/stub" "$work/again" || fail "two builds of the stub differ"
echo "PASS: two builds of the stub are the same"

clang -E -P "$native/include/reeve.h" | grep -oP '\breeve_\w+(?=\()' | sort -u > "$work/declared"
[[ -s "$work/declared" ]] || fail "no function was found in reeve.h"

for platform in linux-x64 linux-arm64; do
  library="$work/stub/$platform/libreeve.so.1"
  readelf -d "$library" | grep -q 'SONAME.*\[libreeve\.so\.1\]' || fail "$library has another soname"
  readelf -W --dyn-syms "$library" | awk '$5 == "GLOBAL" && $7 != "UND" { print $8 }' | sort > "$work/exported"
  diff "$work/declared" "$work/exported" || fail "the exports of $platform are not the functions of reeve.h"
  echo "PASS: the stub for $platform has the soname and the $(wc -l < "$work/declared") functions of reeve.h"
done

for language in c:c11 c++:c++17; do
  program="$work/plugin-${language#*:}"
  clang --target=x86_64-linux-gnu -x "${language%%:*}" -std="${language#*:}" -Wall -Wextra -Wpedantic -Werror \
    -I "$native/include" -o "$program" "$native/example/plugin.c" \
    -L "$work/stub/linux-x64" -l:libreeve.so.1
  needs_the_library "$program"
  echo "PASS: the example compiles as ${language#*:} and links against the stub for linux-x64"
done

{
  echo '#include "reeve.h"'
  echo 'void (*const functions[])(void) = {'
  sed 's/.*/  (void (*)(void))&,/' "$work/declared"
  echo '};'
  echo 'void _start(void) {}'
} > "$work/every-function.c"
clang --target=aarch64-linux-gnu -std=c11 -Wall -Werror -ffreestanding -nostdlib -fuse-ld=lld \
  -I "$native/include" -o "$work/every-function" "$work/every-function.c" \
  -L "$work/stub/linux-arm64" -l:libreeve.so.1
needs_the_library "$work/every-function"
echo "PASS: a program that uses every function links against the stub for linux-arm64"

"$native/pack.sh" 0.0.0 "$work/archive" > "$work/log"
mkdir "$work/unpacked"
tar -xzf "$work/archive/reeve-native-0.0.0.tar.gz" -C "$work/unpacked"
(
  cd "$work/unpacked/reeve-native-0.0.0"
  grep -oP '\]\(\K(?!https:|#)[^)#]+' README.md | while read -r file; do
    [[ -e "$file" ]] || fail "the README in the archive names $file, which is not in it"
  done
  cc -std=c11 -Wall -Wextra -Werror -I include -o build/acme-thermometer example/plugin.c -L build/linux-x64 -l:libreeve.so.1
  needs_the_library build/acme-thermometer
)
echo "PASS: the example compiles and links with the archive alone"
