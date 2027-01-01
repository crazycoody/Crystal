// SPDX-License-Identifier: GPL-3.0-only
using Server;
using Server.MirEnvir;

static class JevMaps
{
    // These copies also form the legacy save fingerprint. Other zones only
    // need read access to the original local file when a player visits.
    static readonly string[] LegacyMaps = ["0", "1", "2", "3", "4", "11"];

    // Copy the contents only. File.Copy carries read-only attributes from
    // a source checkout into the server's disposable, writable world.
    internal static void CopyToWorld(string source, string destination)
    {
        using var input = File.OpenRead(source);
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        input.CopyTo(output);
    }

    public static void Configure(Envir world, string database, EnumerationOptions scripts)
    {
        // Only files in Maps itself are active. Unused/ contains duplicate names.
        var root = Path.Combine(database, "Maps");
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, MatchCasing = MatchCasing.CaseInsensitive };
        foreach (string file in Directory.EnumerateFiles(root, "*.map", options))
            if (!files.TryAdd(Path.GetFileNameWithoutExtension(file), file))
                throw new InvalidDataException($"Jev 地图文件名冲突：{Path.GetFileName(file)}。");

        foreach (string name in LegacyMaps)
        {
            if (!files.TryGetValue(name, out var source) || !world.MapInfoList.Any(m => m.FileName == name))
                throw new InvalidDataException($"Jev 缺少基础地图 {name}.map 或其数据库记录。");
            string copy = Path.Combine(Settings.MapPath, name + ".map");
            CopyToWorld(source, copy);
            files[name] = copy;
        }

        var paths = new Dictionary<int, string>();
        world.MapInfoList.RemoveAll(info =>
        {
            if (!files.TryGetValue(info.FileName, out var path))
            {
                Console.Error.WriteLine($"Jev: skipping missing map #{info.Index} {info.Title} ({info.FileName}.map).");
                return true;
            }
            if (!paths.TryAdd(info.Index, path))
                throw new InvalidDataException($"Jev 地图编号 {info.Index} 重复。");
            return false;
        });
        foreach (var map in world.MapInfoList)
            map.Movements.RemoveAll(move =>
            {
                if (paths.ContainsKey(move.MapIndex)) return false;
                Console.Error.WriteLine($"Jev: skipping dangling movement #{map.Index} {map.FileName}.map {move.Source} " +
                    $"-> #{move.MapIndex} {move.Destination}.");
                return true;
            });
        world.NPCInfoList.RemoveAll(npc =>
        {
            if (paths.ContainsKey(npc.MapIndex)) return false;
            Console.Error.WriteLine($"Jev: skipping NPC #{npc.Index} {npc.Name} on missing map #{npc.MapIndex}.");
            return true;
        });

        // Script MOVE uses the database's original file name. NPC scripts may
        // instead contain Windows separators and differ in case on disk.
        var npcRoot = Path.Combine(database, "Envir", "NPCs");
        var sources = Directory.EnumerateFiles(npcRoot, "*.txt", scripts)
            .ToDictionary(file => Path.GetRelativePath(npcRoot, file).Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
        foreach (var npc in world.NPCInfoList)
        {
            string key = npc.FileName.Replace('\\', '/') + ".txt";
            if (!sources.TryGetValue(key, out var source))
            {
                Console.Error.WriteLine($"Jev: missing script {key} for NPC #{npc.Index} {npc.Name} on map #{npc.MapIndex}.");
                continue;
            }
            string relative = Path.GetRelativePath(npcRoot, source);
            npc.FileName = Path.ChangeExtension(relative, null);
            string copy = Path.Combine(Settings.NPCPath, relative);
            if (File.Exists(copy)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            CopyToWorld(source, copy);
        }
        world.ConfigureOnDemandMaps(paths);
        Console.Error.WriteLine($"Jev v{Envir.LoadVersion}: {paths.Count} maps on demand, " +
            $"{world.NPCInfoList.Count} NPCs, {world.MapInfoList.Sum(m => m.Movements.Count)} movement links.");
    }
}
