// SPDX-License-Identifier: MIT
using Client.MirGraphics;

namespace Client;

// Preferences are separate from the game configuration and the original data directory.
// A running game holds on to its original library paths until the next launch.
internal static class AssetManager
{
    private static string store = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "Crystal", "AssetStore");
    internal static int PendingDefault => AssetPatch.PendingCount(store, AssetSource.CrystalHost);
    internal static string Current => Program.AssetRoot;
    private static string Preference => Path.Combine(store, "location.txt");

    internal static string Saved
    {
        get
        {
            try
            {
                if (!File.Exists(Preference)) return null;
                string root = File.ReadAllText(Preference);
                return Path.IsPathFullyQualified(root) ? root : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"Cannot read asset preference: {ex.Message}");
                return null;
            }
        }
    }

    internal static void SetStore(string path) => store = Path.GetFullPath(path);

    internal static string Inspect(string directory)
    {
        var pack = new ClientAssets(directory);
        using var report = new StringWriter();
        pack.Check(report, out int total, out int invalid, out int missing);
        if (Settings.Language != "Chinese")
            return $"Libraries: {total}   Invalid samples: {invalid}   Missing core files: {missing}\n" +
                string.Join('\n', report.ToString().Split('\n').Skip(1).Take(24));
        return $"找到 {total} 个图库，抽检异常 {invalid} 个，缺少常用库 {missing} 个。\n" +
            string.Join('\n', report.ToString().Split('\n')
                .Where(s => s.StartsWith("MISSING ") || s.StartsWith("EMPTY ") || s.StartsWith("INVALID_SAMPLE ") || s.StartsWith("READ_ERROR "))
                .Take(24).Select(s => s.Replace("MISSING ", "缺少  ").Replace("EMPTY ", "可选空图库  ").Replace("INVALID_SAMPLE ", "异常  ").Replace("READ_ERROR ", "读取失败  ")));
    }

    internal static string RememberWorld(string directory)
    {
        var pack = new ClientAssets(directory);
        if (ClientAssets.WorldStatus(pack) is string message) throw new InvalidDataException(message);
        Save(pack.Root);
        return pack.Root;
    }

    internal static string Remember(string directory)
    {
        var pack = new ClientAssets(directory);
        string data = pack.Resolve("Data");
        if (!Directory.Exists(data) || !Directory.EnumerateFiles(data, "*.Lib", ClientAssets.ScanOptions)
            .Any(file => new MLibrary(file).HasReadableSample()))
            throw new InvalidDataException("没有找到可用的 .Lib 图库，请选择客户端目录或其中的 Data 文件夹。");
        Save(pack.Root);
        return pack.Root;
    }

    internal static void Forget() => File.Delete(Preference);

    private static void Save(string root)
    {
        Directory.CreateDirectory(store);
        string temp = Path.Combine(store, Path.GetRandomFileName());
        try
        {
            File.WriteAllText(temp, root);
            File.Move(temp, Preference, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    internal static Task<string> UpdateAsync(string source, IProgress<string> progress, CancellationToken token, bool requireWorld = false) =>
        Task.Run(async () =>
        {
            Directory.CreateDirectory(store);
            using var gate = File.Open(Path.Combine(store, "update.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
            var result = await AssetPatch.InstallAsync(source, store, Saved, progress, token);
            token.ThrowIfCancellationRequested();
            if (requireWorld) return RememberWorld(result);
            Save(result);
            return result;
        }, token);

    private sealed class ConsoleProgress : IProgress<string>
    {
        public void Report(string text) => Console.Error.WriteLine(text);
    }

    internal static int UpdateFromConsole(string source, bool preview = false, bool listFiles = false)
    {
        using var stop = new CancellationTokenSource();
        void Cancel(object sender, ConsoleCancelEventArgs args) { args.Cancel = true; stop.Cancel(); }
        Console.CancelKeyPress += Cancel;
        try
        {
            if (preview)
            {
                Console.WriteLine(AssetPatch.PreviewAsync(source, stop.Token, listFiles).GetAwaiter().GetResult());
                return 0;
            }
            string path = UpdateAsync(source, new ConsoleProgress(), stop.Token).GetAwaiter().GetResult();
            Console.WriteLine($"ASSET_READY {path}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine((preview ? "PATCH_CHECK_FAILED " : "ASSET_UPDATE_FAILED ") + ex.Message);
            return 2;
        }
        finally { Console.CancelKeyPress -= Cancel; }
    }
}
