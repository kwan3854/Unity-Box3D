#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
if ! command -v cmake >/dev/null && [[ -x .venv/bin/cmake ]]; then
    export PATH="$root/.venv/bin:$PATH"
fi
if [[ ! -f native/box3d/CMakeLists.txt ]]; then
    git submodule update --init --recursive -- native/box3d
fi

args=(-DCMAKE_BUILD_TYPE=Release -DBUILD_TESTING=ON)
case "$(uname -s)" in
    Darwin)
        platform=macOS
        binary=libbox3d_unity.dylib
        archs=arm64
        if printf 'int main(void){return 0;}\n' | xcrun clang -arch x86_64 -x c - -o /dev/null 2>/dev/null; then
            archs='arm64;x86_64'
        fi
        args+=("-DCMAKE_OSX_ARCHITECTURES=$archs" -DCMAKE_OSX_DEPLOYMENT_TARGET=12.0)
        ;;
    Linux)
        platform=Linux
        binary=libbox3d_unity.so
        ;;
    MINGW*|MSYS*|CYGWIN*)
        platform=Windows
        binary=box3d_unity.dll
        args+=(-A x64)
        ;;
    *) echo "Unsupported build host" >&2; exit 1 ;;
esac

build="build/$platform"
stage="Packages/com.kwanjoong.box3d/Runtime/Plugins/$platform"
cmake -S native -B "$build" "${args[@]}"
cmake --build "$build" --config Release --parallel
src="$build/$binary"
if [[ -f "$build/Release/$binary" ]]; then
    src="$build/Release/$binary"
fi
mkdir -p "$stage"
cp "$src" "$stage/$binary"
if [[ "$platform" == macOS ]]; then
    install_name_tool -id "@rpath/$binary" "$stage/$binary"
    codesign --force --sign - "$stage/$binary"
    codesign --verify --all-architectures "$stage/$binary"
    otool -D "$stage/$binary"
else
    cp "scripts/plugin-meta/$binary.meta" "$stage/$binary.meta"
fi
test -s "$stage/$binary.meta"
echo "Staged $stage/$binary"
