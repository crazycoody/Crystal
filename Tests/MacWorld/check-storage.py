#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
"""Exercise MacWorld's public CLI against Jev without a graphical client."""
import hashlib
import json
from contextlib import contextmanager
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import tempfile
import threading


@contextmanager
def world(*options, failure=None, wait_for_exit=False, client=None, mode="fixture"):
    # Support the signed application's self-contained helper as well as the DLL.
    # The version check reads the binary, no login packet is sent.
    server_path = Path(sys.argv[1]).resolve(strict=True)
    host = [str(server_path)]
    if server_path.suffix.lower() == ".dll":
        host.insert(0, shutil.which("dotnet"))
    binary = client if client is not None else (sys.argv[3] if len(sys.argv) == 4 else host[0])
    flags = {"fixture": ["--verify-fixture"], "legacy": ["--legacy"], "accounts": []}
    command = [*host, binary, "0", "--stdio", *flags[mode], *options]
    with tempfile.TemporaryFile() as log, subprocess.Popen(
        command, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=log,
        encoding="utf-8"
    ) as server:
        timeout = threading.Timer(45, server.kill)
        timeout.start()
        try:
            lines = []
            for line in server.stdout:
                lines.append(line.strip())
                if line.startswith(("READY ", "ERROR ")):
                    break
            yield lines
            if not wait_for_exit:
                server.stdin.close()
            lines.extend(line.strip() for line in server.stdout)
            code = server.wait(timeout=15)
            if failure:
                assert code != 0 and lines[-1].startswith("ERROR ") and failure in lines[-1], lines
            else:
                assert code == 0 and lines[-1].startswith("READY 127.0.0.1:"), lines
                if mode == "accounts":
                    assert lines[:-1] == ["ACCOUNTS"], lines
                    log.seek(0)
                    diagnostics = log.read().decode("utf-8", errors="replace")
                    for value in ("register=True", "password=True", "create=True", "delete=True", "start=True",
                                  "assassin=False", "archer=False", "exp2=200", "warriorHpGainRate=4.5"):
                        assert value in diagnostics, value
                else:
                    assert len(lines) == 6 and all(s.startswith("PROFILE ") for s in lines[:-1]), lines
                    assert lines[0] == "PROFILE Warrior Aster 26 100000 0 288 616 1", lines
        except BaseException:
            log.seek(0)
            print(log.read().decode("utf-8", errors="replace")[-1200:], file=sys.stderr)
            raise
        finally:
            timeout.cancel()
            if server.poll() is None:
                server.kill()


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def check_modes(root, db):
    accounts = root.parent / "accounts"
    saved = [*db, "--save-dir", accounts]
    with world(*saved, mode="legacy", failure="五角色存档"):
        pass
    assert not accounts.exists(), "--legacy must never create a new save"
    for _ in range(2):
        with world(*saved, mode="accounts"):
            pass
        data = (accounts / "Server.MirADB").read_bytes()
        # Native empty MirADB header: account, character, item and hero ID
        # counters, guild count and ID, hero count, then account count.
        account, character, _, _, _, _, heroes, count = struct.unpack_from("<iiQiiiii", data, 8)
        assert (account, character, heroes, count) == (0, 0, 0, 0)
    assert json.loads((accounts / "save.json").read_bytes())["Kind"] == "Accounts"
    for mode in ("legacy", "fixture"):
        with world(*saved, mode=mode, failure="不能混用"):
            pass
        assert (accounts / "Server.MirADB").read_bytes() == data
    print("PASS Jev account settings, no starter accounts, no implicit legacy save, isolated profiles")

    # Pre-guild helpers retained the count in MirADB but deleted all .mgd files
    # when the temporary server exited. Don't load and silently save zero guilds.
    missing = root.parent / "missing-guilds"
    shutil.copytree(accounts, missing)
    account_file = missing / "Server.MirADB"
    header = bytearray(account_file.read_bytes())
    struct.pack_into("<ii", header, 28, 1, 1)
    account_file.write_bytes(header)
    manifest = missing / "save.json"
    old = json.loads(manifest.read_bytes())
    old["Current"] = digest(account_file)
    old.pop("Guilds", None)
    old.pop("PreviousGuilds", None)
    manifest.write_text(json.dumps(old))
    with world(*db, "--save-dir", missing, mode="accounts", failure="缺少行会数据"):
        pass
    assert json.loads(manifest.read_bytes()) == old and account_file.read_bytes() == header
    print("PASS incomplete legacy guild save rejected without overwriting the account")

    legacy = root.parent / "legacy"
    shutil.copytree(root, legacy)
    saved = [*db, "--save-dir", legacy]
    meta = legacy / "save.json"
    info = json.loads(meta.read_bytes())
    del info["Kind"]  # Existing pre-account-mode save manifest.
    meta.write_text(json.dumps(info), encoding="utf-8")
    before = digest(legacy / "Server.MirADB")
    with world(*saved, mode="accounts", failure="不能混用"):
        pass
    assert digest(legacy / "Server.MirADB") == before
    assert json.loads(meta.read_bytes()) == info
    with world(*saved, mode="legacy"):
        pass
    print("PASS backwards-compatible --legacy restore and refusal to open old saves as accounts")


