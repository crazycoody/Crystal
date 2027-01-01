// SPDX-License-Identifier: MIT
#if PORTABLE
using System.IO.Compression;
using Client.MirObjects;

namespace Client.MirGraphics;

public sealed partial class MLibrary
{
    // Hundreds of libraries may coexist. Read the index once and open files only
    // on cache misses instead of retaining a file descriptor for every library.
    public bool HasImages { get { Initialize(); return _hasImages; } }
    private readonly object _indexLock = new();
    private volatile bool _initialized;
    private bool _hasImages;

    internal bool HasReadableSample() => HasReadableSample(out _);
    internal bool HasReadableSample(out string reason) => Inspect(requireEmpty: false, out reason);
    internal bool IsEmptyLibrary() => Inspect(requireEmpty: true, out _);

    // Read the original index: the renderer may already have suppressed a damaged
    // entry in its cache. A zero offset and an editor-written blank are distinct.
    private bool Inspect(bool requireEmpty, out string reason)
    {
        reason = "文件不存在";
        if (!File.Exists(_fileName)) return false;
        int index = -1;
        try
        {
            using var file = File.OpenRead(_fileName);
            using var reader = new BinaryReader(file);
            var offsets = ReadIndex(reader, strict: true, out int version, out int frames);
            Span<byte> header = stackalloc byte[17];
            reason = $"v{version} 共 {offsets.Length} 帧，未找到可读取的图片";
            foreach (int offset in offsets)
            {
                index++;
                // A wholly empty library must consist of consecutive, explicit
                // 17-byte blank records. Sparse holes alone are insufficient.
                if (requireEmpty && offset != file.Position) return false;
                if (offset == 0) continue;
                if (offset != file.Position) file.Position = offset;
                file.ReadExactly(header);
                // LibraryEditor serializes X/Y and shadow offsets even when the
                // image is null. Skip a zero-sized, zero-length record only if
                // it has no secondary plane. Keep its slot in the animation.
                if (header[..4].IndexOfAnyExcept((byte)0) < 0 &&
                    header[12..].IndexOfAnyExcept((byte)0) < 0) continue;
                if (requireEmpty) return false;

                // Only a blank may be skipped. A malformed first sprite is an
                // error even if another valid sprite follows it.
                file.Position = offset;
                var image = new MImage(reader);
                file.Position = offset + 17L;
                image.CheckPlanes(reader);
                reason = null;
                return true;
            }
            if (!requireEmpty || offsets.Length == 0) return false;
            if (version == 3 && (frames != file.Position || reader.ReadInt32() != 0)) return false;
            return file.Position == file.Length;
        }
        catch (Exception ex) when (AssetError(ex))
        {
            reason = (index < 0 ? "库头或索引" : $"帧索引 {index}") + "  " + ex.Message;
            return false;
        }
    }

    public MLibrary(string filename)
    {
        filename = filename.Replace('\\', Path.DirectorySeparatorChar);
        _fileName = Path.GetExtension(filename).Equals(Extention, StringComparison.OrdinalIgnoreCase)
            ? filename : Path.ChangeExtension(filename, Extention);
        _fileName = Program.AssetPath(_fileName);
        if (!File.Exists(_fileName))
        {
            foreach (string extension in new[] { ".lib", ".LIB" })
            {
                string alternate = Path.ChangeExtension(_fileName, extension);
                if (!File.Exists(alternate)) continue;
                _fileName = alternate;
                break;
            }
        }
    }

    public FrameSet Frames
    {
        get
        {
            Initialize();
            return _frames;
        }
    }

    private static bool AssetError(Exception ex) =>
        ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException;

    private static int[] ReadIndex(BinaryReader reader, bool strict, out int version, out int frames)
    {
        var stream = reader.BaseStream;
        version = reader.ReadInt32();
        int count = reader.ReadInt32();
        if (version is < 2 or > LibVersion || count is < 0 or > 1_000_000)
            throw new InvalidDataException("Unsupported Crystal library header.");
        frames = version >= 3 ? reader.ReadInt32() : 0;
        long start = stream.Position + 4L * count;
        if (start > stream.Length) throw new InvalidDataException("Truncated Crystal image index.");
        var offsets = new int[count];
        for (int i = 0; i < count; i++)
        {
            int offset = reader.ReadInt32();
            if (offset == 0) continue;
            if (offset < start || offset > stream.Length - 17)
            {
                if (strict) throw new InvalidDataException("Invalid Crystal image offset.");
                continue;
            }
            offsets[i] = offset;
        }
        return offsets;
    }

    public void Initialize()
    {
        if (_initialized) return;
        lock (_indexLock)
        {
            if (_initialized) return;
            try
            {
                if (!File.Exists(_fileName)) return;
                using var stream = File.OpenRead(_fileName);
                using var reader = new BinaryReader(stream);
                _indexList = ReadIndex(reader, strict: false, out _, out int frames);
                _images = new MImage[_indexList.Length];
                _hasImages = Array.Exists(_indexList, offset => offset != 0);
                if (frames < stream.Position || frames > stream.Length - 4) return;
                stream.Position = frames;
                int actions = reader.ReadInt32();
                if (actions == 0) return;
                if (actions is < 0 or > 256 || stream.Length - stream.Position < actions * 35L)
                    throw new InvalidDataException("Invalid animation table.");

                var frameSet = new FrameSet();
                for (int i = 0; i < actions; i++)
                    frameSet.Add((MirAction)reader.ReadByte(), new Frame(reader));
                _frames = frameSet;
            }
            catch (Exception ex) when (AssetError(ex))
            {
                Console.Error.WriteLine($"Cannot load {_fileName}: {ex.Message}");
            }
            finally
            {
                _initialized = true;
            }
        }
    }

