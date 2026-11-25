#!/usr/bin/env bash
set -euo pipefail
project_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
cd "$project_root"
if ! command -v dotnet >/dev/null 2>&1; then
    echo 'Install the .NET 10 SDK first. See README.zh-CN.md.' >&2
    exit 1
fi

case "${3:-host}" in
    host) dotnet run --project tests/LogicCircuit.Core.Checks/LogicCircuit.Core.Checks.csproj -c Release ;;
    device) echo "Device verification selected. Run the full checks in the Android app after installation." ;;
    *) echo "Verification target must be host or device." >&2; exit 2 ;;
esac
build_args=(build src/LogicCircuit.Android/LogicCircuit.Android.csproj -c Debug -f net10.0-android -t:SignAndroidPackage)
if [[ -n "${1:-}" ]]; then build_args+=("-p:AndroidSdkDirectory=$1"); fi
if [[ -n "${2:-}" ]]; then build_args+=("-p:JavaSdkDirectory=$2"); fi
dotnet "${build_args[@]}"

shopt -s globstar nullglob
apk_files=(src/LogicCircuit.Android/bin/Debug/net10.0-android/android-arm64/*-Signed.apk)
if [[ ${#apk_files[@]} -ne 1 ]]; then
    echo 'Expected one signed APK; inspect src/LogicCircuit.Android/bin/Debug.' >&2
    exit 1
fi
mkdir -p artifacts
cp -- "${apk_files[0]}" artifacts/logiccircuit-android-debug.apk
echo "Signed debug APK: $project_root/artifacts/logiccircuit-android-debug.apk"
