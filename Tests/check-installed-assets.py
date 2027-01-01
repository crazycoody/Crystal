#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
"""Install synthetic Crystal libraries, then check their pixels during a real local fight."""
import argparse
import gzip
import os
from pathlib import Path
import runpy
import struct
import subprocess
import tempfile

here = Path(__file__).resolve().parent
patch = runpy.run_path(str(here / "check-patch.py"))
frames = runpy.run_path(str(here / "check-partial-assets.py"))


def marker(color, width, height, start, end, dx=0, dy=0, glow=False):
    # Nonzero offsets, including one explicit blank for each unused index.
    # Use a single flat calibration colour per family. No actor or map drawings.
    plane = gzip.compress(bytes((*color[::-1], 255)) * width * height, mtime=0)
    record = struct.pack("<6hBi", width, height, dx, dy, 0, 0, 0, len(plane)) + plane
    count = end + 560 if glow else end
    offset = 8 + count * 4
    offsets = []
    payload = bytearray()
    if glow:
        light = gzip.compress(bytes((13, 41, 3, 255)) * 16 * 16, mtime=0)
        overlay = struct.pack("<6hBi", 16, 16, -8, -8, 0, 0, 0, len(light)) + light
    for i in range(count):
        offsets.append(offset + len(payload))
        if start <= i < end:
            payload.extend(record)
        elif glow and start + 560 <= i:
            payload.extend(overlay)
        else:
            payload.extend(bytes(17))
    return struct.pack(f"<{count + 2}i", 2, count, *offsets) + payload


