#!/usr/bin/env bash
# Builds the C face on Filament (OpenFPS.Native/Filament/native) into lib/libopenfps_filament.so (docs/GRAPHICS.md,
# stage 0). Filament's Linux release is compiled against LLVM's libc++, which most Linux machines lack, so libc++
# is built from LLVM's source as static, position-independent archives and linked into the library: a player needs
# nothing installed. Everything downloaded or built goes under CACHE, never into the checkout. Pinned to the last
# twelve cores at low priority, as tools/build-local.sh is.
#
#   tools/build-filament.sh [CACHE]        CACHE defaults to ~/.cache/openfps-build
set -euo pipefail
REPO="$(cd "$(dirname "$0")/.." && pwd)"
CACHE="${1:-$HOME/.cache/openfps-build}"

FILAMENT_VERSION=1.81.1
FILAMENT_SHA256=1ef1d493f43a992d7d3540dbc1974f50df8d17359850f12393e96d1ad4cefc1e
LLVM_VERSION=22.1.8
LLVM_SHA256=922f1817a0df7b1489272d18134ee0087a8b068828f87ac63b9861b1a9965888

CORES=12
LAST=$(( $(nproc) - 1 )); FIRST=$(( LAST - CORES + 1 )); [ "$FIRST" -lt 0 ] && FIRST=0
pinned() { taskset -c "$FIRST-$LAST" nice -n 10 "$@"; }

fetch() {   # url, file, sha256
    if [ ! -f "$2" ]; then mkdir -p "$(dirname "$2")"; curl -sSL -o "$2.part" "$1"; mv "$2.part" "$2"; fi
    echo "$3  $2" | sha256sum -c --quiet -
}

# Filament's release: headers, static libraries and matc.
FILAMENT_TGZ="$CACHE/filament-dl/filament-v$FILAMENT_VERSION-linux.tgz"
FILAMENT_DIR="$CACHE/filament-v$FILAMENT_VERSION/filament"
fetch "https://github.com/google/filament/releases/download/v$FILAMENT_VERSION/filament-v$FILAMENT_VERSION-linux.tgz" \
      "$FILAMENT_TGZ" "$FILAMENT_SHA256"
[ -d "$FILAMENT_DIR" ] || { mkdir -p "$CACHE/filament-v$FILAMENT_VERSION"; tar -xzf "$FILAMENT_TGZ" -C "$CACHE/filament-v$FILAMENT_VERSION"; }

# libc++ and libc++abi, static and position-independent, from the LLVM release that matches no particular compiler:
# any clang can build them.
LLVM_TXZ="$CACHE/llvm-dl/llvm-project-$LLVM_VERSION.src.tar.xz"
LLVM_SRC="$CACHE/llvm-dl/llvm-project-$LLVM_VERSION.src"
LIBCXX="$CACHE/libcxx-$LLVM_VERSION"
if [ ! -f "$LIBCXX/lib/libc++.a" ]; then
    fetch "https://github.com/llvm/llvm-project/releases/download/llvmorg-$LLVM_VERSION/llvm-project-$LLVM_VERSION.src.tar.xz" \
          "$LLVM_TXZ" "$LLVM_SHA256"
    [ -d "$LLVM_SRC/libc" ] || tar -xJf "$LLVM_TXZ" -C "$CACHE/llvm-dl" \
        "llvm-project-$LLVM_VERSION.src/"{runtimes,libc,libcxx,libcxxabi,libunwind,cmake,llvm/cmake,llvm/utils/llvm-lit,third-party}
    pinned cmake -S "$LLVM_SRC/runtimes" -B "$CACHE/libcxx-build" -G Ninja -DCMAKE_BUILD_TYPE=Release \
        -DCMAKE_C_COMPILER=clang -DCMAKE_CXX_COMPILER=clang++ \
        -DLLVM_ENABLE_RUNTIMES="libcxx;libcxxabi" \
        -DLIBCXX_ENABLE_SHARED=OFF -DLIBCXXABI_ENABLE_SHARED=OFF -DLIBCXX_ENABLE_STATIC_ABI_LIBRARY=ON \
        -DLIBCXXABI_USE_LLVM_UNWINDER=OFF -DCMAKE_POSITION_INDEPENDENT_CODE=ON \
        -DLIBCXX_INCLUDE_TESTS=OFF -DLIBCXXABI_INCLUDE_TESTS=OFF -DLIBCXX_INCLUDE_BENCHMARKS=OFF \
        -DCMAKE_INSTALL_PREFIX="$LIBCXX"
    pinned ninja -C "$CACHE/libcxx-build" -j"$CORES" install-cxx install-cxxabi
fi

# The library itself, in a build folder of this checkout's own: CMake refuses a folder made from another worktree.
SHIM="$CACHE/filament-shim-$(printf %s "$REPO" | sha1sum | cut -c1-8)"
pinned cmake -S "$REPO/OpenFPS.Native/Filament/native" -B "$SHIM" -G Ninja -DCMAKE_BUILD_TYPE=Release \
    -DCMAKE_CXX_COMPILER=clang++ -DFILAMENT_DIR="$FILAMENT_DIR" -DLIBCXX_DIR="$LIBCXX"
pinned ninja -C "$SHIM" -j"$CORES"
cp "$SHIM/libopenfps_filament.so" "$REPO/lib/"
echo "lib/libopenfps_filament.so from Filament $FILAMENT_VERSION"
