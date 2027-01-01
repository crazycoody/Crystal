// SPDX-License-Identifier: MIT
using System.Drawing;
using Client.MirObjects;
using Server.MirDatabase;
using Server.MirEnvir;

static class Routes
{
    // Exact start and exit squares from Gilbert's menu and the MacWorld spawn.
    private static readonly (string Name, Point From, Point Exit)[] Cases =
    [
        ("0", new(288,616), new(302,622)), ("0141", new(2,11), new(2,12)),
        ("2", new(500,485), new(504,498)), ("0117", new(10,16), new(10,17)),
        ("3", new(361,342), new(305,324)), ("D710", new(28,21), new(27,22))
    ];

    public static IEnumerable<string> Walks(MapInfo map, IEnumerable<NPCInfo> npcs, MapReader client, Map server)
    {
        var blocked = npcs.Select(n => n.Location).Concat(map.Movements.Select(l => l.Source)).ToHashSet();
        if (map.FileName == "0") // The three fixed MacWorld practice targets.
            blocked.UnionWith([new(289,616), new(285,618), new(292,614)]);
        foreach (var (name, from, exit) in Cases)
        {
            if (name != map.FileName) continue;
            var link = map.Movements.FirstOrDefault(m => m.Source == exit);
            if (link == null)
            {
                yield return $"{name} {exit} missing movement";
                continue;
            }
            string path = FindPath(from, exit, blocked, client, server);
            yield return $"{name} ({from.X},{from.Y}) -> ({exit.X},{exit.Y}) -> #{link.MapIndex} ({link.Destination.X},{link.Destination.Y})   {path}";
        }
    }

    private static string FindPath(Point from, Point exit, HashSet<Point> blocked, MapReader client, Map server)
    {
        if (!server.ValidPoint(from) || !TileAudit.Walkable(client.MapCells[from.X, from.Y])) return "invalid start";
        var prev = new Dictionary<Point, Point> { [from] = from };
        var queue = new Queue<Point>();
        queue.Enqueue(from);
        while (queue.TryDequeue(out var p))
        {
            if (p == exit)
            {
                var steps = new Stack<string>();
                while (p != from)
                {
                    var q = prev[p];
                    steps.Push((p.Y < q.Y ? "N" : p.Y > q.Y ? "S" : "") +
                               (p.X < q.X ? "W" : p.X > q.X ? "E" : "") +
                               (client.MapCells[p.X, p.Y].DoorIndex == 0 ? "" : "*"));
                    p = q;
                }
                return $"{steps.Count} {(steps.Count == 1 ? "step" : "steps")}: {string.Join(' ', steps)}";
            }
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    var cell = new Point(p.X + dx, p.Y + dy);
                    if (prev.ContainsKey(cell) || !server.ValidPoint(cell)) continue;
                    var tile = client.MapCells[cell.X, cell.Y];
                    if (!TileAudit.Walkable(tile)) continue;
                    if (cell != exit && (blocked.Contains(cell) || tile.DoorIndex != 0)) continue;
                    prev[cell] = p;
                    queue.Enqueue(cell);
                }
        }
        return "unreachable";
    }
}
