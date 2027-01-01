#!/bin/bash
# Two independent game and server processes. The second runs the normal Jev world.
set -euo pipefail
cd "$(dirname "$0")/.."
world=$(mktemp -d "$PWD/Build/hunt-verify.XXXXXX")
echo "RESULTS $world"
args=(--verify "$world" --class Archer)
if [[ "${1:-}" == --offscreen ]]; then
    args+=(--offscreen)
    shift
elif [[ "${1:-}" == --verify ]]; then
    shift
fi
args+=(--database "${1:-../Crystal.Database/Jev}")
for stage in hunt return-hunt; do
    log="$world/$stage.log"
    if ! Build/Crystal.app/Contents/MacOS/Client "${args[@]}" --verify-session "$stage" >"$log" 2>&1; then
        tail -24 "$log"
        exit 1
    fi
    grep '^ORIGINAL_CLIENT_PASS Rowan ' "$log"
    if [[ $stage == hunt ]]; then
        grep '^HUNT_PASS BugBat xp=5 BugShell=1 ' "$log"
        for frame in target drop approach pickup bag; do test -s "$world/hunt/Archer/$frame.png"; done
    else
        grep '^NORMAL_WORLD_PASS restored XP=5 BugShell=1' "$log"
        grep '^RESTORE_PASS Archer ' "$log"
        test -s "$world/return-hunt/Archer/restored.png"
    fi
done
cmp "$world/hunt/Archer/progress.json" "$world/return-hunt/Archer/progress.json"
echo 'PASS kill, drop, click-to-pickup, XP, normal world restore'
