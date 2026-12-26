#!/usr/bin/env bash
# Builds libcapstone.so, the only native dependency of AssetRipper, for Android.
# Usage: ANDROID_NDK_HOME=/path/to/ndk ./build-native.sh
set -euo pipefail

CAPSTONE_COMMIT=1d230532840a37ac032c6ab80128238fc930c6c1 # 4.0.2, matches the binaries in Capstone.NET
: "${ANDROID_NDK_HOME:?ANDROID_NDK_HOME must point to an Android NDK}"

output="$(cd "$(dirname "$0")" && pwd)/native"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

git init -q "$work/src"
git -C "$work/src" fetch -q --depth 1 https://github.com/capstone-engine/capstone.git "$CAPSTONE_COMMIT"
git -C "$work/src" -c advice.detachedHead=false checkout -q FETCH_HEAD
# CMake 4 rejects this obsolete policy setting.
sed -i '/cmake_policy *(SET CMP0048 OLD)/d' "$work/src/CMakeLists.txt"

build() {
	local abi="$1"
	cmake -S "$work/src" -B "$work/$abi" -G "Unix Makefiles" \
		-DCMAKE_TOOLCHAIN_FILE="$ANDROID_NDK_HOME/build/cmake/android.toolchain.cmake" \
		-DCMAKE_POLICY_VERSION_MINIMUM=3.5 \
		-DANDROID_ABI="$abi" -DANDROID_PLATFORM=26 -DCMAKE_BUILD_TYPE=Release \
		-DCAPSTONE_BUILD_STATIC=OFF -DCAPSTONE_BUILD_TESTS=OFF -DCAPSTONE_BUILD_CSTOOL=OFF \
		-DCMAKE_SHARED_LINKER_FLAGS="-Wl,-z,max-page-size=16384 -s" > "$work/$abi.log" 2>&1 \
		&& make -C "$work/$abi" -j2 >> "$work/$abi.log" 2>&1 || { cat "$work/$abi.log"; return 1; }
	mkdir -p "$output/$abi"
	cp -L "$work/$abi/libcapstone.so" "$output/$abi/libcapstone.so"
}

pids=()
for abi in arm64-v8a x86_64; do
	build "$abi" &
	pids+=($!)
done
for pid in "${pids[@]}"; do wait "$pid"; done
ls -l "$output"/*/libcapstone.so
