#!/bin/bash
# Two independent game and server processes. The second runs the normal Jev world.
set -euo pipefail
cd "$(dirname "$0")/.."
world=$(mktemp -d "$PWD/Build/revive-verify.XXXXXX")
echo "RESULTS $world"
args=(--verify "$world" --class Wizard)
if [[ "${1:-}" == --offscreen ]]; then
    args+=(--offscreen)
    shift
elif [[ "${1:-}" == --verify ]]; then
    shift
fi
args+=(--database "${1:-../Crystal.Database/Jev}")
for stage in revive return-revive; do
    log="$world/$stage.log"
    if ! Build/Crystal.app/Contents/MacOS/Client "${args[@]}" --verify-session "$stage" >"$log" 2>&1; then
        tail -24 "$log"
        exit 1
    fi
    grep '^ORIGINAL_CLIENT_PASS Ember ' "$log"
    if [[ $stage == revive ]]; then
        grep '^REVIVE_PASS ' "$log"
        for frame in death wait revival walk; do test -s "$world/revive/Wizard/$frame.png"; done
    else
        grep '^REVIVE_RESTORE_PASS ' "$log"
        grep '^RESTORE_PASS Wizard ' "$log"
        test -s "$world/return-revive/Wizard/restored.png"
    fi
done
cmp "$world/revive/Wizard/progress.json" "$world/return-revive/Wizard/progress.json"
echo 'PASS death, wait, town revival, movement, normal world restore'
