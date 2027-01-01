// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text.Json;
using Client.MirGraphics;
using Client.MirObjects;
using Server.MirDatabase;

internal static class PatchCoverage
{
    private record Entry(string Path, long Size);

    // Only read the local FILE records. Header lines (including URLs) are inert.
    private static Dictionary<string, Entry> ReadManifest(string file)
    {
        var result = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        int number = 0;
        foreach (var line in File.ReadLines(file))
        {
            number++;
            if (!line.StartsWith("FILE\t", StringComparison.Ordinal)) continue;
            var fields = line.Split('\t');
            if (fields.Length != 4 || !long.TryParse(fields[1], out long size) || size < 0 || string.IsNullOrWhiteSpace(fields[3]))
                throw new InvalidDataException($"Invalid FILE record at {file}:{number}.");
            string name = fields[3].Replace('\\', '/');
            if (!result.TryAdd(name, new Entry(name, size)))
                throw new InvalidDataException($"Ambiguous path {name} at {file}:{number}.");
        }
        if (result.Count == 0) throw new InvalidDataException($"No FILE records in {file}.");
        return result;
    }

    private static string Row(params object[] fields) => string.Join('\t', fields.Select(f =>
        f?.ToString()?.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ') ?? ""));

    internal static void Write(string manifest, string output, string legacy, string root,
        IEnumerable<MapInfo> maps, Dictionary<int, TileAudit> results, Dictionary<int, string> resolved, TextWriter log)
    {
        var files = ReadManifest(manifest);
        var oldFiles = legacy != null && Directory.Exists(legacy)
            ? Directory.EnumerateFiles(legacy).ToLookup(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            : null;
        Directory.CreateDirectory(output);
        using var mapRows = File.CreateText(Path.Combine(output, "maps.tsv"));
        using var libraryRows = File.CreateText(Path.Combine(output, "libraries.tsv"));
        using var details = File.CreateText(Path.Combine(output, "missing.tsv"));
        mapRows.WriteLine("Index\tName\tTitle\tFile\tFormat\tBytes\tPatchPath\tPatchBytes\tStatus\tReferences\tMissingReferences\tError");
        libraryRows.WriteLine("Library\tExpectedPath\tPatchPath\tPatchBytes\tStatus\tMaps\tReferences");
        details.WriteLine("Index\tName\tTitle\tFile\tFormat\tX\tY\tLayer\tLibrary\tExpectedPath\tImage\tFrame\tWalkable\tLibraryOffset\tCellHex\tEvidence\tLegacyFile\tLegacyOffset\tLegacyByte\tLegacyIndex\tLegacyImage");

        var missing = new Dictionary<int, string>();
        var groups = results.Values.Where(t => t.Error == null).SelectMany(t => t.LibraryReferences)
            .GroupBy(pair => pair.Key).OrderBy(g => g.Key).ToArray();
        long references = 0, missingCount = 0;
        foreach (var group in groups)
        {
            string name = MapLibraryPaths.Names.ElementAtOrDefault(group.Key);
            string path = name == null ? "" : $"Data/{name}.Lib";
            files.TryGetValue(path, out var entry);
            long count = group.Sum(pair => (long)pair.Value);
            references += count;
            if (entry == null)
            {
                missing.Add(group.Key, path);
                missingCount += count;
            }
            libraryRows.WriteLine(Row(group.Key, path, entry?.Path, entry?.Size,
                name == null ? "unmapped" : entry == null ? "missing" : "listed", group.Count(), count));
        }

        int matchingMaps = 0, absentMaps = 0, sizeMismatch = 0, affectedMaps = 0;
        long reported = 0, confirmed = 0;
        foreach (var map in maps.OrderBy(m => m.Index))
        {
            var tile = results[map.Index];
            var file = resolved.GetValueOrDefault(map.Index);
            var local = file == null ? null : Path.Combine(root, "Maps", file);
            long? bytes = local == null ? null : new FileInfo(local).Length;
            files.TryGetValue($"Map/{map.FileName}.map", out var entry);
            string status = tile.Error != null ? "unreadable" : entry == null ? "missing" :
                entry.Size != bytes ? "size-mismatch" : "matched";
            if (status == "matched") matchingMaps++;
            if (status == "missing") absentMaps++;
            if (status == "size-mismatch") sizeMismatch++;
            int gaps = tile.LibraryReferences.Where(p => missing.ContainsKey(p.Key)).Sum(p => p.Value);
            mapRows.WriteLine(Row(map.Index, map.FileName, map.Title, file, tile.Format, bytes, entry?.Path, entry?.Size,
                status, tile.LibraryReferences.Values.Sum(), gaps, tile.Error));
            if (gaps == 0 || tile.Error != null) continue;
            affectedMaps++;

            // Reopen only maps with gaps. Do not retain all 22 million cells
            // or allocate a record for every resolved position.
            var current = new MapReader(local, emptyOnFailure: false);
            byte[] raw = tile.Format == 100 ? File.ReadAllBytes(local) : null;
            var old = raw == null ? null : Legacy.Read(oldFiles?[file], tile);
            for (int x = 0; x < tile.Width; x++)
            for (int y = 0; y < tile.Height; y++)
            {
                var cell = current.MapCells[x, y];
                Record("back", cell.BackIndex, cell.BackImage, TileAudit.BackFrame(cell, x, y), 0);
                Record("middle", cell.MiddleIndex, cell.MiddleImage, TileAudit.MiddleFrame(cell), 6);
                Record("front", cell.FrontIndex, (ushort)cell.FrontImage, TileAudit.FrontFrame(cell), 10);

                void Record(string layer, int id, int image, int frame, int offset)
                {
                    if (frame < 0 || !missing.TryGetValue(id, out string path)) return;
                    int n = x * tile.Height + y;
                    int start = 8 + n * 26;
                    int? libraryOffset = raw == null ? null : start + offset;
                    string cellHex = raw == null ? "" : Convert.ToHexString(raw, start, 26);
                    var evidence = old != null && layer == "front" && id == 257 ? old : null;
                    var prior = evidence?.Reader?.MapCells[x, y];
                    int? oldOffset = prior == null ? null : 54 + n * 15 + 12;
                    byte? code = prior == null ? null : evidence.Raw[oldOffset.Value];
                    bool verified = code == 255 && SameCell(cell, prior);
                    string reason = verified ? "legacy-ff-match" : prior != null ? "reference-mismatch" :
                        evidence?.Reason ?? "unverified";
                    if (verified) confirmed++;
                    reported++;
                    details.WriteLine(Row(map.Index, map.FileName, map.Title, file, tile.Format,
                        x, y, layer, id, path, image, frame, TileAudit.Walkable(cell), libraryOffset, cellHex,
                        reason, evidence?.Name, oldOffset, code?.ToString("X2"), prior?.FrontIndex, (ushort?)prior?.FrontImage));
                }
            }
        }
        if (reported != missingCount) throw new InvalidDataException("Library totals changed while scanning maps.");

        var summary = new
        {
            Manifest = Path.GetFileName(manifest), ManifestFiles = files.Count,
            ManifestSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(manifest))),
            Maps = results.Count, MatchedMaps = matchingMaps, MissingMaps = absentMaps,
            MapSizeMismatches = sizeMismatch, UnreadableMaps = results.Values.Count(t => t.Error != null),
            Libraries = groups.Length, ListedLibraries = groups.Length - missing.Count, MissingLibraries = missing,
            References = references, MissingReferences = reported, AffectedMaps = affectedMaps,
            LegacyFFMatches = confirmed, UnverifiedReferences = reported - confirmed
        };
        File.WriteAllText(Path.Combine(output, "summary.json"),
            JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine);
        log.WriteLine($"Coverage: {matchingMaps}/{results.Count} maps match name and length; " +
            $"{summary.ListedLibraries}/{groups.Length} libraries listed; {reported}/{references} references missing; " +
            $"{confirmed} match legacy FF, {reported - confirmed} unverified.");
    }

    // Never infer a sentinel from the library ID, map name or edge position.
    // Require the same format-1 source fields and the client's -1 result.
    private static bool SameCell(CellInfo cell, CellInfo old) =>
        old.FrontIndex == -1 && old.FrontImage == cell.FrontImage &&
        old.BackIndex == cell.BackIndex && old.BackImage == cell.BackImage &&
        old.MiddleIndex == cell.MiddleIndex && old.MiddleImage == cell.MiddleImage &&
        old.FrontAnimationFrame == cell.FrontAnimationFrame && old.FrontAnimationTick == cell.FrontAnimationTick &&
        old.DoorIndex == cell.DoorIndex && old.DoorOffset == cell.DoorOffset && old.Light == cell.Light;

    private record Legacy(string Reason, string Name = null, MapReader Reader = null, byte[] Raw = null)
    {
        internal static Legacy Read(IEnumerable<string> names, TileAudit tile)
        {
            var paths = names?.Take(2).ToArray();
            if (paths == null || paths.Length == 0) return new("no-reference");
            if (paths.Length != 1) return new("ambiguous-reference");
            var path = paths[0];
            try
            {
                if (new FileInfo(path).Length != 54L + 15L * tile.Width * tile.Height)
                    return new("different-size", path);
                byte[] data = File.ReadAllBytes(path);
                if (!data.AsSpan(0, 17).SequenceEqual("\x10Map 2010 Ver 1.0"u8))
                    return new("not-format-1", path);
                var reader = new MapReader(path, emptyOnFailure: false);
                if (reader.Width != tile.Width || reader.Height != tile.Height) return new("different-dimensions", path);
                return new(null, path, reader, data);
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                return new("unreadable-reference", path);
            }
        }
    }
}
