// SPDX-License-Identifier: GPL-3.0-only
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Client;

internal static class LauncherTests
{
    internal static void Run(Action<bool,string> check, TempAssets directory, string screenshot)
    {
        AppBuilder.Configure<Client.Program>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
        Settings.Language = "Chinese";
        DisplayTests.Run(check, screenshot);
        DatabaseTests.Run(check, screenshot);
        var cache = Path.Combine(directory.Root, "asset-settings", ".pending-" + Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(AssetSource.CrystalHost))));
        Directory.CreateDirectory(cache);
        File.WriteAllText(Path.Combine(cache, "test.Lib"), "local");
        File.WriteAllText(Path.Combine(cache, "test.Lib.sha256"), "marker");
        File.WriteAllText(Path.Combine(cache, "missing.Lib.sha256"), "orphan");
        check(AssetManager.PendingDefault == 1, "Only cached pairs count toward resume");
        Client.Program.AssetRoot = null;
        string started = null;
        int starts = 0;
        var window = new AssetWindow(folder =>
        {
            started = folder;
            starts++;
            return Task.CompletedTask;
        }, ClientAssets.WorldStatus(null));
        window.Show();
        var controls = window.GetVisualDescendants().OfType<Control>().ToList();
        check(controls.OfType<SelectableTextBlock>().Any(c => c.Text?.Contains("1 个缓存文件") == true),
            "Startup reports resumable local files without starting the update");
        var local = controls.OfType<TextBox>().Single(c=>c.Name=="LibraryFolder");
        var open = controls.OfType<Button>().Single(c=>c.Name=="UseFolder");
        var patch = controls.OfType<Button>().Single(c=>c.Name=="InstallPatch");
        check(open.IsEnabled && patch.IsEnabled && started==null && AssetManager.Saved==null,"Startup does not silently start the server");
        if(!string.IsNullOrEmpty(screenshot))
        {
            using var shot=new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(700,580));
            shot.Render(window);
            shot.Save(screenshot);
        }
        void Click(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(window.IsVisible && !button.IsEffectivelyEnabled && timer.Elapsed.TotalSeconds<10)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(5);
            }
            Dispatcher.UIThread.RunJobs();
        }
        local.Text = Path.Combine(directory.Root,"Data");
        Click(open);
        check(window.IsVisible && open.IsEffectivelyEnabled && starts==0 && AssetManager.Saved==null,
            "Missing artwork leaves launcher open and preferences untouched");
        foreach(string name in new[]{"ChrSel","Title","Prguse","NPC/00"}) directory.Library(name,2,16,16,0);
        Click(open);
        check(starts==1 && started==directory.Root && AssetManager.Saved==started && !window.IsVisible,
            "Only a validated asset path opens the game");

        using var source = new TempAssets();
        source.CreateMap();
        var names = new[] { "Prguse", "Title", "ChrSel", "Map/WemadeMir2/Tiles", "CArmour/00", "NPC/00", "Monster/013" };
        foreach (string name in names) source.Library(name, 2, 16, 16, 0);
        var entries = names.Select(n => $"Data/{n}.Lib").Append("Map/Arena.map").ToArray();
        void Publish(IEnumerable<string> files)
        {
            using var writer = new BinaryWriter(File.Create(Path.Combine(source.Root, "PList.gz")));
            writer.Write(files.Count());
            foreach (string file in files)
            {
                var info = new FileInfo(Path.Combine(source.Root, file));
                new Client.Utils.FileInformation
                {
                    FileName = file,
                    Length = (int)info.Length,
                    Compressed = (int)info.Length,
                    Creation = info.LastWriteTimeUtc
                }.Save(writer);
            }
        }

        window = new AssetWindow(folder =>
        {
            started = folder;
            starts++;
            return Task.CompletedTask;
        }, "Test patch");
        window.Show();
        controls = window.GetVisualDescendants().OfType<Control>().ToList();
        controls.OfType<TextBox>().Single(c => c.Name == "PatchSource").Text = source.Root;
        patch = controls.OfType<Button>().Single(c => c.Name == "InstallPatch");
        Publish(entries.Where(s => !s.StartsWith("Data/Monster/")));
        Click(patch);
        check(window.IsVisible && patch.IsEffectivelyEnabled && starts == 1 && AssetManager.Saved == directory.Root,
            "Missing monster group blocks patch launch and retains prior selection");
        Publish(entries);
        Click(patch);
        check(!window.IsVisible && starts == 2 && started == AssetManager.Saved &&
            started != directory.Root && started != source.Root && entries.All(s => File.Exists(Path.Combine(started, s))),
            "Patch button launches once with all installed libraries and the map");
    }
}
