#!/usr/bin/env bash
set -euo pipefail

if [[ $# -lt 1 ]]; then
  echo "Usage: languages/python/launcher/test.sh <home of a Python> [linux-x64] [linux-arm64]" >&2
  echo "The home is a directory with lib/libpython3.N.so.1.0, such as the one of a Python that uv installed." >&2
  exit 2
fi

launcher="$(cd "$(dirname "$0")" && pwd)"
real_home="$(cd "$1" && pwd)"
shift
[[ $# -gt 0 ]] || set -- linux-x64 linux-arm64
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

fail() {
  echo "FAIL: $1" >&2
  exit 1
}

real_library=("$real_home"/lib/libpython3.*.so.1.0)
[[ -e "${real_library[0]}" ]] || fail "$real_home/lib has no libpython3.N.so.1.0"
real_version="$(basename "${real_library[0]}" .so.1.0)"
real_version="${real_version#libpython}"

"$launcher/../build-launcher.sh" "$work/launchers" "$@"

for platform in "$@"; do
  program="$work/launchers/$platform/python-plugin"
  case "$platform" in
    linux-x64) machine="X86-64" ;;
    linux-arm64) machine="AArch64" ;;
    *) fail "no plugin runs on the platform $platform" ;;
  esac
  readelf -h "$program" | grep -q "Machine:.*$machine" || fail "$program is not built for $machine"
  readelf -d "$program" | grep -q 'NEEDED.*\[libreeve\.so\.1\]' || fail "$program does not need libreeve.so.1"
  newest="$(readelf -W -V "$program" | grep -oP 'GLIBC_\K[0-9.]+' | sort -V | tail -n 1)"
  [[ "$(printf '%s\n' "$newest" 2.43 | sort -V | tail -n 1)" == 2.43 ]] || fail "$program needs glibc $newest, and the pool has 2.43"
  echo "PASS: the launcher for $platform needs libreeve.so.1 and glibc $newest"
done

case "$(uname -m)" in
  x86_64) host=linux-x64 ;;
  aarch64) host=linux-arm64 ;;
  *) fail "no launcher runs on $(uname -m)" ;;
esac
[[ -e "$work/launchers/$host/python-plugin" ]] || fail "the launcher that runs on this machine, $host, was not built"

mkdir "$work/host"
cc -shared -nostdlib -fPIC -Wl,-soname,libreeve.so.1 -o "$work/host/libreeve.so.1" "$launcher/../../../native/stub/reeve.c"

new_home() {
  local home="$work/$1"
  mkdir -p "$home/lib"
  echo "$home"
}

new_build() {
  local build="$work/$1" directory
  mkdir "$build"
  cp "$work/launchers/$host/python-plugin" "$build/"
  for directory in "${@:2}"; do
    mkdir "$build/$directory"
  done
  echo "$build"
}

run() {
  local home="$1" build="$2"
  status=0
  env -u PYTHONHOME -u PYTHONPATH LD_LIBRARY_PATH="$work/host" REEVE_PYTHON_HOME="$home" \
    timeout 60 "$build/python-plugin" "${@:3}" > "$work/output" 2> "$work/errors" || status=$?
}

