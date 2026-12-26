#!/usr/bin/env bash
# Builds the release APK.
# Usage: scripts/build-apk.sh <version> <output directory> [extra msbuild arguments]
#
# The APK is signed with the release key when these variables are set, otherwise with a temporary debug key:
#   ANDROID_KEYSTORE_BASE64, ANDROID_KEYSTORE_PASSWORD, ANDROID_KEY_ALIAS, ANDROID_KEY_PASSWORD
set -euo pipefail

version="$1"
output="$2"
shift 2

if [[ ! "$version" =~ ^([0-9]+)\.([0-9]+)\.([0-9]+)(-.*)?$ ]]; then
	echo "Invalid version: $version" >&2
	exit 1
fi
version_code=$((10#${BASH_REMATCH[1]} * 1000000 + 10#${BASH_REMATCH[2]} * 1000 + 10#${BASH_REMATCH[3]}))
# Android requires a positive version code.
if ((version_code == 0)); then version_code=1; fi

root="$(cd "$(dirname "$0")/.." && pwd)"
project="$root/Source/AssetRipper.GUI.Android"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

args=(-c Release "-p:ApplicationDisplayVersion=$version" "-p:ApplicationVersion=$version_code")
if [[ -n "${ANDROID_HOME:-}" ]]; then
	args+=("-p:AndroidSdkDirectory=$ANDROID_HOME")
fi
if [[ -n "${ANDROID_KEYSTORE_BASE64:-}" ]]; then
	: "${ANDROID_KEYSTORE_PASSWORD:?}" "${ANDROID_KEY_ALIAS:?}"
	export ANDROID_KEYSTORE_PASSWORD ANDROID_KEY_PASSWORD="${ANDROID_KEY_PASSWORD:-$ANDROID_KEYSTORE_PASSWORD}"
	base64 -d <<< "$ANDROID_KEYSTORE_BASE64" > "$work/release.keystore"
	args+=(
		-p:AndroidKeyStore=true
		"-p:AndroidSigningKeyStore=$work/release.keystore"
		"-p:AndroidSigningKeyAlias=$ANDROID_KEY_ALIAS"
		-p:AndroidSigningStorePass=env:ANDROID_KEYSTORE_PASSWORD
		-p:AndroidSigningKeyPass=env:ANDROID_KEY_PASSWORD
	)
else
	message="No signing key is configured. The APK is signed with a temporary key and cannot be installed as an update."
	if [[ -n "${GITHUB_ACTIONS:-}" ]]; then echo "::warning::$message"; else echo "$message" >&2; fi
fi

dotnet publish "$project" "${args[@]}" -o "$work/publish" "$@"
mkdir -p "$output"
cp "$work"/publish/*-Signed.apk "$output/AssetRipper-android-$version.apk"
ls -l "$output"
