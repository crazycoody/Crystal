#!/bin/bash
# Usage: Tests/check-routes.sh [--offscreen] [Jev-directory]
# Each session launches a fresh client and server using the same private save.
set -euo pipefail
cd "$(dirname "$0")/.."
bin="$PWD/Build/Crystal.app/Contents/MacOS/Client"
world=$(mktemp -d "$PWD/Build/route-verify.XXXXXX")
echo "RESULTS $world"
args=(--verify "$world")
if [[ "${1:-}" == --offscreen ]]; then
    args+=(--offscreen)
    shift
elif [[ "${1:-}" == --verify ]]; then
    shift
fi
args+=(--database "${1:-../Crystal.Database/Jev}")

run() {
    local stage=$1 job=$2 character=$3 log="$world/$1-$2.log"
    shift 3
    echo "$stage $job"
    if ! "$bin" "${args[@]}" --verify-session "$stage" --class "$job" >"$log" 2>&1; then
        tail -25 "$log"
        return 1
    fi
    local expected
    for expected in "$@"; do
        if ! grep -Fx "$expected" "$log"; then
            echo "Missing in $log: $expected" >&2
            return 1
        fi
    done
    grep "^ORIGINAL_CLIENT_PASS $character " "$log"
    test -s "$world/$stage/$job/progress.json"
    test -s "$world/profile/Saves/Jev/Server.MirADB"
}

run enter Warrior Aster \
    'WALK_PASS 0141 GroceryStore {X=2,Y=11} transitions=1 gold=100000'
run leave Warrior Aster \
    'INDOOR_RESTORE_PASS 0141' \
    'WALK_PASS 0 BichonProvince {X=301,Y=623} transitions=1 gold=100000'
run cave Archer Rowan \
    'WALK_PASS D710 AngledStoneTombEntrance {X=28,Y=21} transitions=2 gold=98000' \
    'WALK_PASS 3 MongchonProvince {X=304,Y=325} transitions=3 gold=98000'
echo "PASS store entry, indoor restore, village exit and cave round trip"