def check(root):
    db = ["--database", sys.argv[2]]
    saved = [*db, "--save-dir", root]
    adb = root / "Server.MirADB"
    backup = root / "Server.MirADB.bak"
    meta = root / "save.json"

    # Version checking runs before READY. The fixture is only read, never executed.
    fixture = root.parent / "Crystal, 本机" / "Client.exe"
    fixture.parent.mkdir()
    with world(*db, client=fixture, failure="客户端程序"):
        pass
    fixture.write_bytes(b"version path fixture")
    with world(*db, client=fixture):
        pass
    print("PASS exact client path containing a comma, spaces and Unicode")

    with world("--save-dir", root, failure="Jev"):
        pass
    with world(*db, "--save-dir", "relative", failure="绝对路径"):
        pass
    with world(*db) as temporary:
        assert not root.exists()
    with world(*saved) as first:
        assert temporary[:5] == first[:5] and adb.is_file()
        with world(*saved, failure="占用"):
            pass
    with world(*saved) as second:
        assert first[:5] == second[:5]
    info = json.loads(meta.read_bytes())
    assert info["Current"] == digest(adb) and info["Previous"] == digest(backup)
    print("PASS temporary, persistent, lock, restart and previous snapshot")
    check_modes(root, db)

    for field, value, reason in [("Version", -1, "版本"), ("Database", "unknown", "数据库")]:
        meta.write_text(json.dumps({**info, field: value}))
        with world(*saved, failure=reason):
            pass
        assert json.loads(meta.read_bytes())[field] == value and digest(adb) == info["Current"]
    meta.write_text(json.dumps(info))

    with world(*saved, failure="退出存档"):
        adb.write_bytes(b"truncated")
    with world(*saved, failure="校验失败"):
        pass
    assert adb.read_bytes() == b"truncated" and digest(backup) == info["Previous"]
    shutil.copyfile(backup, adb)
    with world(*saved, failure="自动存档", wait_for_exit=True) as lines:
        assert lines[-1].startswith("READY ")
        # Keep stdin open. The next periodic checkpoint must detect damage.
        meta.write_bytes(b"broken")
    assert meta.read_bytes() == b"broken"
    print("PASS version, database, corruption, manual recovery and write failures")


if __name__ == "__main__":
    if len(sys.argv) not in (3, 4):
        sys.exit("usage: python3 check-storage.py <MacWorld-or-dll> <Jev-directory> [client-binary]")
    with tempfile.TemporaryDirectory() as directory:
        check(Path(directory) / "save")
