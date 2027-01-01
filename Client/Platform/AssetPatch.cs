// SPDX-License-Identifier: MIT
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Client.MirGraphics;
using Client.MirObjects;
using Client.Utils;

namespace Client;

// AutoPatcherAdminV2 publishes an uncompressed BinaryWriter list named PList.gz.
// Only artwork and map data belong in this cache. Never replace the signed app.
internal static class AssetPatch
{
    private sealed record Entry(string Remote, string Local, int Size, int WireSize, long Stamp);
    private sealed record Installed(Entry File, string Hash);
    private sealed record Receipt(string Origin, Dictionary<string, Installed> Files);
    private const string Index = "assets.json";

    private static List<Entry> Parse(Stream stream)
    {
        using var reader = new BinaryReader(stream, new UTF8Encoding(false, true), leaveOpen: true);
        int count = reader.ReadInt32();
        if (count is < 1 or > 200000) throw new InvalidDataException("补丁清单格式不正确。");
        var entries = new List<Entry>();
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        for (int i = 0; i < count; i++)
        {
            var item = new FileInformation(reader);
            string name = item.FileName.Replace('\\', '/');
            if (name.StartsWith("./", StringComparison.Ordinal)) name = name[2..];
            if (name.Length is 0 or > 1024 || name.Split('/').Any(InvalidPart))
                throw new InvalidDataException("补丁清单中包含无效路径。");
            int slash = name.IndexOf('/');
            if (slash < 0) continue;
            string root = name[..slash].ToLowerInvariant();
            bool library = root == "data" && name.EndsWith(".Lib", StringComparison.OrdinalIgnoreCase);
            bool map = (root == "map" || root == "maps") && name.EndsWith(".map", StringComparison.OrdinalIgnoreCase);
            if (!library && !map) continue;
            string local = ((library ? "Data" : "Map") + name[slash..]).Normalize();
            if (!unique.Add(local) || item.Length <= 0 || item.Compressed < 0 ||
                (map && item.Length > 160 * 1024 * 1024) || (total += item.Length) > (128L << 30))
                throw new InvalidDataException($"重复路径或无效资源大小 {local}");
            entries.Add(new Entry(name, local, item.Length, item.Compressed, item.Creation.ToBinary()));
        }
        if (stream.Position != stream.Length || !entries.Any(e => e.Local.StartsWith("Data/")))
            throw new InvalidDataException("清单含多余数据或未包含客户端图库。");
        return entries;
    }

    private static async Task<List<Entry>> ReadList(AssetSource source, CancellationToken ct)
    {
        using var list = new MemoryStream();
        await source.FetchAsync(source.Manifest, list, 0, ct);
        list.Position = 0;
        return Parse(list);
    }

    // Share the install parser, but never fetch a payload or touch the selected pack.
    internal static async Task<string> PreviewAsync(string location, CancellationToken ct, bool listFiles = false)
    {
        using var source = new AssetSource(location);
        var entries = await ReadList(source, ct);
        var paths = entries.Select(e => e.Local).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int libraries = paths.Count(p => p.StartsWith("Data/"));
        int core = ClientAssets.Core.Count(name => paths.Contains($"Data/{name.Replace('\\', '/')}.Lib"));
        long bytes = entries.Sum(e => (long)e.Size);
        long? wireBytes = entries.Any(e => e.WireSize == 0) ? null : entries.Sum(e => (long)e.WireSize);
        string size = wireBytes.HasValue ? $"{wireBytes / 1048576d:N1} MiB" : "未知";
        string summary = Settings.Language == "Chinese"
            ? $"清单含 {libraries} 个图库、{entries.Count - libraries} 张地图，常用图库 {core}/{ClientAssets.Core.Count}。首次下载 {size}，解包占用 {bytes / 1048576d:N1} MiB。"
            : $"libraries={libraries} maps={entries.Count - libraries} core={core}/{ClientAssets.Core.Count} unpackedBytes={bytes} wireBytes={wireBytes?.ToString() ?? "unknown"}";
        if (listFiles)
            summary += "\n" + string.Join('\n', entries.Select(e => $"FILE\t{e.Size}\t{e.WireSize}\t{e.Local}"));
        return $"{source.Identity.TrimEnd('/')}/{source.Manifest}\n{summary}";
    }

    private static bool InvalidPart(string part)
    {
        if (part.Length is 0 or > 255 || part.EndsWith('.') || part.EndsWith(' ') ||
            part.Any(c => char.IsControl(c) || "<>:\"|?*".Contains(c))) return true;
        string stem = part.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is "CON" or "NUL" or "AUX" or "PRN" ||
            stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsDigit(stem[3]);
    }

