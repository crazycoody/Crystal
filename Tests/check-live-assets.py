#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
"""Verify an existing installation with fresh local profiles and no screenshots."""
import argparse
import configparser
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--client", type=Path, required=True)
    parser.add_argument("--database", type=Path, required=True)
    parser.add_argument("--assets", type=Path, required=True)
    parser.add_argument("--results", type=Path)
    parser.add_argument("--offscreen", action="store_true")
    args = parser.parse_args()
    db = args.database.resolve(strict=True)
    if not (db / "Server.MirDB").is_file():
        parser.error("--database must point to the Jev directory")
    client = args.client.resolve(strict=True)
    assets = args.assets.resolve(strict=True)
    env = {k: v for k, v in os.environ.items() if k not in
           ("CRYSTAL_ASSETS", "CRYSTAL_DATABASE", "CRYSTAL_LOCAL_SERVER")}
    out = Path(tempfile.mkdtemp(prefix="live-assets-", dir=args.results)).resolve()
    print("RESULTS", out, flush=True)

    def execute(name, flags, markers):
        log = out / (name + ".log")
        with log.open("wb") as stream:
            status = subprocess.run([client, "--assets", assets, *flags], env=env, timeout=180,
                                    stdout=stream, stderr=subprocess.STDOUT)
        text = log.read_text(encoding="utf-8", errors="replace")
        missing = [m for m in markers if m not in text]
        if status.returncode or missing or "Cannot load " in text or "ORIGINAL_CLIENT_FAIL" in text:
            raise RuntimeError(f"{name}: exit={status.returncode}, missing={missing}. See {log}")
        return text

    execute("world", ["--check-world-assets"], ["WORLD_ASSETS_READY"])
    report = execute("libraries", ["--check-assets"], ["LIB_CHECK files=", "invalidSamples=0 missingCore=0"])
    print(report.splitlines()[-1], flush=True)

    def run(name, job, markers, session=None, profile=None, extra=()):
        flags = ["--verify", out / (profile or name), "--database", db, "--metrics-only"]
        flags.extend(extra)
        if args.offscreen:
            flags.append("--offscreen")
        if job:
            flags.extend(["--class", job])
        if session:
            flags.extend(["--verify-session", session])
        if session == "switch":
            flags.append("--verify-display")
            markers = [*markers, "ORIGINAL_EFFECT_PASS flight="]
            if sys.platform == "darwin":
                markers = [*markers, "WHEEL_PASS", "COMMAND_PASS"]
        text = execute(name, flags, ["ORIGINAL_CLIENT_PASS ", *markers])
        if session in ("create", "rejoin") or name == "Warrior":
            # Observe actual sprite submissions, not just header reads or cached textures.
            draw = re.search(r"^LIB_DRAW map=(\S+) player=(\S+) monster=(\S+)", text, re.M)
            required = [r"Data/Map/.*/(?:Sm)?Tiles\w*\.Lib#\d+", r"Data/CArmour/\d+\.Lib#\d+"]
            if name == "Warrior":
                required.append(r"Data/Monster/\d+\.Lib#\d+")
            if not draw or not all(re.fullmatch(pattern, sample, re.I)
                                   for pattern, sample in zip(required, draw.groups())):
                raise RuntimeError(f"{name}: missing installed world draws. See {out / (name + '.log')}")
            print(f"{name} {draw[0]}", flush=True)
        if session in ("create", "rejoin"):
            packet = json.loads(next(line[len("START_STATS "):] for line in text.splitlines()
                                     if line.startswith("START_STATS ")))
            stats = configparser.ConfigParser(interpolation=None)
            stats.read(db / f"Configs/BaseStats{job}.ini", encoding="utf-8-sig")
            for key in ("HP", "MP", "MinDC", "MaxDC", "Agility", "Accuracy"):
                if packet[key]["Formula"] != stats[key]["Formula"] or any(
                    packet[key][field] != stats.getfloat(key, field) for field in ("Base", "Gain", "GainRate", "Max")
                ):
                    raise RuntimeError(f"{job} received {key} differs from Jev")
            xp = configparser.ConfigParser(interpolation=None)
            xp.read(db / "Configs/ExpList.ini", encoding="utf-8-sig")
            if f" maxXP={xp.getint('Exp', 'Level1')} " not in text:
                raise RuntimeError(f"{job} first level target differs from Jev")
        cache = re.search(r"SPRITE_CACHE count=(\d+) bytes=(\d+) peak=(\d+) evictions=(\d+)", text)
        if not cache or not 0 < int(cache[2]) <= int(cache[3]):
            raise RuntimeError(f"{name}: missing or invalid sprite counters")
        print(f"PASS {name} {cache[0]}", flush=True)
        return text

    config = configparser.ConfigParser(interpolation=None, strict=False)
    config.read(db / "Configs/Setup.ini", encoding="utf-8-sig")
    restricted = all(not config.getboolean("Permission", "AllowCreate" + job, fallback=True)
                     for job in ("Assassin", "Archer"))
    for job in ("Warrior", "Wizard", "Taoist"):
        markers = ["NEW_PLAYER_PASS create " + job]
        extra = []
        if job == "Warrior" and restricted:
            markers.append("RESTRICTED_JOBS_PASS")
            extra.append("--verify-restricted-jobs")
        run("create-" + job, job, markers, session="create", profile="accounts-" + job, extra=extra)
        run("rejoin-" + job, job, ["NEW_PLAYER_PASS rejoin " + job], session="rejoin", profile="accounts-" + job)
    run("chat", "Wizard", ["WHISPER_PASS", "CHAT_REPLY_PASS"], session="chat", profile="accounts-Wizard")
    wizard = out / "accounts-Wizard"
    if (wizard / "create/Wizard/progress.json").read_bytes() != (wizard / "chat/Wizard/progress.json").read_bytes():
        raise RuntimeError("The chat session changed character progress")
    run("bag", "Taoist", ["BAG_TAB_PASS moves=4 simultaneous=2"], session="bag", profile="accounts-Taoist")
    run("return-bag", "Taoist", ["NEW_PLAYER_PASS return-bag Taoist"], session="return-bag", profile="accounts-Taoist")
    # Compare the persisted items independently of the client's reply checks.
    def bag_progress(phase):
        path = out / "accounts-Taoist" / phase / "Taoist" / "progress.json"
        return json.loads(path.read_text(encoding="utf-8"))

    expected = bag_progress("create")
    slots = {item["slot"]: item for item in expected["bag"]}
    slots[6]["slot"], slots[7]["slot"] = 7, 6
    expected["bag"].sort(key=lambda item: item["slot"])
    if expected != bag_progress("bag") or expected != bag_progress("return-bag"):
        raise RuntimeError("Bag tab moves did not persist exactly the two expected slot changes")
    print("BAG_RESTORE_PASS slots 6 and 7 exchanged, other progress unchanged", flush=True)
    run("equip", "Warrior", ["INTERRUPTED_PRESS_PASS", "GEAR_PASS", "SAME_ACCOUNT_PASS"],
        session="equip", profile="accounts-Warrior")
    run("return-equip", "Warrior", ["EQUIPMENT_RESTORE_PASS"], session="return-equip", profile="accounts-Warrior")
    for phase, marker in (("store", "SHARED_STORAGE_PASS"), ("withdraw", "WITHDRAW_PASS"),
                          ("return-withdraw", "STORAGE_RESTORE_PASS")):
        run(phase, "Warrior", [marker], session=phase, profile="accounts-Warrior")
    run("Warrior", "Warrior", ["BASIC_ATTACK_PASS hits=3 ", "HALF_MOON_PASS", "POTION_PASS", "MAP_SEARCH_PASS"])
    sale = run("Wizard", "Wizard", ["HELP_PASS", "TRADE_PASS"], session="play")
    sold = re.search(r"^SOLD True id=(\d+) quantity=2$", sale, re.M)
    if not sold:
        raise RuntimeError("Missing successful shop sale")
    for phase, marker in (("buy-used", "USED_PURCHASE_PASS"), ("return-used", "USED_RESTORE_PASS")):
        run(phase, "Wizard", ["RESTORE_PASS", f"{marker} id={sold[1]} count=2 "],
            session=phase, profile="Wizard")
    run("Taoist", "Taoist", ["QUEST_PASS"])
    run("Assassin", "Assassin", ["CLASS_SKILL_PASS Assassin hits=2", "DOUBLE_SLASH_LABELS_PASS"])
    run("Archer", "Archer", ["TRAVEL_PASS destinations=6 transfers=11"])
    run("switch", "Warrior", ["SWITCH_PASS approvals=6 logout=5", "SHORTCUT_PASS casts=2", "CHAT_SHORTCUT_PASS",
                              *("DISPLAY_PASS " + size for size in ("1024x768", "1280x800", "1366x768", "1920x1080"))],
        session="switch")
    run("account", None, ["ACCOUNT_FORMS_PASS", "CHARACTER_NAME_PASS", "ACCOUNT_LOSS_PASS 3", "ACCOUNT_PASS"], session="account")
    run("revive", "Wizard", ["REVIVE_PASS"], session="revive", profile="recovery")
    run("return-revive", "Wizard", ["REVIVE_RESTORE_PASS"], session="return-revive", profile="recovery")
    before, after = [(out / "recovery" / phase / "Wizard/progress.json").read_bytes()
                     for phase in ("revive", "return-revive")]
    if before != after or any(out.rglob("*.png")):
        raise RuntimeError("Revival state differs or metrics run wrote screenshots")
    print("PASS restored state, no screenshots")


if __name__ == "__main__":
    main()
