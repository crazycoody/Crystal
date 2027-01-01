// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Server;
using Server.MirEnvir;

// Only MacWorld owns this directory. Envir always runs out of its disposable
// working copy, including its normal database writes and rotating backups.
sealed class LocalSave : IDisposable
{
    const int Format = 1;
    const string Profiles = "Profiles", Accounts = "Accounts";
    const string AccountFile = "Server.MirADB";
    const string ManifestFile = "save.json";
    readonly FileStream lease;
    readonly string accountPath, manifestPath, kind;
    string? databaseHash, currentHash;
    // The original v1 fingerprint covers the database and six starter maps.
    // Never let a new optional zone invalidate a character still in Bichon.
    static readonly string[] StarterFiles = ["0", "1", "11", "2", "3", "4"];
    readonly Dictionary<int, string> loadedHashes = new();
    Dictionary<int, string>? currentMaps;
    record Manifest(int Format, int Version, int CustomVersion, string Database, string Current, string? Previous,
        Dictionary<int, string>? Maps = null, Dictionary<int, string>? PreviousMaps = null, string? Kind = null);

    public LocalSave(string directory, string database, bool accounts)
    {
        kind = accounts ? Accounts : Profiles;
        string root = CanonicalDirectory(directory);
        string source = CanonicalDirectory(database);
        if (root.Equals(source, StringComparison.OrdinalIgnoreCase) ||
            root.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("存档目录不能位于 Jev 数据库内。");

        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(root);
        else Directory.CreateDirectory(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        accountPath = Path.Combine(root, AccountFile);
        manifestPath = Path.Combine(root, ManifestFile);
        foreach (string entry in Directory.EnumerateFileSystemEntries(root))
        {
            string name = Path.GetFileName(entry);
            if ((name is not (AccountFile or "Server.MirADB.bak" or ManifestFile or ".lock" or ".DS_Store") &&
                 !name.StartsWith(".macworld-", StringComparison.Ordinal)) ||
                (File.GetAttributes(entry) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                throw new InvalidDataException("请使用独立的本机存档目录。");
        }

        try
        {
            lease = new FileStream(Path.Combine(root, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException e)
        {
            throw new IOException("存档目录已被占用或无法锁定。", e);
        }
    }

    static string CanonicalDirectory(string path)
    {
        var directory = new DirectoryInfo(path);
        if (directory.Parent == null) return directory.FullName;
        if (directory.Exists && directory.ResolveLinkTarget(true) is { } target) return target.FullName;
        return Path.Combine(CanonicalDirectory(directory.Parent.FullName), directory.Name);
    }

    public void Dispose() => lease.Dispose();

    static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));

    string ExtraMapHash(int index)
    {
        if (loadedHashes.TryGetValue(index, out var known)) return known;
        var info = Envir.Main.GetMapInfo(index) ?? throw new InvalidDataException($"存档需要地图编号 {index}。");
        string path = Envir.Main.ResolveMapPath(info);
        if (!File.Exists(path)) throw new InvalidDataException($"存档需要地图 {info.FileName}。");
        using var input = File.OpenRead(path);
        return loadedHashes[index] = Convert.ToHexString(SHA256.HashData(input));
    }

    Dictionary<int, string> SavedLocations()
    {
        var result = new Dictionary<int, string>();
        foreach (var player in Envir.Main.AccountList.SelectMany(a => a.Characters))
        {
            // NewCharacter creates a level-zero record. Only StartGame assigns
            // the initial map and bind, so there are no map files to hash yet.
            if (kind == Accounts && player.Level == 0 && player.CurrentMapIndex == 0 && player.BindMapIndex == 0)
                continue;
            Include(player.CurrentMapIndex);
            Include(player.BindMapIndex);
        }
        return result;

        void Include(int index)
        {
            var info = Envir.Main.GetMapInfo(index) ?? throw new InvalidDataException($"角色地图编号 {index} 不存在。");
            if (!StarterFiles.Contains(info.FileName)) result[index] = ExtraMapHash(index);
        }
    }

    // Called before SaveDB rewrites the temporary database with local targets.
    public bool Restore()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string file in StarterFiles.Select(n => Path.Combine(Settings.MapPath, n + ".map"))
                     .Prepend(Envir.DatabasePath))
        {
            using var stream = File.OpenRead(file);
            hash.AppendData(SHA256.HashData(stream));
        }
        databaseHash = Convert.ToHexString(hash.GetHashAndReset());
        if (!File.Exists(manifestPath) && !File.Exists(accountPath) && !File.Exists(accountPath + ".bak"))
            return false;

        byte[] data = ReadChecked();
        currentHash = Hash(data);
        File.WriteAllBytes(Envir.AccountPath, data);
        return true;
    }

    byte[] ReadChecked()
    {
        if (!File.Exists(accountPath) || !File.Exists(manifestPath))
            throw new InvalidDataException("本机存档不完整，请恢复备份。");
        Manifest? manifest;
        try { manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(manifestPath)); }
        catch (JsonException e) { throw new InvalidDataException("存档校验文件损坏，请恢复备份。", e); }
        if (manifest == null || manifest.Format != Format || manifest.Version != Envir.Version ||
            manifest.CustomVersion != Envir.CustomVersion)
            throw new InvalidDataException("本机存档与当前服务端版本不兼容。");
        // Before account mode, all v1 saves were five-profile worlds.
        if ((manifest.Kind ?? Profiles) != kind)
            throw new InvalidDataException("账号存档与五角色存档不能混用，请选择对应的存档目录。");
        if (manifest.Database != databaseHash)
            throw new InvalidDataException("存档与当前 Jev 数据库或地图不匹配。");
        byte[] data = File.ReadAllBytes(accountPath);
        var digest = Hash(data);
        if (data.Length < 8 || (digest != manifest.Current && digest != manifest.Previous) ||
            (currentHash != null && digest != currentHash))
            throw new InvalidDataException("本机存档校验失败，请恢复备份。");
        if (BinaryPrimitives.ReadInt32LittleEndian(data) != Envir.Version ||
            BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4)) != Envir.CustomVersion)
            throw new InvalidDataException("角色数据版本不兼容。");
        // A .bak restored by the player has the previous roster, which may
        // have stayed on a different map or predate per-location hashes.
        currentMaps = digest == manifest.Current ? manifest.Maps : manifest.PreviousMaps;
        if (currentMaps != null)
            foreach (var (index, expected) in currentMaps)
                if (ExtraMapHash(index) != expected)
                    throw new InvalidDataException($"存档与当前地图编号 {index} 不匹配。");
        return data;
    }

    public void Commit(byte[] data)
    {
        if (databaseHash == null) throw new InvalidOperationException();
        if (currentHash != null) ReadChecked();
        else if (File.Exists(accountPath) || File.Exists(manifestPath))
            throw new IOException("存档目录内容已改变。");
        var nextHash = Hash(data);
        if (nextHash == currentHash) return;

        // Publish both acceptable digests first. If the process stops between
        // renames, either the old or the new intact MirADB still passes validation.
        var maps = SavedLocations();
        var manifest = new Manifest(Format, Envir.Version, Envir.CustomVersion, databaseHash, nextHash, currentHash,
            maps, currentMaps, kind);
        Replace(manifestPath, JsonSerializer.SerializeToUtf8Bytes(manifest));
        Replace(accountPath, data, currentHash == null ? null : accountPath + ".bak");
        currentHash = nextHash;
        currentMaps = maps;
    }

    static void Replace(string path, byte[] data, string? backup = null)
    {
        string temp = Path.Combine(Path.GetDirectoryName(path)!, ".macworld-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(data);
                file.Flush(flushToDisk: true);
            }
            if (backup == null) File.Move(temp, path, overwrite: true);
            else File.Replace(temp, path, backup);
        }
        finally { File.Delete(temp); }
    }
}
