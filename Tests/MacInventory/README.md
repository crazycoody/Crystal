# Portable inventory and belt

Run from the Crystal repository root with .NET 8.

```sh
dotnet build Tests/MacInventory -c Release -p:UsedAvaloniaProducts=
dotnet Tests/MacInventory/bin/Release/net8.0/MacInventory.dll
dotnet Tests/MacInventory/bin/Release/net8.0/MacInventory.dll --library
```

Each invocation runs a game scene in a fresh temporary profile. The second
writes synthetic .Lib frames and checks that original backgrounds, icons
and slot positions survive while lock indicators and key labels update.
It checks Chinese and English item hints, weapon durability, available bag space,
right-click and double-click use, confirmations, spectator mode, and both belt
orientations. It also tests equipping, removing and cancelling a discard.
It sends the number row, keypad and a rebound key through the
Avalonia input adapter and reads the cooldown indicator from the frame buffer.

Full inventories include belt-only vacancies for players and heroes. Packet checks cover
refused and partial deletions, hero ownership, logout failure, and disposal of
character-specific state while retaining account storage.

Bag tab checks cover overlapping Control-click requests, refusal and retry,
the belt, both pages, unopened and full pages, and the final expanded slot.
The live asset runner also moves two starter items in the same frame and
compares their saved positions after restarting the local server.

Storage checks cover page changes, rental expiry, password confirmation,
pending transfers, malformed replies, both belt sizes, and the displayed
weight after a merge. Hero tests also verify a successful bag expansion, a rejected expansion, a legacy use reply, and elixir confirmation with and without refills. For a full server round trip with a temporary account,
see the warehouse stages of [check-live-assets.py](../check-live-assets.py).

Guild checks cover the belt and bag boundaries, pending operations, weight,
hidden and replaced selections, and another member's broadcasts during a transfer.
The [local guild test](../MacWorld/README.md#行会存档验收) verifies the original
client and server together. With installed assets it also runs two offscreen
client processes against the same isolated server, checks the losing member's
locks before and after rejection, then verifies a whisper, a deposit, a retry
and ownership after restart. ItemSecurity covers the server handlers separately.

The scene processes sample success and rejection packets locally. No server
is contacted. A successful run prints `PASS MacInventory` with a check count.