starts_with_path() {
  local build="$1" path="$2" arguments=("${@:3}")
  run "$home" "$build" "${arguments[@]}"
  [[ ${#arguments[@]} -gt 0 ]] || arguments=(-s "$build/main.py")
  [[ "$status" == 7 ]] || fail "the launcher ended with $status instead of the 7 of the interpreter: $(cat "$work/errors")"
  diff - "$work/output" <<END || fail "the interpreter was started in another way"
$(printf 'argument %s\n' "${arguments[@]}")
PYTHONHOME $home
PYTHONPATH $path
PYTHONDONTWRITEBYTECODE 1
PYTHONUNBUFFERED 1
END
}

refuses() {
  local text
  [[ "$status" == 1 ]] || fail "the launcher ended with $status instead of refusing"
  [[ ! -s "$work/output" ]] || fail "the interpreter was started"
  for text in "$@"; do
    grep -qF -- "$text" "$work/errors" || fail "the refusal does not say '$text': $(cat "$work/errors")"
  done
}

home="$(new_home python)"
cc -std=c17 -Wall -Wextra -Werror -shared -fPIC -o "$home/lib/libpython3.14.so.1.0" "$launcher/test-python.c"

build="$(new_build one-version packages)"
starts_with_path "$build" "$build/packages"
echo "PASS: the launcher starts main.py with packages on the path"

starts_with_path "$build" "$build/packages" -c "print('a b')" --more ""
echo "PASS: with arguments the launcher is the interpreter"

build="$(new_build several-versions packages packages-cp313 packages-cp314 packages-cp315)"
starts_with_path "$build" "$build/packages-cp314:$build/packages"
echo "PASS: the packages for the version of the interpreter come before the others"

run "$home" "$(new_build other-versions packages packages-cp313 packages-cp315)"
refuses "Python 3.14" "packages-cp314"
echo "PASS: a build with packages for other versions only is refused"

build="$(new_build refused packages)"
status=0
env -u REEVE_PYTHON_HOME LD_LIBRARY_PATH="$work/host" "$build/python-plugin" > "$work/output" 2> "$work/errors" || status=$?
refuses "REEVE_PYTHON_HOME is not set" "needs a Reeve that runs Python plugins"
echo "PASS: a start without REEVE_PYTHON_HOME is refused"

run "$work/missing" "$build"
refuses "$work/missing/lib"
empty="$(new_home empty)"
run "$empty" "$build"
refuses "$empty/lib" "libpython3."
echo "PASS: a home without a library of Python is refused"

damaged="$(new_home damaged)"
echo "no library" > "$damaged/lib/libpython3.14.so.1.0"
run "$damaged" "$build"
refuses "cannot be loaded" "$damaged/lib/libpython3.14.so.1.0"
foreign="$(new_home foreign)"
cp "$work/host/libreeve.so.1" "$foreign/lib/libpython3.14.so.1.0"
run "$foreign" "$build"
refuses "cannot be started" "Py_BytesMain"
echo "PASS: a library that is not a Python is refused"

own="packages-cp${real_version/./}"
build="$(new_build real packages "$own")"
echo 'origin = "packages"' | tee "$build/packages/pure.py" > "$build/packages/both.py"
echo "origin = \"$own\"" > "$build/$own/both.py"
cat > "$build/main.py" <<'END'
import ctypes
import subprocess
import sys

import both
import pure

ctypes.CDLL("libreeve.so.1").reeve_sdk_version
print(f"{sys.version_info.major}.{sys.version_info.minor}", sys.prefix, pure.origin, both.origin)
subprocess.run([sys.executable, "-c", "import both, sys; print(sys.argv[1:], both.origin)", "child"], check=True)
sys.exit(3)
END
run "$real_home" "$build"
[[ "$status" == 3 ]] || fail "Python $real_version ended with $status instead of the 3 of main.py: $(cat "$work/errors")"
diff - "$work/output" <<END || fail "Python $real_version ran main.py in another way"
$real_version $real_home packages $own
['child'] $own
END
echo "PASS: Python $real_version runs main.py, and a child Python, with the packages of its version first"

cc -std=gnu17 -Wall -Wextra -Werror -shared -fPIC -pthread -Wl,-soname,libreeve.so.1 -I "$launcher/../../../native/include" \
  -o "$work/host/libreeve.so.1" "$launcher/../tests/stand_in.c"
build="$(new_build workers packages)"
cp -r "$launcher/../reeve" "$build/packages/"
echo '{"pluginTypeId": "workers", "declared": {"factory": null, "parts": {}}}' > "$build/reeve-native.json"
cat > "$build/main.py" <<'END'
import asyncio
import multiprocessing
from concurrent.futures import ProcessPoolExecutor

import reeve


def square(number):
    return number * number


class Workers(reeve.Plugin):
    @classmethod
    async def block_execute(cls, host, request):
        outputs = {}
        for method in ("spawn", "forkserver"):
            with ProcessPoolExecutor(1, multiprocessing.get_context(method)) as workers:
                outputs[method] = await asyncio.get_running_loop().run_in_executor(workers, square, 7)
        return {"outputs": outputs}


if __name__ == "__main__":
    reeve.run(Workers)
END
mkfifo "$work/events"
{
  printf 'work\x1f\x1fblock.execute\x1f{}\x1e'
  while IFS= read -r -d $'\x1e' event && [[ "$event" != ok* && "$event" != fail* ]]; do :; done
  tr '\037' ' ' <<< "$event" > "$work/answer"
} < "$work/events" | STAND_IN_EVENTS=3 run "$real_home" "$build" 3> "$work/events"
grep -qF '{"outputs": {"spawn": 49, "forkserver": 49}}' "$work/answer" ||
  fail "the processes that a plugin starts did not work: $(cat "$work/answer" "$work/errors")"
echo "PASS: a plugin on Python $real_version has work done in processes of its own"
