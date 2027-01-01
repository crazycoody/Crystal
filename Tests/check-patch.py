#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""Test the packaged Crystal updater against a private patch folder and loopback HTTP."""
import gzip
import os
import struct
import subprocess
import sys
import tempfile
import threading
from collections import Counter
from contextlib import contextmanager
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import unquote, urlsplit


PLIST = "PList.gz"
UI = "Data/Prguse.Lib"
TILES = "Data/Map/WemadeMir2/Tiles.Lib"
MAP = "Map/Arena.map"


def library(red):
    # Crystal v2, one populated image, 17-byte header and gzip BGRA pixels.
    pixels = gzip.compress(bytes([7, 41, red, 255]) * 64, mtime=0)
    return struct.pack("<iii6hBi", 2, 1, 12, 8, 8, 0, 0, 0, 0, 0, len(pixels)) + pixels


def with_empty_first_frame():
    # V2 editor writes real offsets for empty, 17-byte image records.
    # Match the reported Background.Lib metadata: 100 entries, offset 408.
    offsets = [408 + 17 * i for i in range(100)]
    return struct.pack("<102i", 2, 100, *offsets) + bytes(17 * 99) + library(88)[12:]


def arena():
    header = struct.pack("<4Bhh", 1, 0, 0x43, 0x23, 2, 2)
    cell = struct.pack("<hihhhH12x", 0, 1, 1, 1, 2, 1)
    return header + cell * 4


def entry(name, raw, payload, version=0):
    # BinaryWriter.Write(string) prefixes the UTF-8 byte count in 7-bit groups.
    name = name.replace("/", "\\").encode("utf-8")
    size = len(name)
    prefix = bytearray()
    while size >= 128:
        prefix.append((size & 127) | 128)
        size >>= 7
    prefix.append(size)
    # UTC DateTime.ToBinary(), 2024-01-01 plus whole seconds.
    stamp = (1 << 62) | (638396640000000000 + version * 10_000_000)
    return bytes(prefix) + name + struct.pack("<iiq", len(raw), len(payload), stamp)


def publish(files, versions=None, extras=()):
    # AutoPatcherAdminV2 writes PList.gz uncompressed, regardless of its suffix.
    entries = []
    source = {}
    for name, raw in files.items():
        compressed = name in (TILES, MAP)
        payload = gzip.compress(raw, mtime=0) if compressed else raw
        assert (len(raw) != len(payload)) == compressed
        source[name + (".gz" if compressed else "")] = payload
        entries.append(entry(name, raw, payload, (versions or {}).get(name, 0)))
    for name in ("Client.exe", "Sound/ignored.wav", "Data/settings.ini", *extras):
        entries.append(entry(name, files[UI], files[UI]))
    source[PLIST] = struct.pack("<i", len(entries)) + b"".join(entries)
    return source


@contextmanager
def loopback(files, requests):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass

        def do_GET(self):
            path = unquote(urlsplit(self.path).path)
            name = path.removeprefix("/patch/")
            requests.append(name)
            if not path.startswith("/patch/") or name not in files:
                self.send_error(404)
                return
            self.send_response(200)
            self.send_header("Content-Length", str(len(files[name])))
            self.end_headers()
            self.wfile.write(files[name])

    with ThreadingHTTPServer(("127.0.0.1", 0), Handler) as server:
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        try:
            yield f"http://127.0.0.1:{server.server_port}/patch/"
        finally:
            server.shutdown()
            thread.join()


def verify(root, expected):
    for name, data in expected.items():
        assert (root / name).read_bytes() == data, (root, name)
    assert not any((root / name).exists() for name in
                   ("Client.exe", "Sound/ignored.wav", "Data/settings.ini"))


