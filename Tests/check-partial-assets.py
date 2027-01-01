#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
"""Drive the packaged client with sparse original test artwork and a private Jev server."""
import argparse
import gzip
import os
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import zlib

ROOT = Path(__file__).resolve().parents[1]
BUILD = ROOT / "Build"
GOOD, BAD, MISSING = (290, 612), (288, 612), (286, 612)
# The built-in Warrior check walks one tile north before returning and fighting.
SHOTS = {"scene": 616, "walk": 615, "attack": 616, "consumed": 616}


def frame_ids(database):
    # MapReader.LoadMapType100 stores 26 bytes per cell, columns first.
    with (database / "Maps" / "0.map").open("rb") as source:
        magic, width, height = struct.unpack("<4shh", source.read(8))
        if magic != b"\1\0C#" or width < 292 or height < 624:
            raise ValueError("Expected the Jev v111 C# map 0.map")
        found = []
        for x, y in (GOOD, BAD, MISSING):
            source.seek(8 + (x * height + y) * 26)
            library, image = struct.unpack("<hi", source.read(6))
            index = (image & 0x1fffffff) - 1
            if library != 0 or not 0 <= index < 100000:
                raise ValueError(f"Unexpected background at {(x, y)}")
            found.append(index)
        if len(set(found)) != 3:
            raise ValueError("Need three distinct village tile frames")
        return found


