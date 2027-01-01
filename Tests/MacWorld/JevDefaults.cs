// SPDX-License-Identifier: GPL-3.0-only
using Server;

// Install configuration in the disposable working directory before the first
// access to Settings: its static INI reader caches Setup.ini on construction.
internal static class JevDefaults
{
    private static readonly HashSet<string> Sections = new(StringComparer.Ordinal)
    {
        "[Permission]", "[Game]", "[Optional]", "[Database]", "[Rested]", "[Items]",
        "[PKTown]", "[DropGold]", "[Bonus]", "[IntelligentCreatures]", "[Observe]"
    };

    internal static void Prepare(string database)
    {
        string configs = Path.Combine(database, "Configs");
        if (!Directory.Exists(configs))
            throw new InvalidDataException("正常本机服需要 Jev/Configs 目录。");
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint };
        var files = Directory.EnumerateFiles(configs, "*", options)
            .ToDictionary(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase);
        if (!files.TryGetValue("Setup.ini", out var setup))
            throw new InvalidDataException("正常本机服需要 Jev/Configs/Setup.ini。");
        Directory.CreateDirectory("Configs");
        bool include = false;
        using (var writer = File.CreateText(Path.Combine("Configs", "Setup.ini")))
        {
            foreach (string line in File.ReadLines(setup))
            {
                if (line.TrimStart().StartsWith('[')) include = Sections.Contains(line.Trim());
                if (line.TrimStart().StartsWith("GameMasterEffect=", StringComparison.OrdinalIgnoreCase)) continue;
                if (include) writer.WriteLine(line);
            }
        }
        // Preserve the names consumed by Server.Settings on case-sensitive volumes.
        string[] names = [
            "ExpList", "HeroExpList", "OrbsExpList", "Attributes", "BaseStats", "WorldMap",
            "RandomItemStats", "Mines", "GuildSettings", "AwakeningSystem", "FishingSystem",
            "MailSystem", "RefineSystem", "MarriageSystem", "MentorSystem", "GoodsSystem",
            "MonsterRarity", "GemSystem", "HeroSettings", "BeneConfig", "BloodDice",
            "SWBuffConfig", "StatueBuffConfig"
        ];
        foreach (string name in names.Concat(Enum.GetNames<MirClass>()
                     .SelectMany(job => new[] { "BaseStats" + job, "HeroBaseStats" + job })))
        {
            string file = name + ".ini";
            if (files.TryGetValue(file, out var source))
                JevMaps.CopyToWorld(source, Path.Combine("Configs", file));
        }

        // Settings.Load would otherwise create empty global scripts and a blank notice.
        var environment = Path.Combine(database, "Envir");
        foreach (string file in new[] { "Notice.txt", "LineMessage.txt", "DisabledChars.txt",
                     "NPCs/00Default.txt", "NPCs/00Monster.txt", "NPCs/00Robot.txt" })
        {
            string path = Path.Combine(environment, file);
            if (File.Exists(path) && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                Copy(path);
        }
        options.RecurseSubdirectories = true;
        options.MatchCasing = MatchCasing.CaseInsensitive;
        foreach (string folder in new[] { "SystemScripts/00Default", "NameLists" })
        {
            string dir = Path.Combine(environment, folder);
            if (!Directory.Exists(dir)) continue;
            foreach (string source in Directory.EnumerateFiles(dir, "*.txt", options)) Copy(source);
        }

        void Copy(string source)
        {
            string copy = Path.Combine("Envir", Path.GetRelativePath(environment, source));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            JevMaps.CopyToWorld(source, copy);
        }
    }

    // NPCScript opens #INSERT and #INCLUDE paths relative to Envir verbatim.
    // Only rewrite script references that resolve to a file in this local copy.
    internal static void ResolveScripts()
    {
        string[] folders = [Settings.NPCPath, Path.Combine(Settings.EnvirPath, "SystemScripts")];
        var scripts = folders.Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.txt", SearchOption.AllDirectories))
            .ToDictionary(path => Path.GetRelativePath(Settings.EnvirPath, path).Replace('\\', '/'),
                          StringComparer.OrdinalIgnoreCase);
        foreach (string file in scripts.Values)
        {
            var lines = File.ReadAllLines(file);
            bool changed = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (!line.StartsWith("#INSERT [", StringComparison.OrdinalIgnoreCase) &&
                    !line.StartsWith("#INCLUDE [", StringComparison.OrdinalIgnoreCase)) continue;
                int start = line.IndexOf('[') + 1, end = line.IndexOf("] ", start, StringComparison.Ordinal);
                if (end <= start || !scripts.TryGetValue(line[start..end].Replace('\\', '/'), out string? script)) continue;
                string relative = Path.GetRelativePath(Settings.EnvirPath, script);
                if (line[start..end] == relative) continue;
                lines[i] = line[..start] + relative + line[end..];
                changed = true;
            }
            if (changed) File.WriteAllLines(file, lines);
        }
    }

    internal static void Report()
    {
        Console.Error.WriteLine($"Jev accounts: register={Settings.AllowNewAccount} password={Settings.AllowChangePassword} " +
            $"create={Settings.AllowNewCharacter} delete={Settings.AllowDeleteCharacter} start={Settings.AllowStartGame} " +
            $"assassin={Settings.AllowCreateAssassin} archer={Settings.AllowCreateArcher} " +
            $"exp1={Settings.ExperienceList[0]} exp2={Settings.ExperienceList[1]} " +
            $"expRate={Settings.ExpRate} dropRate={Settings.DropRate} rarity={Settings.MonsterRarityEnabled} " +
            $"warriorHpGainRate={Settings.ClassBaseStats[0].Stats.FirstOrDefault(s => s.Type == Stat.HP)?.GainRate}");
    }
}