def run(binary, database, out, offscreen):
    source = out / "source"
    store = out / "store"
    dest = out / "frames"
    tile = frames["frame_ids"](database)[0]
    data = {
        "Data/Background.Lib": patch["with_empty_first_frame"](),
        "Data/Prguse.Lib": marker((14, 32, 49), 1024, 768, 65, 66),
        "Data/Title.Lib": marker((34, 55, 70), 259, 354, 411, 412),
        "Data/ChrSel.Lib": marker((219, 17, 67), 32, 32, 20, 116, -16, -16, glow=True),
        "Data/Map/WemadeMir2/Tiles.Lib": marker((33, 74, 225), 96, 64, tile, tile + 1),
        "Data/Monster/005.Lib": marker((229, 24, 191), 24, 28, 0, 320, 12, -6),
        "Data/NPC/05.Lib": marker((36, 235, 72), 24, 28, 0, 120, 12, -6),
        "Data/CArmour/00.Lib": marker((104, 104, 104), 24, 28, 0, 808, 12, -6),
        "Map/Arena.map": patch["arena"](),
    }
    for index in range(3):
        data[f"Data/AArmour/{index:02}.Lib"] = marker((240, 142, 25), 24, 28, 0, 512, 12, -6)
    for name, payload in patch["publish"](data).items():
        file = source / name
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_bytes(payload)
    env = os.environ.copy()
    env.pop("CRYSTAL_ASSETS", None)
    env.pop("CRYSTAL_DATABASE", None)
    env.pop("CRYSTAL_LOCAL_SERVER", None)
    with (out / "install.log").open("wb") as log:
        subprocess.run([binary, "--update-assets", source, "--asset-store", store],
                       cwd=out, env=env, stdout=log, stderr=subprocess.STDOUT, check=True, timeout=45)
    installed = Path((store / "location.txt").read_text(encoding="utf-8-sig"))
    patch["verify"](installed, data)
    args = [binary, "--verify", dest, "--database", database, "--choose-database", "--assets", installed, "--class", "Assassin"]
    if offscreen:
        args.append("--offscreen")
    with (out / "client.log").open("wb") as log:
        process = subprocess.run(args, cwd=out, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=100)
    text = (out / "client.log").read_text(encoding="utf-8", errors="replace")
    if process.returncode or any(item not in text for item in
            ["DATABASE_PICKER_PASS", "ASSETS " + str(installed), "ROSTER_PASS Shade Assassin", "CLASS_SKILL_PASS Assassin hits=2",
             "ORIGINAL_CLIENT_PASS Shade"]):
        raise RuntimeError(text[-1200:])
    saved = dest / "profile/database.txt"
    if Path(saved.read_text(encoding="utf-8")) != database:
        raise RuntimeError("Wrong database location saved")
    print("PASS database picker, installed pack, login and server-confirmed DoubleSlash")
    roster = frames["read_frame"](dest / "roster.png")
    scene = frames["read_frame"](dest / "scene.png")
    for label, pixel, x, y, color in [
            ("Prguse", roster, 320, 250, (14, 32, 49)),
            ("ChrSel + light", roster, 260, 420, (222, 58, 80)),
            ("Tiles", scene, 612, 250, (33, 74, 225)),
            ("AArmour", scene, 504, 360, (240, 142, 25)),
            ("Monster", scene, 552, 360, (229, 24, 191)),
            ("NPC", scene, 312, 40, (36, 235, 72))]:
        correct = sum(all(abs(got - wanted) <= 2 for got, wanted in zip(pixel(i, j), color))
                      for i in range(x - 6, x + 6) for j in range(y - 6, y + 6))
        print(f"{label} {correct}/144", flush=True)
        if correct < 110:
            raise RuntimeError(f"{label} wrong pixels around {x},{y}: {tuple(pixel(x,y))}")
    print("PASS identifiable supplied .Lib frames with test artwork disabled", flush=True)
    # The skill run has no persistent world. Only the switch run creates a save.
    # Reopen using only the isolated profile. The directory preference must
    # survive a process restart, without creating a separate test account.
    cycle = [binary, "--verify", dest, "--verify-session", "switch",
             "--assets", installed, "--class", "Warrior", "--verify-display"]
    if offscreen:
        cycle.append("--offscreen")
    with (out / "switch.log").open("wb") as log:
        process = subprocess.run(cycle, cwd=out, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=105)
    log = (out / "switch.log").read_text(encoding="utf-8", errors="replace")
    entered = [line.split()[2] for line in log.splitlines() if line.startswith("SWITCH_ENTER ")]
    modes = [line.split()[1] for line in log.splitlines() if line.startswith("DISPLAY_PASS ")]
    if (modes != ["1920x1080", "1280x800", "1366x768", "1024x768", "1920x1080", "1024x768"]
            or "DATABASE_PROFILE " + str(database) not in log or process.returncode or entered != ["Warrior", "Assassin", "Wizard", "Taoist", "Archer", "Warrior"]
            or "SWITCH_PASS approvals=6 logout=5 Aster " not in log or "ORIGINAL_CLIENT_PASS Aster " not in log):
        raise RuntimeError(log[-1500:])
    config = (dest / "profile/Mir2Config.ini").read_text(encoding="utf-8-sig")
    if "Resolution=1024" not in config or "MaxFPS=60" not in config or "Password=" in config:
        raise RuntimeError("Display preferences missing or login data leaked")
    casts = [line.split() for line in log.splitlines() if line.startswith("VERIFY_MAGIC FireBall ")]
    if ([row[-1] for row in casts] != ["lock=1", "lock=0"] or casts[0][2] == "target=0"
            or casts[0][2] != casts[1][2] or "SHORTCUT_PASS" not in log or "CHAT_SHORTCUT_PASS" not in log):
        raise RuntimeError("Expected one locked and one unlocked cast on the same target. " + str(casts))
    print("PASS chat scrolling, spell lock, remapped skill slot and two confirmed casts")
    print("PASS roster F7, in-game options, persisted preferences and all four resolutions")
    print("PASS logout cancellation, five character changes, six handshakes and restored inventory")
    # The packaged helper binds only to loopback. Use the regular account
    # editor and selection branch, exercise socket loss, then sign in again.
    account = out / "account"
    command = [binary, "--verify", account, "--verify-session", "account", "--database",
               database, "--assets", installed]
    if offscreen:
        command.append("--offscreen")
    with (out / "account.log").open("wb") as log:
        process = subprocess.run(command, cwd=out, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=80)
    text = (out / "account.log").read_text(encoding="utf-8", errors="replace")
    if (process.returncode or "ACCOUNT_PASS approvals=4 logins=3" not in text or text.count("ACCOUNT_LOSS_PASS ") != 3
            or "ACCOUNT_FORMS_PASS" not in text or "CHARACTER_NAME_PASS" not in text or "ORIGINAL_CLIENT_PASS Aster" not in text):
        raise RuntimeError(text[-1600:])
    for name in ("account", "registration", "change", "keyboard", "selection", "create", "reconnect", "recovered"):
        if (account / "account/Warrior" / (name + ".png")).stat().st_size < 1024:
            raise RuntimeError("Empty account screen " + name)
    if (account / "profile/Mir2Config.ini").exists():
        raise RuntimeError("Account probe persisted credentials")
    print("PASS account forms, name validation, manual sign-in, character selection, socket loss and explicit reconnect")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--client", type=Path, default=frames["BUILD"] / (
        "Crystal-win-x64/Client/Client.exe" if os.name == "nt" else "Crystal.app/Contents/MacOS/Client"))
    parser.add_argument("--database", type=Path, default=here.parent.parent / "Crystal.Database/Jev")
    parser.add_argument("--results", type=Path, default=frames["BUILD"])
    parser.add_argument("--offscreen", action="store_true")
    args = parser.parse_args()
    output = Path(tempfile.mkdtemp(prefix="installed-test.", dir=args.results.resolve()))
    print("RESULTS", output, flush=True)
    database = args.database.resolve(strict=True)
    run(args.client.resolve(strict=True), database / "Jev" if (database / "Jev").is_dir() else database,
        output, args.offscreen)
