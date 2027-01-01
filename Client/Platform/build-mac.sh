#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/../.."
rid="${RID:-osx-arm64}"
mkdir -p "$PWD/Build"
stage=$(mktemp -d "${TMPDIR:-/tmp}/crystal-publish.XXXXXX")
app="$stage/Crystal.app"
mkdir -p "$app/Contents/"{MacOS,Helpers,Resources}
publish() {
    dotnet publish "$1" -f net8.0 -c Release -r "$rid" --self-contained true -p:PublishSingleFile=true -p:DebugType=None -o "$2" \
      --disable-build-servers -m:1 -p:UseSharedCompilation=false -p:UsedAvaloniaProducts= -p:NuGetAudit=false
}
publish Client/Client.csproj "$app/Contents/MacOS"
publish Tests/MacWorld "$app/Contents/Helpers"
mv "$app/Contents/MacOS/Localization" "$app/Contents/MacOS/MIR2.ICO" "$app/Contents/Resources/"
cp LICENSE* THIRD-PARTY-NOTICES.md "$app/Contents/Resources/"
cp Client/Platform/Info.plist "$app/Contents/Info.plist"
codesign --force --deep --sign - "$app"
codesign --verify --deep --strict "$app"
if [[ -e "$PWD/Build/Crystal.app" ]]; then
    mv "$PWD/Build/Crystal.app" "$stage/previous.app"
fi
mv "$app" "$PWD/Build/Crystal.app"
echo "$PWD/Build/Crystal.app"
