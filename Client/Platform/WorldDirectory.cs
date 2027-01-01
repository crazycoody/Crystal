// SPDX-License-Identifier: MIT
namespace Client;

// A local Jev installation is independent from the game artwork. Do not
// change the directory while the server is using it to load maps on demand.
internal sealed class WorldDirectory(string profile)
{
    private readonly string preference = Path.Combine(Path.GetFullPath(profile), "database.txt");

    internal string Saved
    {
        get
        {
            try
            {
                if (!File.Exists(preference) || new FileInfo(preference).Length > 131072) return null;
                string folder = File.ReadAllText(preference);
                return Path.IsPathFullyQualified(folder) && !folder.Contains('\0') ? folder : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"Cannot read local database location: {ex.Message}");
                return null;
            }
        }
    }

    internal static string Normalize(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return null;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var jev = Path.Combine(root, "Jev");
        return Directory.Exists(jev) ? jev : root;
    }

    internal static string Discover(params string[] searchPaths)
    {
        foreach (var root in searchPaths)
            for (var dir = new DirectoryInfo(root); dir != null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "Crystal.Database", "Jev");
                if (File.Exists(Path.Combine(candidate, "Server.MirDB"))) return candidate;
            }
        return null;
    }

    // Quick structural check only. MacWorld validates the DB format, maps,
    // drop tables and save fingerprint before reporting READY.
    internal static string Require(string folder)
    {
        string root = Normalize(folder);
        if (root == null || !Directory.Exists(root))
            throw new DirectoryNotFoundException("未找到本机数据库。请选择 Crystal.Database 或 Jev 文件夹。");

        void RequireFile(string file, int minimum)
        {
            var info = new FileInfo(Path.Combine(root, file));
            if (!info.Exists || info.Length < minimum)
                throw new InvalidDataException($"Jev 缺少 {file} 或文件不完整。");
        }

        RequireFile("Server.MirDB", 8);
        foreach (int id in new[] { 0, 1, 2, 3, 4, 11 })
            RequireFile($"Maps/{id}.map", 8);
        foreach (string folderName in new[] { "Envir/NPCs", "Envir/Drops" })
            if (!Directory.Exists(Path.Combine(root, folderName)))
                throw new InvalidDataException($"Jev 缺少 {folderName} 文件夹。");
        return root;
    }

    internal void Remember(string folder)
    {
        string root = Require(folder);
        string directory = Path.GetDirectoryName(preference);
        Directory.CreateDirectory(directory);
        string temp = Path.Combine(directory, Path.GetRandomFileName());
        try
        {
            File.WriteAllText(temp, root);
            File.Move(temp, preference, true);
        }
        finally { File.Delete(temp); }
    }
}
