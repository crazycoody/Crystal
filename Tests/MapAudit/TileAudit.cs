// SPDX-License-Identifier: MIT
using System.Collections;
using System.Drawing;
using System.Reflection;
using Client.MirObjects;
using Server.MirDatabase;
using Server.MirEnvir;

// Neither side's tile array escapes Scan.
sealed class TileAudit
{
    public readonly Dictionary<int, int> LibraryReferences = [];
    private void CountLibrary(int id) => LibraryReferences[id] = LibraryReferences.GetValueOrDefault(id) + 1;

    public int Format = -1;
    public int Width, Height;
    public int Back, Middle, Front, Lights, Doors;
    public int ClientWalkable, ServerWalkable, Disagree;
    public string Error;
    public string[] Routes = [];
    private readonly Dictionary<Point, string> states = [];
    // Keep one bit per terrain square for the second pass. We only know which
    // exits really fire after looking up destination validity on other maps.
    internal BitArray Passable;

    // Report the original dispatcher's format ID without copying its heuristics.
    private static readonly Func<Map, byte[], byte> Detect = typeof(Map)
        .GetMethod("FindType", BindingFlags.Instance | BindingFlags.NonPublic)
        .CreateDelegate<Func<Map, byte[], byte>>();

    public string State(Point p) => Error ?? states[p];

    internal static bool Walkable(CellInfo cell) =>
        (cell.BackImage & 0x20000000) == 0 && (cell.FrontImage & 0x8000) == 0;

    // Static, zero-based frame numbers before any animation or door offsets.
    internal static int BackFrame(CellInfo cell, int x, int y) =>
        ((x | y) & 1) == 0 && cell.BackIndex >= 0 ? (cell.BackImage & 0x1fffffff) - 1 : -1;
    internal static int MiddleFrame(CellInfo cell) => cell.MiddleIndex >= 0 ? cell.MiddleImage - 1 : -1;
    internal static int FrontFrame(CellInfo cell) =>
        cell.FrontIndex >= 0 && cell.FrontIndex != 200 ? (cell.FrontImage & 0x7fff) - 1 : -1;

    internal void Scan(string source, MapInfo map, IEnumerable<NPCInfo> npcs, IEnumerable<Point> endpoints)
    {
        var client = new MapReader(source, emptyOnFailure: false);
        Width = client.Width;
        Height = client.Height;

        // Load only terrain. Never start the world, spawn NPCs or invoke scripts.
        // Use a fixed temporary name so a DB name cannot redirect reads or writes.
        var server = new Map(new MapInfo { FileName = "current" });
        byte[] bytes = File.ReadAllBytes(source);
        Format = Detect(server, bytes);
        File.WriteAllBytes(Path.Combine(Server.Settings.MapPath, "current.map"), bytes);
        if (!server.Load()) throw new InvalidDataException("Server map load failed");
        if (server.Width != Width || server.Height != Height)
            throw new InvalidDataException($"Server dimensions {server.Width}x{server.Height} differ");

        Passable = new BitArray(Width * Height);
        for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
            {
                var cell = client.MapCells[x, y];
                if (BackFrame(cell, x, y) >= 0) { Back++; CountLibrary(cell.BackIndex); }
                if (MiddleFrame(cell) >= 0) { Middle++; CountLibrary(cell.MiddleIndex); }
                if (FrontFrame(cell) >= 0) { Front++; CountLibrary(cell.FrontIndex); }
                if (cell.Light > 0) Lights++;
                if (cell.DoorIndex > 0) Doors++;
                bool clientWalk = Walkable(cell), serverWalk = server.ValidPoint(x, y);
                if (clientWalk) ClientWalkable++;
                if (serverWalk) ServerWalkable++;
                if (clientWalk != serverWalk) Disagree++;
                Passable[x * Height + y] = clientWalk && serverWalk;
            }

        foreach (var p in endpoints)
        {
            if ((uint)p.X >= Width || (uint)p.Y >= Height)
                states[p] = "outside";
            else
            {
                var tile = client.MapCells[p.X, p.Y];
                states[p] = (Walkable(tile), server.ValidPoint(p)) switch
                {
                    (true, true) => tile.DoorIndex != 0 ? "door" : "open",
                    (false, false) => "blocked",
                    (true, false) => "server-blocked",
                    _ => "client-blocked"
                };
            }
        }
        Routes = global::Routes.Walks(map, npcs, client, server).ToArray();
    }
}
