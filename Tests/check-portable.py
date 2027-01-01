#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
"""Exercise the published Client and its own loopback helper without a Jev installation."""
import argparse
import json
import os
from pathlib import Path
import re
import struct
import subprocess
import tempfile


def frame(path):
    data = path.read_bytes()
    if (len(data) < 4096 or data[:8] != b"\x89PNG\r\n\x1a\n" or data[12:16] != b"IHDR"
            or data[-8:-4] != b"IEND" or struct.unpack_from(">II", data, 16) != (1024, 768)):
        raise RuntimeError(f"Invalid or unexpectedly small frame: {path}")
    return data


def run(binary, root, job, desktop):
    profile = root / job
    log = root / f"{job}.log"
    args = [binary, "--verify", profile, "--verify-session", "smoke", "--class", job]
    if not desktop:
        args.append("--offscreen")
    env = {key: value for key, value in os.environ.items() if not key.upper().startswith("CRYSTAL_")}
    with log.open("wb") as stream:
        result = subprocess.run(args, cwd=root, env=env, stdin=subprocess.DEVNULL,
                                stdout=stream, stderr=subprocess.STDOUT, timeout=90)
    text = log.read_text(encoding="utf-8", errors="replace")
    markers = [f" {job} F1=", "PLAYFIELD_PASS scene ", "PLAYFIELD_PASS skill ", "ORIGINAL_CLIENT_PASS "]
    images = ["roster", "select", "scene", "skill"]
    if job == "Warrior":
        markers += ["BASIC_ATTACK_PASS hits=3 ", "HALF_MOON_PASS "]
        images += ["walk", "attack", "inventory"]
    else:
        hits = {"Wizard": 1, "Taoist": 0, "Assassin": 2, "Archer": 1}
        markers.append(f"CLASS_SKILL_PASS {job} hits={hits[job]} ")
        if job in ("Wizard", "Archer"):
            images.append("flight")
    missing = [item for item in markers if item not in text]
    if (result.returncode or missing or "ORIGINAL_CLIENT_FAIL" in text or
            ("VERIFY_MODE offscreen" in text) == desktop):
        raise RuntimeError(f"{job} exit={result.returncode} missing={missing}\n{text[-2200:]}")
    dest = profile / "smoke" / job
    state = json.loads((dest / "progress.json").read_bytes())
    if (state["job"] != job or state["map"] != "MacWorld" or (state["X"], state["Y"]) != (32, 32)
            or not any(s["Key"] == 1 for s in state["skills"]) or (profile / "profile" / "Saves").exists()):
        raise RuntimeError(f"{job} unexpected state or persistent save in {profile}")
    captures = {name: frame(dest / (name + ".png")) for name in images}
    if len(set(captures.values())) != len(images):
        raise RuntimeError(f"{job} duplicate frames")
    stats = re.findall(r"^PLAYFIELD_PASS (\w+) colours=(\d+)", text, re.MULTILINE)
    print(f"PASS {job} frames={len(images)} playfield={stats}", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--client", type=Path, required=True)
    parser.add_argument("--results", type=Path)
    parser.add_argument("--desktop", action="store_true", help="use the native window instead of headless rendering")
    args = parser.parse_args()
    binary = args.client.resolve(strict=True)
    root = Path(tempfile.mkdtemp(prefix="Crystal check ", dir=args.results)).resolve()
    print("RESULTS", root, flush=True)
    for job in ("Warrior", "Wizard", "Taoist", "Assassin", "Archer"):
        run(binary, root, job, args.desktop)


if __name__ == "__main__":
    main()
