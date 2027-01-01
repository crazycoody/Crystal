// SPDX-License-Identifier: MIT
using System.Text.Json;
using Client.MirGraphics;
using Server.MirEnvir;

const string usage = "Usage: MapAudit <Jev directory> [--json] [--patch-files <manifest.tsv> [--coverage-dir <directory>] [--legacy-maps <directory>]]";
bool json = false;
string manifest = null, output = null, legacy = null;
var options = new Queue<string>(args.Skip(1));
while (options.TryDequeue(out var option))
{
    if (option == "--json") { json = true; continue; }
    if (!options.TryDequeue(out var value) || value.StartsWith("--") ||
        option is not ("--patch-files" or "--coverage-dir" or "--legacy-maps"))
    {
        Console.Error.WriteLine(usage);
        return 2;
    }
    if (option == "--patch-files") manifest = Path.GetFullPath(value);
    if (option == "--coverage-dir") output = Path.GetFullPath(value);
    if (option == "--legacy-maps") legacy = Path.GetFullPath(value);
}
if (args.Length == 0 || args[0].StartsWith("--") || (manifest == null && (output != null || legacy != null)))
{
    Console.Error.WriteLine(usage);
    return 2;
}

var root = Path.GetFullPath(args[0]);
output ??= Path.GetFullPath(Path.Combine("Build", "map-coverage"));
var log = json ? Console.Error : Console.Out;
var scratch = Directory.CreateTempSubdirectory("crystal-map-audit-");
string cwd = Environment.CurrentDirectory;
try
{
    Environment.CurrentDirectory = scratch.FullName;
    using (var source = File.OpenRead(Path.Combine(root, "Server.MirDB")))
    using (var copy = File.Create(Envir.DatabasePath))
        source.CopyTo(copy);
    var world = Envir.Main;
    if (!world.LoadDB() || Envir.LoadVersion != 111)
        throw new InvalidDataException("Expected a Jev v111 database.");
    Directory.CreateDirectory(Server.Settings.MapPath);
    var maps = world.MapInfoList.ToDictionary(m => m.Index);
    var npcs = world.NPCInfoList.ToLookup(n => n.MapIndex);
    var incoming = maps.Values.SelectMany(m => m.Movements).ToLookup(link => link.MapIndex);
    // Compare directory entries even when the host filesystem ignores case.
    var files = Directory.EnumerateFiles(Path.Combine(root, "Maps"))
        .Where(f => Path.GetExtension(f).Equals(".map", StringComparison.OrdinalIgnoreCase))
        .Order(StringComparer.Ordinal).ToArray();
    var byName = files.ToLookup(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase);
    var previews = Path.Combine(root, "Envir", "Previews", "Minimaps");
    var results = new Dictionary<int, TileAudit>();
    var resolved = new Dictionary<int, string>();
    int sinceCollection = 0;
    foreach (var m in maps.Values)
    {
        var tiles = results[m.Index] = new TileAudit();
        var names = byName[m.FileName].ToArray();
        if (names.Length != 1)
        {
            tiles.Error = names.Length == 0 ? "missing-file" : "ambiguous-name";
            continue;
        }
        resolved[m.Index] = Path.GetFileName(names[0]);
        var endpoints = m.Movements.Select(l => l.Source).Union(incoming[m.Index].Select(l => l.Destination));
        try
        {
            tiles.Scan(names[0], m, npcs[m.Index], endpoints);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException)
        {
            tiles.Error = e.Message;
        }
        sinceCollection += tiles.Width * tiles.Height;
        if (sinceCollection >= 500_000)
        {
            GC.Collect();
            sinceCollection = 0;
        }
    }

    var graph = new WalkGraph(maps, results);
    var report = maps.Values.Select(m => new
    {
        m.Index, m.FileName, m.Title, m.MiniMap, m.BigMap,
        HasPreview = m.MiniMap != 0 && File.Exists(Path.Combine(previews, m.MiniMap + ".bmp")),
        File = resolved.GetValueOrDefault(m.Index),
        Tiles = results[m.Index],
        WalkFromVillage = graph.Village.Contains(m.Index),
        RoundTripVillage = graph.RoundTrip.Contains(m.Index),
        WalkFromTransport = graph.Transport.Contains(m.Index),
        Links = m.Movements.Select(l => new
        {
            l.MapIndex, l.Source, l.Destination, l.NeedHole, l.NeedMove, l.ShowOnBigMap, l.ConquestIndex, l.Icon,
            From = results[m.Index].State(l.Source),
            To = results.TryGetValue(l.MapIndex, out var target) ? target.State(l.Destination) : "unknown-map",
            Automatic = graph.Selected.Contains(l),
            SharedSource = m.Movements.Count(other => other.Source == l.Source) > 1
        }).ToArray(),
        NPCs = npcs[m.Index].Select(n => new { n.Name, n.FileName, n.Location, n.ShowOnBigMap, n.BigMapIcon })
    }).ToArray();
    var links = report.SelectMany(r => r.Links).ToArray();
    var tilesLoaded = results.Values.Where(t => t.Error == null).ToArray();
    var mismatch = report.Where(r => r.File != null && r.FileName + ".map" != r.File).ToArray();
    var unused = files.Select(Path.GetFileName).Except(resolved.Values).ToArray();
    static bool Open(string status) => status is "open" or "door";
    static string Counts<T>(IEnumerable<T> values) =>
        string.Join(", ", values.GroupBy(v => v).OrderBy(g => g.Key).Select(g => $"{g.Key}={g.Count()}"));

    log.WriteLine($"Jev v{Envir.LoadVersion}: {maps.Count} records, {files.Length} top-level map files, {unused.Length} unreferenced");
    log.WriteLine($"Loaded {tilesLoaded.Length}, errors {maps.Count - tilesLoaded.Length}, case differences {mismatch.Length}, formats {Counts(tilesLoaded.Select(t => t.Format))}");
    log.WriteLine($"MiniMap: no ID {report.Count(r => r.MiniMap == 0)}, found {report.Count(r => r.HasPreview)}, missing {report.Count(r => r.MiniMap > 0 && !r.HasPreview)}");
    log.WriteLine($"Tiles {tilesLoaded.Sum(t => t.Width * t.Height)}, back {tilesLoaded.Sum(t => t.Back)}, middle {tilesLoaded.Sum(t => t.Middle)}, front {tilesLoaded.Sum(t => t.Front)}, doors {tilesLoaded.Sum(t => t.Doors)}");
    log.WriteLine($"Walkable: client {tilesLoaded.Sum(t => t.ClientWalkable)}, server {tilesLoaded.Sum(t => t.ServerWalkable)}, disagreements {tilesLoaded.Sum(t => t.Disagree)}");
    log.WriteLine($"Links: {links.Length}, both endpoints walkable {links.Count(l => Open(l.From) && Open(l.To))}");
    log.WriteLine($"Sources: {Counts(links.Select(l => l.From))}. Destinations: {Counts(links.Select(l => l.To))}.");
    log.WriteLine($"NeedMove {links.Count(l => l.NeedMove)}, NeedHole {links.Count(l => l.NeedHole)}, conquest {links.Count(l => l.ConquestIndex > 0)}, ShowOnBigMap {links.Count(l => l.ShowOnBigMap)}, shared-source rows {links.Count(l => l.SharedSource)}");
    log.WriteLine($"Unconditional links {graph.EligibleLinks}, distinct trigger cells {graph.TriggerCount}");
    log.WriteLine($"Static walk: {graph.Village.Count} maps from village, {graph.RoundTrip.Count} round-trip, {graph.Transport.Count} from Gilbert's six destinations");
    var libraries = tilesLoaded.SelectMany(t => t.LibraryReferences).GroupBy(pair => pair.Key)
        .OrderByDescending(group => group.Count()).ThenBy(group => group.Key);
    foreach (var group in libraries)
    {
        var name = MapLibraryPaths.Names.ElementAtOrDefault(group.Key);
        var path = name == null ? "UNMAPPED" : $"Data/{name}.Lib";
        log.WriteLine($"LIB {group.Key} {path} maps={group.Count()} references={group.Sum(pair => pair.Value)}");
    }
    foreach (var r in report)
    {
        if (r.Tiles.Error != null) log.WriteLine($"#{r.Index} {r.FileName}: {r.Tiles.Error}");
        if (r.Tiles.Disagree != 0) log.WriteLine($"#{r.Index} {r.FileName}: {r.Tiles.Disagree} disagreements");
        foreach (var l in r.Links.Where(l => !Open(l.From) || !Open(l.To)))
            log.WriteLine($"#{r.Index} {r.FileName} {l.Source} {l.From} -> #{l.MapIndex} {l.Destination} {l.To}");
    }
    log.WriteLine($"Case differences: {string.Join(", ", mismatch.Select(r => r.FileName + "=>" + r.File))}");
    log.WriteLine($"Unreferenced: {string.Join(", ", unused)}");
    foreach (var route in tilesLoaded.SelectMany(t => t.Routes)) log.WriteLine(route);
    if (manifest != null)
        PatchCoverage.Write(manifest, output, legacy, root, maps.Values, results, resolved, log);
    if (json)
        JsonSerializer.Serialize(Console.OpenStandardOutput(), report, new JsonSerializerOptions { IncludeFields = true, WriteIndented = true });
    return tilesLoaded.Length == maps.Count && tilesLoaded.All(t => t.Disagree == 0) ? 0 : 1;
}
catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
finally
{
    Environment.CurrentDirectory = cwd;
    scratch.Delete(recursive: true);
}
