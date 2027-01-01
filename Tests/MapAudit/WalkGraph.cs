// SPDX-License-Identifier: MIT
using System.Drawing;
using Server.MirDatabase;

// Model a solo walk without hole spells, conquest access or NPC ENTERMAP.
// Doors may open. Ignore live occupancy by players, monsters and NPCs.
sealed class WalkGraph
{
    private readonly record struct Landing(int Map, Point Cell);
    private readonly Dictionary<Landing, Landing> exits = [];
    private readonly Dictionary<Landing, int> regions = [];
    private readonly List<(int From, int To)> edges = [];
    private int regionId;
    internal int TriggerCount => exits.Count;
    internal readonly HashSet<MovementInfo> Selected = [];
    internal int EligibleLinks { get; private set; }
    internal readonly HashSet<int> Village, Transport, RoundTrip;

    internal WalkGraph(Dictionary<int, MapInfo> maps, Dictionary<int, TileAudit> tiles)
    {
        int Map(string file) => maps.Values.Single(m => m.FileName == file).Index;
        Landing village = new(Map("0"), new(288, 616));
        Landing[] transport =
        [
            new(Map("0"), new(296, 222)), new(Map("2"), new(500, 485)), new(Map("3"), new(361, 342)),
            new(Map("11"), new(163, 337)), new(Map("4"), new(264, 257)), new(Map("1"), new(315, 82))
        ];
        foreach (var m in maps.Values)
            foreach (var l in m.Movements)
            {
                if (l.NeedHole || l.NeedMove || l.ConquestIndex > 0) continue;
                if (tiles[m.Index].State(l.Source) is not ("open" or "door")) continue;
                if (!tiles.TryGetValue(l.MapIndex, out var t) || t.State(l.Destination) is not ("open" or "door")) continue;
                EligibleLinks++;
                // PlayerObject.CheckMovement stops at the first eligible link.
                if (exits.TryAdd(new(m.Index, l.Source), new(l.MapIndex, l.Destination))) Selected.Add(l);
            }

        var entries = exits.Values.Concat(transport).Append(village).Distinct().ToLookup(l => l.Map);
        var pending = new List<(int From, Landing To)>();
        foreach (var (id, t) in tiles)
            if (t.Error == null) LabelMap(id, t, entries[id], pending);
        foreach (var (region, target) in pending) edges.Add((region, regions[target]));

        var forward = edges.ToLookup(e => e.From, e => e.To);
        var backward = edges.ToLookup(e => e.To, e => e.From);
        var fromVillage = Visit(forward, [village]);
        var back = Visit(backward, [village]);
        var fromTransport = Visit(forward, transport);
        Village = [];
        Transport = [];
        RoundTrip = [];
        foreach (var (p, region) in regions)
        {
            if (fromTransport.Contains(region)) Transport.Add(p.Map);
            if (!fromVillage.Contains(region)) continue;
            Village.Add(p.Map);
            if (back.Contains(region)) RoundTrip.Add(p.Map);
        }
    }

    private HashSet<int> Visit(ILookup<int, int> graph, IEnumerable<Landing> starts)
    {
        var seen = new HashSet<int>();
        var q = new Queue<int>(starts.Where(regions.ContainsKey).Select(p => regions[p]));
        while (q.TryDequeue(out int id))
            if (seen.Add(id))
                foreach (var next in graph[id]) q.Enqueue(next);
        return seen;
    }

    private void LabelMap(int id, TileAudit tiles, IEnumerable<Landing> entries, List<(int, Landing)> pending)
    {
        var walk = tiles.Passable;
        int w = tiles.Width, h = tiles.Height;
        int Offset(Point p) => p.X * h + p.Y;
        var labels = new int[walk.Length];
        var q = new Queue<Point>();
        var triggers = exits.Keys.Where(p => p.Map == id).ToArray();
        // A trigger cannot be crossed like a regular floor cell. Negative labels
        // represent arriving *on* that tile from another map without stepping.
        foreach (var p in triggers) labels[Offset(p.Cell)] = -(++regionId);
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
            {
                int start = x * h + y;
                if (!walk[start] || labels[start] != 0) continue;
                labels[start] = ++regionId;
                q.Enqueue(new(x, y));
                while (q.TryDequeue(out var p))
                    for (int a = Math.Max(0, p.X - 1); a <= Math.Min(w - 1, p.X + 1); a++)
                        for (int b = Math.Max(0, p.Y - 1); b <= Math.Min(h - 1, p.Y + 1); b++)
                        {
                            int i = a * h + b;
                            if (!walk[i] || labels[i] != 0) continue;
                            labels[i] = regionId;
                            q.Enqueue(new(a, b));
                        }
            }

        foreach (var p in entries)
            if ((uint)p.Cell.X < w && (uint)p.Cell.Y < h && walk[Offset(p.Cell)])
                regions[p] = labels[Offset(p.Cell)];
        foreach (var p in triggers)
        {
            int trigger = labels[Offset(p.Cell)];
            for (int x = Math.Max(0, p.Cell.X - 1); x <= Math.Min(w - 1, p.Cell.X + 1); x++)
                for (int y = Math.Max(0, p.Cell.Y - 1); y <= Math.Min(h - 1, p.Cell.Y + 1); y++)
                {
                    int adjacent = labels[x * h + y];
                    if (adjacent == 0 || adjacent == trigger) continue;
                    pending.Add((adjacent, exits[p]));
                    // Leaving a trigger for an ordinary tile is unrestricted.
                    if (adjacent > 0) edges.Add((trigger, adjacent));
                }
        }
    }
}
