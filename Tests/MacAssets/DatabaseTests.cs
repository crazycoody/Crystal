// SPDX-License-Identifier: MIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Client;

internal static class DatabaseTests
{
    internal static void Run(Action<bool,string> check, string screenshot)
    {
        using var temp = new TempAssets();
        var profile = Path.Combine(temp.Root, "本机 测试");
        var settings = new WorldDirectory(profile);
        var parent = Path.Combine(temp.Root, "Crystal.Database");
        var path = Path.Combine(parent, "Jev");
        Directory.CreateDirectory(Path.Combine(path, "Maps"));
        Directory.CreateDirectory(Path.Combine(path, "Envir", "NPCs"));
        Directory.CreateDirectory(Path.Combine(path, "Envir", "Drops"));
        File.WriteAllBytes(Path.Combine(path, "Server.MirDB"), new byte[32]);
        foreach (var name in new[] { 0, 1, 2, 3, 4, 11 })
            File.WriteAllBytes(Path.Combine(path, "Maps", name + ".map"), new byte[8]);
        check(WorldDirectory.Discover(Path.Combine(temp.Root, "client", "bin")) == path &&
              WorldDirectory.Require(parent) == path && WorldDirectory.Require(path) == path,
              "Find Jev by walking up, from the repo or directly");
        check(settings.Saved == null && !Directory.Exists(profile), "Read-only lookup before first launch");
        settings.Remember(parent);
        check(new WorldDirectory(profile).Saved == path && new WorldDirectory(profile + "_other").Saved == null,
            "Database choice is scoped to the profile");
        foreach (string missing in new[] { "Server.MirDB", "Maps/0.map", "Maps/11.map" })
        {
            var name = Path.Combine(path, missing);
            File.Move(name, name + ".hold");
            try { settings.Remember(parent); throw new Exception("Partial world accepted"); }
            catch (InvalidDataException ex) { check(ex.Message.Contains(missing), "Missing file identified"); }
            File.Move(name + ".hold", name);
        }
        int calls = 0;
        var finish = new TaskCompletionSource();
        var window = new DatabaseWindow("", "未找到本机数据库。", async folder =>
        {
            calls++;
            var chosen = WorldDirectory.Require(folder);
            await finish.Task;
            settings.Remember(chosen);
        });
        window.Show();
        var controls = window.GetVisualDescendants().OfType<Control>().ToList();
        var input = controls.OfType<TextBox>().Single(c => c.Name == "DatabaseFolder");
        var confirm = controls.OfType<Button>().Single(c => c.Name == "UseDatabase");
        void Click() => confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!string.IsNullOrEmpty(screenshot))
        {
            using var shot = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)window.Width,(int)window.Height));
            shot.Render(window);
            shot.Save(Path.Combine(Path.GetDirectoryName(screenshot), "database-picker.png"));
        }
        input.Text = temp.Root;
        Click();
        window.UpdateLayout();
        check(window.IsVisible && input.Text == temp.Root && confirm.IsEnabled && settings.Saved == path &&
            window.GetVisualDescendants().OfType<TextBlock>().Any(c => c.Text?.Contains("缺少 Server.MirDB") == true),
            "Retry after invalid selection preserves location and identifies the missing file");
        input.Text = parent;
        Click();
        Click();
        window.Close();
        check(window.IsVisible && !input.IsEnabled && !confirm.IsEnabled && calls == 2,
            "Opening the local world blocks duplicate submissions and premature closure");
        finish.SetResult();
        Dispatcher.UIThread.RunJobs();
        check(!window.IsVisible && settings.Saved == path, "After success the game takes over");
        var cancel = new DatabaseWindow(path, null, _ => { calls++; return Task.CompletedTask; }, nextLaunch: true);
        cancel.Show();
        cancel.GetVisualDescendants().OfType<Button>().Single(c => c.Name == "CancelButton")
              .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(!cancel.IsVisible && calls == 2, "Cancelling keeps the current world");
    }
}
