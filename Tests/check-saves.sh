#!/bin/bash
# Run against an already packaged app. Every invocation starts a new private world.
set -euo pipefail
cd "$(dirname "$0")/.."
bin="$PWD/Build/Crystal.app/Contents/MacOS/Client"
world=$(mktemp -d "$PWD/Build/save-verify.XXXXXX")
echo "RESULTS $world"
args=(--verify "$world" --database "${2:-../Crystal.Database/Jev}")
if [[ "${1:-}" == --offscreen ]]; then args+=(--offscreen); fi
run() {
    local stage=$1 job=$2 log="$world/$1-$2.log"
    echo "$stage $job"
    if ! "$bin" "${args[@]}" --verify-session "$stage" --class "$job" >"$log" 2>&1; then
        tail -25 "$log"
        return 1
    fi
    grep -q '^ORIGINAL_CLIENT_PASS ' "$log"
    if [[ "$stage" != play ]]; then grep "^RESTORE_PASS $job " "$log"; fi
    test -s "$world/$stage/$job/progress.json"
    test -s "$world/profile/Saves/Jev/Server.MirADB"
}
for job in Warrior Wizard Taoist Assassin Archer; do run play "$job"; done
grep -q '^DELIVERY_SAVED_PENDING ' "$world/play-Taoist.log"
for job in Warrior Wizard Taoist Assassin Archer; do run resume "$job"; done
grep -q '^QUEST_PASS ' "$world/resume-Taoist.log"
run reward Taoist
echo "PASS persisted profiles, key assignments, inventory, balance, location, tracking and rewards"