    private MImage ImageAt(int index, bool upload)
    {
        Initialize();
        if (_images == null || (uint)index >= _images.Length || _indexList[index] == 0) return null;
        var image = _images[index];
        if (image != null && (!upload || image.TextureValid))
        {
            if (upload) DXManager.TextureList.Touch(image);
            return image;
        }
        try
        {
            using var stream = File.OpenRead(_fileName);
            using var reader = new BinaryReader(stream);
            if (image == null)
            {
                stream.Position = _indexList[index];
                image = new MImage(reader);
                if (image.Width <= 0 || image.Height <= 0)
                {
                    _indexList[index] = 0;
                    return null;
                }
                _images[index] = image;
            }
            if (upload)
            {
                stream.Position = _indexList[index] + 17L;
                image.CreateTexture(reader);
            }
            return image;
        }
        catch (Exception ex) when (AssetError(ex))
        {
            // Skip a missing or damaged frame without retrying on every draw.
            _indexList[index] = 0;
            Console.Error.WriteLine($"Cannot load {_fileName} image {index}: {ex.Message}");
            return null;
        }
    }

    // Inspect resident frames without opening a file, decoding, or changing cache order.
    internal string DrawnSample(int start = 0, int count = int.MaxValue)
    {
        if (_images == null || (uint)start >= _images.Length || count <= 0) return null;
        int index = Array.FindIndex(_images, start, Math.Min(count, _images.Length - start),
            frame => frame?.Image is { DrawnInVerification: true, Disposed: false });
        if (index < 0) return null;
        string path = Path.GetRelativePath(Program.AssetRoot, _fileName).Replace('\\', '/');
        return $"{path}#{index}";
    }

    // On the render thread, validate the actual frame (including decompression).
    // Draw reuses the same texture. A failed decode is remembered by ImageAt.
    internal bool CanDraw(int index) => CheckImage(index);

    // Only DrawTinted uses the second plane. Its coordinates are relative to
    // the actor anchor, independent of the base image's dimensions and origin.
    internal bool MaskHit(int index, Point fromAnchor)
    {
        if (ImageAt(index, false) is not { HasMask: true } image) return false;
        int x = fromAnchor.X - image.MaskX, y = fromAnchor.Y - image.MaskY;
        const int radius = 2; // Same tolerance as VisiblePixel(..., false).
        if (x < -radius || y < -radius || x >= image.MaskWidth + radius || y >= image.MaskHeight + radius)
            return false;
        if (!CheckImage(index)) return false;
        var mask = image.MaskImage.Bitmap;
        for (int j = Math.Max(0, y - radius); j <= Math.Min(mask.Height - 1, y + radius); j++)
            for (int i = Math.Max(0, x - radius); i <= Math.Min(mask.Width - 1, x + radius); i++)
                if (mask.GetPixel(i, j).Alpha != 0) return true;
        return false;
    }

    private bool CheckImage(int index) => ImageAt(index, true) != null;
    public Point GetOffSet(int index) =>
        ImageAt(index, false) is { } image ? new Point(image.X, image.Y) : Point.Empty;
    public Size GetSize(int index) =>
        ImageAt(index, false) is { } image ? new Size(image.Width, image.Height) : Size.Empty;
    public Size GetTrueSize(int index)
    {
        // The bounds remain valid after DisposeTexture. A layout query must not
        // repopulate the texture cache just to return an already measured size.
        Initialize();
        if (_images != null && (uint)index < _images.Length && _indexList[index] != 0 &&
            _images[index] is { TrueSize.IsEmpty: false } cached) return cached.TrueSize;
        return ImageAt(index, true)?.GetTrueSize() ?? Size.Empty;
    }
}

public sealed partial class MImage
{
    private static Texture ReadPlane(BinaryReader reader, int width, int height, int count)
    {
        if (width <= 0 || height <= 0 || count is <= 0 or > 128 * 1024 * 1024 ||
            count > reader.BaseStream.Length - reader.BaseStream.Position)
        {
            long remaining = reader.BaseStream.Length - reader.BaseStream.Position;
            throw new InvalidDataException(Settings.Language == "Chinese"
                ? $"无效图层 {width}×{height}，数据 {count} 字节，文件剩余 {remaining} 字节。"
                : $"Invalid Crystal image plane {width}x{height}, {count} bytes, {remaining} remaining.");
        }
        using var compressed = new MemoryStream(reader.ReadBytes(count), writable: false);
        using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
        var texture = new Texture(width, height);
        try
        {
            texture.Upload(gzip);
            return texture;
        }
        catch
        {
            texture.Dispose();
            throw;
        }
    }

    // Decode on the inspection thread without adding a sample to the live game's texture list.
    internal void CheckPlanes(BinaryReader reader)
    {
        using var color = ReadPlane(reader, Width, Height, Length);
        if (!HasMask) return;
        reader.BaseStream.Position += 12;
        using var mask = ReadPlane(reader, MaskWidth, MaskHeight, MaskLength);
    }

    public unsafe void CreateTexture(BinaryReader reader)
    {
        Image = ReadPlane(reader, Width, Height, Length);
        try
        {
            if (HasMask)
            {
                reader.BaseStream.Position += 12;
                MaskImage = ReadPlane(reader, MaskWidth, MaskHeight, MaskLength);
            }
        }
        catch
        {
            Image.Dispose();
            Image = null;
            throw;
        }
        Data = (byte*)Image.Bitmap.GetPixels();
        TextureValid = true;
        CleanTime = CMain.Time + Settings.CleanDelay;
        DXManager.TextureList.Add(this);
    }
}
#endif
