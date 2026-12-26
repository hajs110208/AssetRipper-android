#!/usr/bin/env bash
# Tests an APK built with -p:SmokeTest=true on a running emulator or device.
# Usage: scripts/smoke-test.sh <apk> <unity bundle> <artifact directory>
set -euo pipefail

apk="$1"
bundle="$2"
artifacts="$3"
package=io.github.hajs110208.assetripper
input=/sdcard/Download/smoke-input
output=/sdcard/Download/smoke-output
port=18080
mkdir -p "$artifacts"

finish() {
	adb logcat -d > "$artifacts/logcat.txt" 2>/dev/null || true
	adb exec-out screencap -p > "$artifacts/end.png" 2>/dev/null || true
	adb pull "/sdcard/Android/data/$package/files" "$artifacts/files" > /dev/null 2>&1 || true
}
trap finish EXIT

fail() {
	echo "FAIL: $*" >&2
	adb logcat -d -t 400 | grep -E "AssetRipper|DOTNET|mono|AndroidRuntime|DEBUG" | tail -60 >&2 || true
	exit 1
}

request() {
	curl -sS --max-time 180 -b AssetRipperToken=smoke-test "$@"
}

adb install -r -g "$apk"
adb shell appops set "$package" MANAGE_EXTERNAL_STORAGE allow
adb shell "rm -rf $input $output; mkdir -p $input"
adb push "$bundle" "$input/sample.bundle" > /dev/null
adb logcat -c
adb shell monkey -p "$package" -c android.intent.category.LAUNCHER 1 > /dev/null

address=""
for _ in $(seq 60); do
	address="$(adb logcat -d -s AssetRipper:I | grep -oE 'http://127\.0\.0\.1:[0-9]+' | head -1 || true)"
	[[ -n "$address" ]] && break
	sleep 1
done
[[ -n "$address" ]] || fail "The server did not start"
echo "ok: server started at $address"

adb logcat -d -s AssetRipper:I | grep -q "Capstone 4" || fail "libcapstone.so was not loaded"
echo "ok: capstone loaded"

adb forward "tcp:$port" "tcp:${address##*:}" > /dev/null
base="http://127.0.0.1:$port"

[[ "$(curl -s -o /dev/null -w '%{http_code}' "$base/")" == 403 ]] || fail "A request without the token was accepted"
[[ "$(request -o /dev/null -w '%{http_code}' "$base/")" == 200 ]] || fail "The home page is not available"
echo "ok: access token"

visible=false
for _ in $(seq 20); do
	adb shell uiautomator dump /sdcard/ui.xml > /dev/null 2>&1 || true
	if adb shell cat /sdcard/ui.xml 2>/dev/null | grep -q "Welcome"; then visible=true; break; fi
	sleep 1
done
adb exec-out screencap -p > "$artifacts/home.png"
$visible || fail "The home page is not shown in the app"
echo "ok: home page is shown"

request -o /dev/null --data-urlencode "Path=$input/sample.bundle" "$base/LoadFile"
request "$base/" | grep -q "btn btn-success" || fail "The bundle was not loaded"
echo "ok: bundle loaded"

request -o /dev/null --data-urlencode "Path=/sdcard/Download" "$base/Export/PrimaryContent"
adb shell "[ -f $input/sample.bundle ]" || fail "Exporting to a protected folder deleted its content"
echo "ok: protected folder"

for kind in PrimaryContent UnityProject; do
	request -o /dev/null --data-urlencode "Path=$output/$kind" "$base/Export/$kind"
	files="$(adb shell find "$output/$kind" -type f | tr -d '\r')"
	echo "$files" > "$artifacts/$kind.txt"
	grep -q "\.png$" <<< "$files" || fail "$kind did not export a texture"
	echo "ok: $kind exported $(wc -l <<< "$files") files"
done

adb shell pidof "$package" > /dev/null || fail "The app is not running anymore"
echo "All checks passed"
