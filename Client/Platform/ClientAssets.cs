// SPDX-License-Identifier: MIT
using Client.MirGraphics;
using System.Collections.Concurrent;

namespace Client;

// Treat an existing Windows installation as read-only, even on case-sensitive volumes.
internal sealed class ClientAssets
{
    internal string Root { get; }
    internal static IReadOnlyList<string> Core { get; } = new[] {
        "Prguse", "Prguse2", "Title", "ChrSel", "MMap", "Items", "DNItems", "Magic", "Effect",
        MapLibraryPaths.Names[0], MapLibraryPaths.Names[1], MapLibraryPaths.Names[2]
    };
    private readonly ConcurrentDictionary<string, Dictionary<string,string>> directories = new();

    internal ClientAssets(string location)
    {
        var dir = new DirectoryInfo(location);
        if (!dir.Exists) throw new DirectoryNotFoundException(dir.FullName);
        Root = dir.Name.Equals("Data", StringComparison.OrdinalIgnoreCase) && dir.Parent != null
            ? dir.Parent.FullName : dir.FullName;
    }

    internal string Resolve(string path)
    {
        if (Path.IsPathFullyQualified(path)) return path;
        string current = Root;
        foreach (string part in path.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            var next = Path.Combine(current, part);
            if (!File.Exists(next) && !Directory.Exists(next) && Directory.Exists(current))
            {
                var entries = directories.GetOrAdd(current, folder =>
                {
                    var names = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string entry in Directory.EnumerateFileSystemEntries(folder).Order(StringComparer.Ordinal))
                        names.TryAdd(Path.GetFileName(entry), entry);
                    return names;
                });
                if (entries.TryGetValue(part, out string actual)) next = actual;
            }
            current = next;
        }
        return Path.EndsInDirectorySeparator(path) ? current + Path.DirectorySeparatorChar : current;
    }

    // A fast startup sample, not a claim that every animation can be decoded.
    internal static string WorldStatus(ClientAssets pack)
    {
        if (pack == null) return "未找到客户端 Data 目录。";
        try
        {
            bool Readable(string path) => File.Exists(path) && new MLibrary(path).HasReadableSample();
            var absent = new List<string>();
            foreach (string file in new[] { "Prguse", "Title", "ChrSel", MapLibraryPaths.Names[0] })
                if (!Readable(pack.Resolve($"Data/{file}.Lib"))) absent.Add(file + ".Lib");
            foreach (string group in new[] { "CArmour", "Monster", "NPC" })
            {
                string dir = pack.Resolve("Data/" + group);
                if (!Directory.Exists(dir) || !Directory.EnumerateFiles(dir)
                    .Where(f => Path.GetExtension(f).Equals(".Lib", StringComparison.OrdinalIgnoreCase) &&
                        ushort.TryParse(Path.GetFileNameWithoutExtension(f), out _))
                    .Order(StringComparer.OrdinalIgnoreCase).Any(Readable))
                    absent.Add(group + "/*.Lib");
            }
            return absent.Count == 0 ? null : "缺少可读取的图库  " + string.Join("、", absent);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ex.Message; }
    }

    internal static ClientAssets Discover(string binaries, string home)
    {
        var bin = new DirectoryInfo(binaries);
        // Crystal.app/Contents/MacOS, or Crystal-win-x64/Client.
        var beside = bin.Parent?.Name == "Contents" && bin.Parent.Parent?.Name.EndsWith(".app") == true
            ? bin.Parent.Parent.Parent : bin.Parent;
        var folder = beside?.FullName ?? binaries;
        foreach (string candidate in new[] {
            Path.Combine(home, "Assets"), Path.Combine(binaries, "Assets"), binaries,
            Path.Combine(folder, "Assets"), folder, Path.Combine(folder, "Client", "Release"),
            Path.Combine(folder, "Client", "Debug")
        })
        {
            if (!Directory.Exists(candidate)) continue;
            try
            {
                var pack = new ClientAssets(candidate);
                if (Core.Any(name => File.Exists(pack.Resolve("Data/" + name + ".Lib")))) return pack;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"Cannot inspect {candidate}: {ex.Message}");
            }
        }
        return null;
    }

    // This checks index structure and the first populated image record, not every pixel.
    internal static readonly EnumerationOptions ScanOptions = new() {
        RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint,
        MatchCasing = MatchCasing.CaseInsensitive
    };

    internal bool Check(TextWriter output) => Check(output, out _, out _, out _);

    internal static bool AllowsEmptyLibrary(string relativePath)
    {
        string path = relativePath.Replace('\\', '/');
        if (!path.EndsWith(".Lib", StringComparison.OrdinalIgnoreCase)) return false;
        const string monster = "Data/Monster/";
        if (path.StartsWith(monster, StringComparison.OrdinalIgnoreCase))
        {
            var id = path.AsSpan(monster.Length, path.Length - monster.Length - 4);
            return id.Length is > 0 and <= 5 && !id.ContainsAnyExceptInRange('0', '9') && ushort.TryParse(id, out _);
        }
        return path.StartsWith("Data/Map/", StringComparison.OrdinalIgnoreCase) &&
               !Core.Any(name => path.Equals($"Data/{name}.Lib", StringComparison.OrdinalIgnoreCase));
    }

    internal bool Check(TextWriter output, out int total, out int bad, out int missing)
    {
        output.WriteLine($"ASSETS {Root}");
        total = bad = missing = 0;
        try
        {
            foreach (var name in Core)
            {
                if (File.Exists(Resolve("Data/" + name + ".Lib"))) continue;
                output.WriteLine($"MISSING Data/{name}.Lib");
                missing++;
            }
            var data = Resolve("Data");
            if (Directory.Exists(data))
                foreach (var file in Directory.EnumerateFiles(data, "*.Lib", ScanOptions))
                {
                    total++;
                    var library = new MLibrary(file);
                    if (library.HasReadableSample()) continue;
                    string relative = Path.GetRelativePath(Root, file);
                    if (AllowsEmptyLibrary(relative) && library.IsEmptyLibrary())
                    {
                        output.WriteLine($"EMPTY {relative}");
                        continue;
                    }
                    output.WriteLine($"INVALID_SAMPLE {relative}");
                    bad++;
                }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            output.WriteLine($"READ_ERROR {ex.Message}");
            return false;
        }
        output.WriteLine($"LIB_CHECK files={total} invalidSamples={bad} missingCore={missing}");
        return total > 0 && bad == 0 && missing == 0;
    }
}
