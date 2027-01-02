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
    const int AccountsOnlyFormat = 1, GuildFormat = 2, GoodsFormat = 3;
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
    GuildSnapshot? currentGuilds;
    GoodsSnapshot? currentGoods;
    record Manifest(int Format, int Version, int CustomVersion, string Database, string Current, string? Previous,
        Dictionary<int, string>? Maps = null, Dictionary<int, string>? PreviousMaps = null, string? Kind = null,
        GuildSnapshot? Guilds = null, GuildSnapshot? PreviousGuilds = null,
        GoodsSnapshot? Goods = null, GoodsSnapshot? PreviousGoods = null);

    // Keyed by NPC index, just like Envir.SaveGoods. A merchant's private BuyBack
    // becomes public stock only when the original server settles it.
    sealed record GoodsSnapshot(Dictionary<int, byte[]> Files, string Hash)
    {
        static string Digest(string accountHash, Dictionary<int, byte[]> files)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(Convert.FromHexString(accountHash));
            Span<byte> key = stackalloc byte[4];
            foreach (var (index, bytes) in files.OrderBy(pair => pair.Key))
            {
                BinaryPrimitives.WriteInt32LittleEndian(key, index);
                hash.AppendData(key);
                hash.AppendData(SHA256.HashData(bytes));
            }
            return Convert.ToHexString(hash.GetHashAndReset());
        }

        public static GoodsSnapshot Empty(string accountHash) => new([], Digest(accountHash, []));

        public static GoodsSnapshot? Capture(string accountHash, GoodsSnapshot? previous)
        {
            // Maps open on demand. Preserve shops that haven't been visited this
            // session. StopEnvir clears MapList after settlement but retains NPCs.
            var files = previous == null ? new Dictionary<int, byte[]>() : new(previous.Files);
            foreach (var npc in Envir.Main.NPCs)
            {
                if (!npc.NeedSave) continue;
                int index = npc.Info.Index;
                if (npc.UsedGoods.Count == 0) files.Remove(index);
                else files[index] = Envir.SerializeGoods(npc);
            }
            if (files.Count == 0 && previous == null) return null;
            return new GoodsSnapshot(files, Digest(accountHash, files));
        }

        public void Validate(string accountHash)
        {
            if (Files == null || Files.Any(pair => pair.Key < 0 || pair.Value == null || pair.Value.Length < 16) ||
                Hash != Digest(accountHash, Files))
                throw new InvalidDataException("商店库存校验失败，请恢复备份。");
        }

        public void Restore()
        {
            Directory.CreateDirectory(Settings.GoodsPath);
            foreach (var (index, bytes) in Files)
                File.WriteAllBytes(Path.Combine(Settings.GoodsPath, index + ".msd"), bytes);
        }
    }

    // MirADB contains only the guild count and counter. Keep the matching native
    // .mgd files in the atomic manifest, in the same order as Envir.LoadGuilds.
    sealed record GuildSnapshot(byte[][] Files, string Hash)
    {
        static string Digest(string accountHash, byte[][] files)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(Convert.FromHexString(accountHash));
            foreach (var file in files) hash.AppendData(SHA256.HashData(file));
            return Convert.ToHexString(hash.GetHashAndReset());
        }

        public static GuildSnapshot? Capture(string accountHash, int count)
        {
            var world = Envir.Main;
            if (world.GuildList.Count != count)
                throw new InvalidDataException("行会数量与账号存档不符，已取消写入。");
            if (count == 0) return null;
            var files = new byte[count][];
            for (int i = 0; i < count; i++)
            {
                var entry = world.GuildList[i];
                // As in Envir.SaveGuilds, prefer the live guild. Don't race the
                // server's asynchronous file renames or reset its NeedSave flag.
                var info = world.Guilds.Find(g => g.Guildindex == entry.GuildIndex)?.Info ?? entry;
                using var stream = new MemoryStream();
                using (var writer = new BinaryWriter(stream)) info.Save(writer);
                files[i] = stream.ToArray();
            }
            return new GuildSnapshot(files, Digest(accountHash, files));
        }

        public void Validate(string accountHash, int count)
        {
            if (Files == null || Files.Length != count || count == 0 ||
                Files.Any(file => file == null || file.Length == 0) || Hash != Digest(accountHash, Files))
                throw new InvalidDataException("行会存档校验失败，请恢复备份。");
        }

        public void Restore()
        {
            Directory.CreateDirectory(Settings.GuildPath);
            for (int i = 0; i < Files.Length; i++)
                File.WriteAllBytes(Path.Combine(Settings.GuildPath, i + ".mgd"), Files[i]);
        }
    }

    // Envir.SaveAccounts writes four Int32 fields, a UInt64 item counter and
    // an Int32 hero counter before GuildCount. Only this server version is accepted.
    static int GuildCount(byte[] data) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(28));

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

        byte[] data = ReadChecked(out _);
        currentHash = Hash(data);
        currentGoods?.Restore();
        currentGuilds?.Restore();
        File.WriteAllBytes(Envir.AccountPath, data);
        return true;
    }

    byte[] ReadChecked(out Manifest metadata)
    {
        if (!File.Exists(accountPath) || !File.Exists(manifestPath))
            throw new InvalidDataException("本机存档不完整，请恢复备份。");
        Manifest? manifest;
        try { manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(manifestPath)); }
        catch (JsonException e) { throw new InvalidDataException("存档校验文件损坏，请恢复备份。", e); }
        if (manifest == null || manifest.Format is not (AccountsOnlyFormat or GuildFormat or GoodsFormat) || manifest.Version != Envir.Version ||
            manifest.CustomVersion != Envir.CustomVersion)
            throw new InvalidDataException("本机存档与当前服务端版本不兼容。");
        // Before account mode, all v1 saves were five-profile worlds.
        if ((manifest.Kind ?? Profiles) != kind)
            throw new InvalidDataException("账号存档与五角色存档不能混用，请选择对应的存档目录。");
        if (manifest.Database != databaseHash)
            throw new InvalidDataException("存档与当前 Jev 数据库或地图不匹配。");
        byte[] data = File.ReadAllBytes(accountPath);
        var digest = Hash(data);
        if (data.Length < 32 || (digest != manifest.Current && digest != manifest.Previous) ||
            (currentHash != null && digest != currentHash))
            throw new InvalidDataException("本机存档校验失败，请恢复备份。");
        if (BinaryPrimitives.ReadInt32LittleEndian(data) != Envir.Version ||
            BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4)) != Envir.CustomVersion)
            throw new InvalidDataException("角色数据版本不兼容。");
        // A .bak restored by the player has the previous roster, which may
        // have stayed on a different map or predate per-location hashes.
        bool latest = digest == manifest.Current;
        currentMaps = latest ? manifest.Maps : manifest.PreviousMaps;
        var guilds = latest ? manifest.Guilds : manifest.PreviousGuilds;
        int count = GuildCount(data);
        if (guilds == null && count != 0)
            throw new InvalidDataException("存档缺少行会数据，请恢复完整备份。");
        if (manifest.Format == AccountsOnlyFormat && guilds != null)
            throw new InvalidDataException("行会存档版本不符。");
        guilds?.Validate(digest, count);
        if (currentHash != null && currentGuilds?.Hash != guilds?.Hash)
            throw new InvalidDataException("运行期间行会存档已改变，已取消写入。");
        var goods = latest ? manifest.Goods : manifest.PreviousGoods;
        if (manifest.Format == GoodsFormat)
        {
            if (manifest.Goods == null || (manifest.Previous != null) != (manifest.PreviousGoods != null))
                throw new InvalidDataException("存档缺少商店库存，请恢复完整备份。");
            goods!.Validate(digest);
        }
        else if (manifest.Goods != null || manifest.PreviousGoods != null)
            throw new InvalidDataException("商店库存存档版本不符。");
        if (currentHash != null && currentGoods?.Hash != goods?.Hash)
            throw new InvalidDataException("运行期间商店库存已改变，已取消写入。");
        currentGoods = goods;
        currentGuilds = guilds;
        metadata = manifest;
        if (currentMaps != null)
            foreach (var (index, expected) in currentMaps)
                if (ExtraMapHash(index) != expected)
                    throw new InvalidDataException($"存档与当前地图编号 {index} 不匹配。");
        return data;
    }

    // READY is observed outside the world thread. An existing save is already
    // durable and its live guilds may now be ticking. Only seed a new world here.
    public void CommitInitial()
    {
        if (currentHash == null) Commit(File.ReadAllBytes(Envir.AccountPath), initial: true);
    }

    public void Commit(byte[] data) => Commit(data, initial: false);

    void Commit(byte[] data, bool initial)
    {
        if (databaseHash == null) throw new InvalidOperationException();
        Manifest? existing = null;
        if (currentHash != null) ReadChecked(out existing);
        else if (File.Exists(accountPath) || File.Exists(manifestPath))
            throw new IOException("存档目录内容已改变。");
        var nextHash = Hash(data);
        var guilds = GuildSnapshot.Capture(nextHash, GuildCount(data));
        var goods = initial ? null : GoodsSnapshot.Capture(nextHash, currentGoods);
        if (nextHash == currentHash)
        {
            if (guilds?.Hash == currentGuilds?.Hash && goods?.Hash == currentGoods?.Hash) return;
            // World-only edits must not rotate the player's account backup. On
            // first upgrade, bind an explicit empty shop set to the older roster.
            var updated = existing!.Current == nextHash
                ? existing with { Guilds = guilds, Goods = goods }
                : existing with { PreviousGuilds = guilds, PreviousGoods = goods };
            if (goods != null && updated.Format != GoodsFormat)
                updated = updated with
                {
                    Format = GoodsFormat,
                    Goods = updated.Goods ?? GoodsSnapshot.Empty(updated.Current),
                    PreviousGoods = updated.Previous == null ? null :
                        updated.PreviousGoods ?? GoodsSnapshot.Empty(updated.Previous)
                };
            Replace(manifestPath, JsonSerializer.SerializeToUtf8Bytes(updated));
            currentGuilds = guilds;
            currentGoods = goods;
            return;
        }

        // Publish both acceptable digests first. If the process stops between
        // renames, either the old or the new intact MirADB still passes validation.
        var maps = SavedLocations();
        int format = guilds == null && currentGuilds == null ? AccountsOnlyFormat : GuildFormat;
        var backupGoods = currentGoods;
        if (goods != null)
        {
            format = GoodsFormat;
            if (currentHash != null) backupGoods ??= GoodsSnapshot.Empty(currentHash);
        }
        var manifest = new Manifest(format, Envir.Version, Envir.CustomVersion, databaseHash, nextHash, currentHash,
            maps, currentMaps, kind, guilds, currentGuilds, goods, backupGoods);
        Replace(manifestPath, JsonSerializer.SerializeToUtf8Bytes(manifest));
        Replace(accountPath, data, currentHash == null ? null : accountPath + ".bak");
        currentHash = nextHash;
        currentMaps = maps;
        currentGuilds = guilds;
        currentGoods = goods;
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