def library(entries):
    # Version 2 index, 17-byte sprite header, compressed BGRA. A real index and
    # dimensions but an unreadable payload exercises failure during texture upload.
    count = max(entries) + 1
    result = bytearray(struct.pack("<ii", 2, count) + bytes(4 * count))
    colors = (bytes((245, 9, 255, 255)), bytes((255, 251, 3, 255)))
    pixels = b"".join(colors[(x // 48) ^ (y // 32)] for y in range(64) for x in range(96))
    for index, valid in entries.items():
        struct.pack_into("<i", result, 8 + 4 * index, len(result))
        body = gzip.compress(pixels, mtime=0) if valid else b"bad-gzip-payload"
        result.extend(struct.pack("<6hBi", 96, 64, 0, 0, 0, 0, 0, len(body)))
        result.extend(body)
    return bytes(result)


def read_frame(path):
    # Skia emits noninterlaced 8-bit PNG. Decode directly to keep both hosts
    # free of any requirements beyond the Python standard library.
    data = bytearray()
    with path.open("rb") as f:
        if f.read(8) != b"\x89PNG\r\n\x1a\n":
            raise ValueError(f"Not a PNG: {path}")
        while True:
            length, kind = struct.unpack(">I4s", f.read(8))
            chunk = f.read(length)
            if zlib.crc32(kind + chunk) != struct.unpack(">I", f.read(4))[0]:
                raise ValueError(f"PNG checksum mismatch: {path}")
            if kind == b"IHDR":
                w, h, depth, mode, compression, filtering, interlace = struct.unpack(">IIBBBBB", chunk)
                if (w, h, depth, compression, filtering, interlace) != (1024, 768, 8, 0, 0, 0) or mode not in (2, 6):
                    raise ValueError(f"Unexpected frame format: {path}")
                channels = 4 if mode == 6 else 3
            elif kind == b"IDAT":
                data.extend(chunk)
            elif kind == b"IEND":
                break
    raw = zlib.decompress(data)
    stride = w * channels
    if len(raw) != h * (stride + 1):
        raise ValueError(f"Truncated frame: {path}")
    previous = bytearray(stride + channels)
    rows = []
    for start in range(0, len(raw), stride + 1):
        method = raw[start]
        row = bytearray(channels) + raw[start+1:start+1+stride]
        if method > 4:
            raise ValueError(f"Unexpected PNG filter {method}")
        if method:
            for i in range(channels, len(row)):
                left, up = row[i-channels], previous[i]
                if method == 1:
                    delta = left
                elif method == 2:
                    delta = up
                elif method == 3:
                    delta = (left + up) // 2
                else:
                    corner = previous[i-channels]
                    a, b, c = abs(up-corner), abs(left-corner), abs(left+up-2*corner)
                    delta = left if a <= b and a <= c else up if b <= c else corner
                row[i] = (row[i] + delta) & 255
        rows.append(bytes(row[channels:]))
        previous = row

    def rgb(x, y):
        offset = x * channels
        return rows[y][offset:offset+3]
    return rgb


def inspect(path, player_y, sparse):
    pixel = read_frame(path)

    def sample(cell):
        # MapControl.DrawFloor uses a legacy x adjustment of -OffSetX. Avoid
        # edges and the centre split, so both grid and legacy alignment work.
        x, y = cell
        ox = (x - 288 + 10) * 48
        oy = (y - player_y + 11) * 32
        for dx in (10, 16, 22, 28, 34, 56, 62, 68, 74, 80):
            for dy in (5, 10, 15, 20, 25, 38, 43, 48, 53, 58):
                yield pixel(ox+dx, oy+dy), (dx // 48) ^ (dy // 32)

    failures = []
    matched = 0
    for (r, g, b), cyan in sample(GOOD):
        if b > 155 and ((g > 155 and r < 90) if cyan else (r > 155 and g < 90)):
            matched += 1
    if sparse and matched < 70:
        failures.append(f"supplied tile {GOOD} checker only {matched}/100")
    if not sparse and matched > 10:
        failures.append(f"unrelated library affected tile {GOOD} ({matched}/100 checker)")
    # Include the damaged tile, a zero index offset and two other parts of town.
    scores = []
    for cell in (BAD, MISSING, (282, 612), (288, 622)):
        values = [rgb for rgb, _ in sample(cell)]
        visible = sum(max(rgb) >= 45 for rgb in values)
        distinct = len(set(values))
        scores.append(f"{cell}={visible}/{distinct}")
        if visible < 65 or distinct < 8:
            failures.append(f"missing terrain at {cell} ({visible}/100 lit, {distinct} colors)")
    print(f"  {path.name}: checker={matched} terrain lit/colors {' '.join(scores)}", flush=True)
    return [f"{path}: {error}" for error in failures]


def run(binary, database, offscreen, case, frames, sparse):
    assets = case / "assets"
    data = assets / "Data" / "Map" / "WemadeMir2"
    data.mkdir(parents=True)
    (data / "Objects27.Lib").write_bytes(library({0: True}))
    if sparse:
        good, bad, _ = frames
        (data / "Tiles.Lib").write_bytes(library({good: True, bad: False}))
        # The training target is Scarecrow (5). Its standing sprites fail at
        # upload, but one unrelated image keeps HasImages true. Hitting Quartz
        # must still be possible through the normal game cursor.
        actors = assets / "Data" / "Monster"
        actors.mkdir()
        (actors / "005.Lib").write_bytes(library({**dict.fromkeys(range(32), False), 999: True}))
    output = case / "frames"
    log = case / "client.log"
    command = [str(binary), "--verify", str(output), "--class", "Warrior", "--test-art",
               "--database", str(database), "--assets", str(assets)]
    if offscreen:
        command.append("--offscreen")
    env = os.environ.copy()
    env.pop("CRYSTAL_LOCAL_SERVER", None)
    with log.open("wb") as stream:
        process = subprocess.run(command, cwd=case, env=env, stdout=stream, stderr=subprocess.STDOUT, timeout=120)
    result = log.read_text(encoding="utf-8", errors="replace")
    required = ["ASSETS " + str(assets), "ORIGINAL_CLIENT_PASS ", "BASIC_ATTACK_PASS hits=3 ",
                "MAP_SEARCH_PASS ", "POTION_PASS "]
    if sparse:
        required.extend([f"Tiles.Lib image {frames[1]}:", "005.Lib image "])
    missing = [token for token in required if token not in result]
    if process.returncode or missing or "ORIGINAL_CLIENT_FAIL" in result:
        return [f"Warrior verification exited {process.returncode}, missing {missing}, see {log}"]
    errors = []
    for name, player_y in SHOTS.items():
        errors.extend(inspect(output / (name + ".png"), player_y, sparse))
    return errors


def main():
    default = (BUILD / "Crystal-win-x64/Client/Client.exe" if os.name == "nt"
               else BUILD / "Crystal.app/Contents/MacOS/Client")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--client", type=Path, default=default)
    parser.add_argument("--database", type=Path, default=ROOT.parent / "Crystal.Database/Jev")
    parser.add_argument("--results", type=Path, default=BUILD)
    parser.add_argument("--offscreen", action="store_true")
    args = parser.parse_args()
    database = args.database.resolve(strict=True)
    if (database / "Jev").is_dir():
        database /= "Jev"
    binary = args.client.resolve(strict=True)
    frames = frame_ids(database)
    results = args.results.resolve()
    results.mkdir(parents=True, exist_ok=True)
    output = Path(tempfile.mkdtemp(prefix="partial-assets.", dir=results))
    print(f"RESULTS {output}\nTiles.Lib supplied/damaged/missing: {frames}", flush=True)
    failures = []
    for case, sparse in [("sparse", True), ("unrelated", False)]:
        print(case, flush=True)
        failures.extend(run(binary, database, args.offscreen, output / case, frames, sparse))
    if failures:
        sys.exit(f"{len(failures)} failures. First failure: {failures[0]}")
    print("PASS sparse tiles, damaged monster frame and target hit, unrelated library, camera tracking and post-dialog recovery")


if __name__ == "__main__":
    main()