def check(binary, temp):
    home = temp / "profile"
    home.mkdir()
    env = dict(os.environ, HOME=str(home), XDG_DATA_HOME=str(home),
               NO_PROXY="127.0.0.1", no_proxy="127.0.0.1")
    env.pop("CRYSTAL_ASSETS", None)
    requests = []

    def invoke(*args):
        return subprocess.run(
            [binary, *args],
            env=env, cwd=temp, capture_output=True, timeout=30, encoding="utf-8", errors="replace")

    def run(source, store, previous=None):
        requests.clear()
        result = invoke("--update-assets", source, "--asset-store", store)
        ready = [line.removeprefix("ASSET_READY ") for line in result.stdout.splitlines()
                 if line.startswith("ASSET_READY ")]
        details = (result.returncode, result.stdout[-800:], result.stderr[-800:], requests)
        if previous is not None:
            assert result.returncode > 0 and not ready, details
            # Check the selected version, not just the presence of a backup.
            selected = invoke("--check-assets", "--asset-store", store)
            roots = [Path(line.removeprefix("ASSETS ")) for line in selected.stdout.splitlines()
                     if line.startswith("ASSETS ")]
            assert selected.returncode == 2 and roots == [previous], (selected, previous)
            return
        assert result.returncode == 0 and len(ready) == 1, details
        path = Path(ready[0])
        assert path.is_absolute() and path.resolve().is_relative_to(store.resolve()), details
        return path

    background = "Data/Background.Lib"
    optional = "Data/Map/WemadeMir3/Forest/Innersc.Lib"
    empty = struct.pack("<iiii", 2, 2, 16, 33) + bytes(34)
    monster = "Data/Monster/465.Lib"
    anchored = struct.pack("<6hBi", 0, 0, -16, 20, 31, -20, 0, 0)
    prefix = struct.pack("<iiii", 2, 2, 16, 33)
    sample = {background: with_empty_first_frame(), optional: empty, UI: library(25),
              monster: prefix + anchored + library(19)[12:],
              "Data/Monster/466.Lib": prefix + 2 * anchored}
    editor = temp / "editor"
    editor_store = temp / "editor store"
    for name, data in publish(sample).items():
        path = editor / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
    installed = run(editor, editor_store)
    verify(installed, sample)
    report = invoke("--check-assets", "--asset-store", editor_store)
    assert "invalidSamples=0" in report.stdout and "EMPTY " in report.stdout, report
    for name, replacement in [(optional, empty[:-1] + b"X"), (background, empty), (TILES, empty),
                              (monster, prefix + anchored + library(19)[12:-2])]:
        for path, data in publish({**sample, name: replacement}, {name: 1}).items():
            target = editor / path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(data)
        run(editor, editor_store, previous=installed)
        verify(installed, sample)
    print("PASS anchored monster blanks, optional placeholders, damaged and required empty libraries rejected")

    assets = {UI: library(25), TILES: library(61), MAP: arena()}
    files = publish(assets)
    folder = temp / "patch files"
    for name, data in files.items():
        target = folder / name
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
    verify(run(folder, temp / "local store"), assets)
    status = invoke("--check-world-assets", "--asset-store", temp / "local store")
    assert status.returncode == 2 and "Monster" in status.stderr and "NPC" in status.stderr, status
    # Launch readiness checks real decoded samples in every required category.
    game = {**assets, **{f"Data/{path}.Lib": library(47) for path in
        ("Title", "ChrSel", "CArmour/00", "NPC/01", "Monster/005")}}
    game_store = temp / "game store"
    with loopback(publish(game), requests) as launcher:
        root = run(launcher, game_store)
        verify(root, game)
    status = invoke("--check-world-assets", "--asset-store", game_store)
    assert status.returncode == 0 and "WORLD_ASSETS_READY " + str(root) in status.stdout, status
    (root / "Data/Monster/005.Lib").write_bytes(b"corrupt")
    status = invoke("--check-world-assets", "--asset-store", game_store)
    assert status.returncode == 2 and "Monster" in status.stderr, status
    print("PASS launcher requires readable map, player, monster, NPC, UI and roster libraries")
    assert {p.relative_to(folder).as_posix(): p.read_bytes()
            for p in folder.rglob("*") if p.is_file()} == files
    print("PASS read-only patch folder, raw and gzip payloads")

    store = temp / "web store"
    store.mkdir()
    with loopback(files, requests) as url:
        for location in (url, url + PLIST):
            requests.clear()
            result = invoke("--check-patch", location, "--list-files", "--asset-store", store)
            assert result.returncode == 0 and "libraries=2 maps=1 core=2/12" in result.stdout, result
            assert {line.split("\t")[-1] for line in result.stdout.splitlines()
                    if line.startswith("FILE\t")} == set(assets), result.stdout
            assert requests == [PLIST] and not list(store.iterdir()), (requests, list(store.iterdir()))
        print("PASS check list from directory or direct URL, only one GET and no cache writes")
        verify(run(url, store), assets)
        assert Counter(requests) == Counter(files.keys()), requests
        verify(run(url, store), assets)
        assert requests == [PLIST], requests

        config = temp / "Mir2Test.ini"
        config.write_text(f"[Network]\nHost=https://unused.invalid\n[Launcher]\nEnabled=True\nHost={url}\n[Other]\nHost=https://ignored.invalid\n")
        verify(run(config, store), assets)
        assert requests == [PLIST], requests
        for field in ("Enabled=False", "NeedLogin=True", "PatchFile=../Bad.gz"):
            config.write_text(f"[Launcher]\nHost={url}\n{field}\n")
            run(config, store, previous=run(url, store))
            assert not requests, requests
        print("PASS Mir2Test.ini launcher section and disabled, private or invalid launcher")
        assets[UI] = library(98)
        current = publish(assets, {UI: 1})
        files.update(current)
        active = run(url, store)
        verify(active, assets)
        assert Counter(requests) == Counter([PLIST, UI]), requests
        print("PASS loopback, asset filtering, no-op and one-file update")

        run(url.replace("http:", "ftp:"), store, previous=active)
        assert not requests, requests
        for name in ("Data/../outside.Lib", "data/PRGUSE.lib"):
            files.update(publish(assets, {UI: 1}, extras=[name]))
            run(url, store, previous=active)
            assert requests == [PLIST], requests
            verify(active, assets)
        files[PLIST] = current[PLIST][:-1]
        run(url, store, previous=active)
        assert requests == [PLIST], requests
        verify(active, assets)
        print("PASS invalid paths, duplicate names and truncated metadata")

        changed = publish({**assets, UI: library(205), TILES: library(187)}, {UI: 2, TILES: 2})
        for name in (UI, TILES + ".gz"):
            files.update(changed)
            files[name] = bytes(len(files[name]))  # Preserve wire length, corrupt the contents.
            run(url, store, previous=active)
            assert name in requests, requests
            verify(active, assets)
        files.update(publish({**assets, UI: library(205), TILES: library(187)}, {UI: 3, TILES: 2}))
        # Valid library header, corrupt embedded gzip payload of the first frame.
        files[UI] = files[UI][:29] + bytes(len(files[UI]) - 29)
        run(url, store, previous=active)
        verify(active, assets)
        files.update(current)
        verify(run(url, store), assets)
        assert requests == [PLIST], requests
        print("PASS damaged libraries and gzip rejected, previous installation intact")

        # Interrupt an update after the first two payloads. Corrupt one cached
        # sample without changing its length. Only the intact file may be reused.
        revised = {UI: library(66), TILES: library(85), MAP: arena()}
        files.update(publish(revised, {name: 5 for name in revised}))
        dropped = files.pop(MAP + ".gz")
        run(url, store, previous=active)
        assert requests == [PLIST, UI, TILES + ".gz", MAP + ".gz"], requests
        staged = next(p for p in store.glob(".pending-*/*.Lib") if p.read_bytes() == revised[TILES])
        staged.write_bytes(bytes(staged.stat().st_size))
        files[MAP + ".gz"] = dropped
        verify(run(url, store), revised)
        assert requests == [PLIST, TILES + ".gz", MAP + ".gz"], requests
        print("PASS interrupted patch resumed, verified files reused, damaged cache repaired")


if __name__ == "__main__":
    if len(sys.argv) != 2 or not __debug__:
        sys.exit("Usage: python3 Tests/check-patch.py <client-binary> (assertions required)")
    with tempfile.TemporaryDirectory(prefix="crystal-patch-") as tmp:
        check(Path(sys.argv[1]).resolve(strict=True), Path(tmp).resolve())
