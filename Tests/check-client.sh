#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
opts=(-c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -p:UsedAvaloniaProducts=)
dotnet build Client/Client.csproj -f net8.0 "${opts[@]}"
dotnet build Client/Client.csproj -f net8.0-windows7.0 -r win-x64 --no-self-contained "${opts[@]}"
for test in MacAssets MacDrawing MacHero MacCreatures MacInput MacInventory MacNetwork MacShop MacQuests CombatDamage ItemSecurity; do
    dotnet build "Tests/$test" "${opts[@]}"
    dotnet "Tests/$test/bin/Release/net8.0/$test.dll"
    if [[ "$test" == MacInventory ]]; then
        dotnet Tests/MacInventory/bin/Release/net8.0/MacInventory.dll --library
    fi
done
if [[ "${1:-}" == --verify || "${1:-}" == --offscreen ]]; then
    dotnet build Tests/MacTerrain "${opts[@]}"
    dotnet Tests/MacTerrain/bin/Release/net8.0/MacTerrain.dll Build/terrain "${2:-../Crystal.Database/Jev}"
    Client/Platform/build-mac.sh
    root="$PWD/Build/app-verify"
    args=(--database "${2:-../Crystal.Database/Jev}")
    if [[ "$1" == --offscreen ]]; then
        args+=(--offscreen)
        root="$PWD/Build/offscreen-verify"
    fi
    for job in Warrior Wizard Taoist Assassin Archer; do
        dest="$root"
        if [[ "$job" != Warrior ]]; then dest="$root/$job"; fi
        Build/Crystal.app/Contents/MacOS/Client --verify "$dest" --class "$job" \
            "${args[@]}" 2>&1 | tee "$dest.log"
        grep -q '^ORIGINAL_CLIENT_PASS ' "$dest.log"
        case "$job" in
            Warrior)
                grep -q '^BASIC_ATTACK_PASS hits=3 ' "$dest.log"
                grep -q '^ASSET_WINDOW_PASS' "$dest.log"
                test -s "$dest/assets.png"
                grep -q '^MAP_SEARCH_PASS .*Assistant_Jane ' "$dest.log"
                grep -q '^POTION_PASS ' "$dest.log" ;;
            Wizard) grep -q '^HELP_PASS ' "$dest.log" && grep -q '^TRADE_PASS ' "$dest.log" || exit 1 ;;
            Taoist) grep -q '^QUEST_PASS ' "$dest.log" ;;
            Archer) grep -q '^TRAVEL_PASS ' "$dest.log" ;;
        esac
    done
    codesign --verify --deep --strict Build/Crystal.app
fi