    private static string OriginKey(string identity) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));

    internal static int PendingCount(string store, string identity)
    {
        string cache = Path.Combine(store, ".pending-" + OriginKey(identity));
        try
        {
            return Directory.Exists(cache)
                ? Directory.EnumerateFiles(cache, "*.sha256").Count(p => File.Exists(p[..^7])) : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }

    private static async Task<string> Digest(string path, CancellationToken ct)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(input, ct));
    }

    private static async Task Fetch(AssetSource source, Entry item, string file, CancellationToken ct)
    {
        bool compressed = item.Size != item.WireSize;
        string wire = file + ".download";
        if (compressed)
        {
            using var archive = File.Open(wire, FileMode.CreateNew, FileAccess.ReadWrite);
            await source.FetchAsync(item.Remote + ".gz", archive, item.WireSize, ct);
            if (archive.Length < 18) throw new InvalidDataException("压缩包不完整。");
            archive.Position = archive.Length - 4;
            using var trailer = new BinaryReader(archive, Encoding.UTF8, leaveOpen: true);
            if (trailer.ReadUInt32() != item.Size) throw new InvalidDataException("压缩包尾部长度不匹配。");
            archive.Position = 0;
            using var gzip = new GZipStream(archive, CompressionMode.Decompress);
            using var output = File.Open(file, FileMode.CreateNew, FileAccess.Write);
            await AssetSource.CopyAsync(gzip, output, item.Size, item.Size, ct);
        }
        else
        {
            using var output = File.Open(file, FileMode.CreateNew, FileAccess.Write);
            await source.FetchAsync(item.Remote, output, item.Size, ct);
        }
        if (compressed) File.Delete(wire);
        if (item.Local.StartsWith("Map/")) _ = new MapReader(file, emptyOnFailure: false);
        else
        {
            var library = new MLibrary(file);
            if (!library.HasReadableSample(out string reason) &&
                !(ClientAssets.AllowsEmptyLibrary(item.Local) && library.IsEmptyLibrary()))
                throw new InvalidDataException($"图库抽检失败 {item.Local}  {reason}");
        }
        File.SetLastWriteTimeUtc(file, DateTime.FromBinary(item.Stamp).ToUniversalTime());
    }

    // A failed transfer must not discard gigabytes of completed files. Only verified,
    // closed files have a digest. The cache has no Data/ or Map/ tree to be selected.
    private static async Task<Installed> CacheFile(AssetSource source, Entry item, string cache,
        Dictionary<string, string> pending, IProgress<string> progress, string label, CancellationToken ct)
    {
        string key = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(item)));
        string cached = Path.Combine(cache, key + Path.GetExtension(item.Local));
        string marker = cached + ".sha256";
        var info = new FileInfo(cached);
        if (info.Exists && info.Length == item.Size && File.Exists(marker) && new FileInfo(marker).Length == 64)
        {
            progress?.Report($"正在核对缓存 {label}");
            string digest = await Digest(cached, ct);
            if (digest == await File.ReadAllTextAsync(marker, ct))
            {
                pending.Add(item.Local, cached);
                return new Installed(item, digest);
            }
        }

        string temp = Path.Combine(cache, Guid.NewGuid().ToString("N") + Path.GetExtension(item.Local));
        try
        {
            progress?.Report($"正在准备 {label}");
            await Fetch(source, item, temp, ct);
            string hash = await Digest(temp, ct);
            await File.WriteAllTextAsync(temp + ".sha256", hash, ct);
            File.Move(temp, cached, overwrite: true);
            File.Move(temp + ".sha256", marker, overwrite: true);
            pending.Add(item.Local, cached);
            return new Installed(item, hash);
        }
        finally
        {
            File.Delete(temp + ".download");
            File.Delete(temp + ".sha256");
            File.Delete(temp);
        }
    }

    private static Receipt Previous(string store, string root, string origin)
    {
        if (root == null || Path.GetDirectoryName(root) != store || !Path.GetFileName(root).StartsWith("pack-")) return null;
        string file = Path.Combine(root, Index);
        if (!File.Exists(file) || new FileInfo(file).Length > (128L << 20)) return null;
        try
        {
            using var input = File.OpenRead(file);
            var receipt = JsonSerializer.Deserialize<Receipt>(input);
            return receipt?.Origin == origin && receipt.Files != null ? receipt : null;
        }
        catch (JsonException) { return null; }
    }

    internal static async Task<string> InstallAsync(string location, string store, string previous,
        IProgress<string> progress, CancellationToken ct)
    {
        using var source = new AssetSource(location);
        var entries = await ReadList(source, ct);
        var origin = OriginKey(source.Identity);
        var old = Previous(store, previous, origin);
        var receipt = new Receipt(origin, new());
        if (old != null)
        {
            int checkedFiles = 0;
            foreach (var item in entries)
            {
                ct.ThrowIfCancellationRequested();
                if (!old.Files.TryGetValue(item.Local, out var installed) || installed?.File != item) continue;
                var file = new FileInfo(Path.Combine(previous, item.Local));
                progress?.Report($"正在核对 {++checkedFiles}/{entries.Count}   {item.Local}");
                if (file.Exists && file.Length == item.Size && await Digest(file.FullName, ct) == installed.Hash)
                    receipt.Files.Add(item.Local, installed);
            }
            if (receipt.Files.Count == entries.Count && old.Files.Count == entries.Count) return previous;
        }

        var pending = new Dictionary<string, string>();
        string cache = Path.Combine(store, ".pending-" + origin);
        Directory.CreateDirectory(cache);
        foreach (var item in entries)
        {
            if (receipt.Files.ContainsKey(item.Local)) continue;
            ct.ThrowIfCancellationRequested();
            string label = $"{receipt.Files.Count + 1}/{entries.Count}   {item.Local}";
            receipt.Files.Add(item.Local, await CacheFile(source, item, cache, pending, progress, label, ct));
        }

        // Materialise in a new directory. Only AssetManager can select the finished pack.
        string stage = Path.Combine(store, "pack-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            progress?.Report($"正在安装 {entries.Count} 个文件…");
            foreach (var item in entries)
            {
                ct.ThrowIfCancellationRequested();
                string target = Path.Combine(stage, item.Local);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (pending.ContainsKey(item.Local)) continue;
                File.Copy(Path.Combine(previous, item.Local), target);
            }
            await using (var output = File.Open(Path.Combine(stage, Index), FileMode.CreateNew, FileAccess.Write))
                await JsonSerializer.SerializeAsync(output, receipt, cancellationToken: ct);
            ct.ThrowIfCancellationRequested();
            foreach (var (local, cached) in pending)
            {
                File.Move(cached, Path.Combine(stage, local));
                File.Delete(cached + ".sha256");
            }
            return stage;
        }
        catch
        {
            Directory.Delete(stage, recursive: true);
            throw;
        }
    }
}
