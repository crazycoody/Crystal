// SPDX-License-Identifier: MIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using UI = Avalonia.Controls;
using Color = Avalonia.Media.Color;

namespace Client;

// Opened from the roster or directly via --manage-assets. A live game keeps its
// existing texture and map caches until the next launch.
internal sealed class AssetWindow : Window
{
    private static readonly IBrush Gold = Brush("#F4D49D"), Muted = Brush("#A7BDC3"),
        Ink = Brush("#0C1E27"), Ice = Brush("#75EAD9"), Ivory = Brush("#F4F2E7");
    private readonly UI.TextBox local = new() { Name = "LibraryFolder" };
    private readonly UI.TextBox source = new() { Name = "PatchSource" };
    private readonly StackPanel choices = new() { Spacing = 12 };
    private readonly TextBlock saved = Label("", Muted);
    private readonly SelectableTextBlock report = new() { TextWrapping = TextWrapping.Wrap, FontSize = 14 };
    private readonly ScrollViewer results = new();
    private readonly ProgressBar busy = new() { Height = 3, Foreground = Ice, IsVisible = false };
    private readonly Button cancel, done, forget;
    private CancellationTokenSource update;
    private bool closePending;

    private static string L(string zh, string en) => Settings.Language == "Chinese" ? zh : en;
    private static IBrush Brush(string color) => new SolidColorBrush(Color.Parse(color));

    private readonly Func<string, Task> startGame;

    internal AssetWindow(Func<string, Task> startGame = null, string missing = null)
    {
        this.startGame = startGame;
        Title = L("Crystal · 资源管理", "Crystal · Assets");
        Width = 700;
        Height = 580;
        MinWidth = 575;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Ink;
        var current = AssetManager.Current;
        var remembered = AssetManager.Saved;
        local.Text = current ?? remembered ?? "";
        local.Watermark = L("客户端安装目录或 Data 文件夹", "Client folder or its Data subfolder");
        source.Watermark = L("补丁文件夹、Mir2Test.ini 或 HTTPS 地址", "Patch folder, Mir2Test.ini or HTTPS URL");

        var inspect = Command(L("检查图库", "Inspect"), () => RunLocal(AssetManager.Inspect));
        var remember = startGame == null
            ? Command(L("记住目录", "Use folder"), () => RunLocal(AssetManager.Remember, true), true)
            : Command(L("载入图库并启动", "Load and play"), () => RunLocal(AssetManager.RememberWorld, true), true);
        forget = Command(L("恢复自动查找", "Auto-detect"), () => RunLocal(_ =>
        {
            AssetManager.Forget();
            return null;
        }, true));
        source.Text = AssetSource.CrystalHost;
        var preview = Command(L("检查清单", "Check list"), () => Install(preview: true));
        var apply = Command(startGame == null ? L("开始更新", "Update") : L("更新并启动", "Update and play"),
            () => Install(preview: false), true);
        apply.Name = "InstallPatch";
        remember.Name = "UseFolder";
        var config = Command(L("选择启动器配置…", "Choose launcher .ini…"), ChooseLauncher);
        done = Command(L("关闭", "Close"), () => { Close(); return Task.CompletedTask; });
        cancel = Command(L("取消更新", "Cancel update"), () => { Cancel(); return Task.CompletedTask; });
        cancel.IsVisible = false;
        RefreshPreference(remembered);

        choices.Children.Add(Card(
            Label(L("本地资源", "Local assets"), Gold, 17),
            FolderRow(local),
            Row(remember, inspect, forget)));
        choices.Children.Add(Card(
            Label(L("更新图库与地图", "Update libraries and maps"), Gold, 17),
            Label(L("检查清单只读取文件列表。请使用已授权的补丁源。选择 .ini 不会导入密码。",
                "Check list reads metadata only. Use an authorized source. Passwords are never imported."), Muted),
            FolderRow(source),
            Row(preview, apply, config)));

        if (startGame == null && Program.Local && Program.Worlds != null)
        {
            var world = Command(L("选择本机数据库…", "Change database…"), async () =>
            {
                var dialog = new DatabaseWindow(Program.Worlds.Saved ?? Program.Database,
                    L("切换数据库前请确认它与现有角色存档匹配。", "Choose a database compatible with your saved characters."),
                    folder =>
                    {
                        Program.Worlds.Remember(folder);
                        ShowReport(L("已保存本机数据库目录。下次启动时生效。", "Database folder saved for your next launch."), Ice);
                        return Task.CompletedTask;
                    }, nextLaunch: true);
                await dialog.ShowDialog(this);
            });
            world.Name = "ChangeDatabase";
            choices.Children.Add(Row(world));
        }

        var heading = Label(startGame == null ? L("资源管理", "Game assets") :
            L("启动 Crystal", "Start Crystal"), Ivory, 23);
        heading.VerticalAlignment = VerticalAlignment.Center;
        heading.Margin = new Thickness(0, 0, 24, 0);
        var locations = new StackPanel { Spacing = 3 };
        locations.Children.Add(Label(L("当前使用  ", "Active  ") + (current ?? L("未指定外部资源", "No external folder")), Muted));
        locations.Children.Add(saved);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(locations, 1);
        header.Children.Add(heading);
        header.Children.Add(locations);
        var body = new StackPanel { Spacing = 14, Children = { header, choices } };
        var footer = Row(cancel, done);
        footer.Margin = new Thickness(12, 8, 0, 0);
        footer.VerticalAlignment = VerticalAlignment.Top;

        // Paths may wrap over several lines. Keep progress and cancellation in view.
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto,Auto"), Margin = new Thickness(24, 16) };
        results.Content = report;
        results.MinHeight = 42;
        results.MaxHeight = 115;
        results.Margin = new Thickness(0, 10, 0, 0);
        busy.Margin = new Thickness(0, 6, 0, 0);
        var status = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(footer, 1);
        status.Children.Add(results);
        status.Children.Add(footer);
        Grid.SetRow(busy, 1);
        Grid.SetRow(status, 2);
        layout.Children.Add(new ScrollViewer { Content = body });
        layout.Children.Add(busy);
        layout.Children.Add(status);
        Content = layout;
        int pending = AssetManager.PendingDefault;
        if (startGame != null && pending > 0)
            ShowReport(L($"检测到 {pending:N0} 个缓存文件。点击「更新并启动」核对并续传。",
                $"Found {pending:N0} cached files. Select Update and play to verify and resume."), Ice);
        else if (startGame != null)
            ShowReport(missing + "\n" + L("请选择现有客户端或已授权的补丁目录。图库就绪后启动游戏。",
                "Select a client or authorized patch folder to play."), Gold);
        else ShowReport(L("更改在下次启动时生效。命令行和环境变量指定的路径优先。",
            "Changes take effect on restart. Command-line options and environment variables take priority."), Muted);

        Closing += (_, e) =>
        {
            if (choices.IsEnabled) return;
            e.Cancel = true;
            closePending = true;
            Cancel();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key != Avalonia.Input.Key.Escape) return;
            if (update != null) Cancel();
            else if (choices.IsEnabled) Close();
            e.Handled = true;
        };
    }

    private static TextBlock Label(string text, IBrush color, double size = 13) => new()
    {
        Text = text, FontSize = size, Foreground = color, TextWrapping = TextWrapping.Wrap
    };

    private static StackPanel Row(params UI.Control[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var button in buttons) row.Children.Add(button);
        return row;
    }

    private static Border Card(params UI.Control[] children)
    {
        var stack = new StackPanel { Spacing = 10 };
        foreach (var child in children) stack.Children.Add(child);
        return new Border
        {
            Child = stack, Background = Brush("#112832"), CornerRadius = new CornerRadius(7),
            Padding = new Thickness(16, 12), BorderBrush = Brush("#294550"), BorderThickness = new Thickness(1)
        };
    }

    private Button Command(string title, Func<Task> click, bool primary = false)
    {
        var button = new Button
        {
            Content = title, Foreground = primary ? Ink : Ivory,
            Background = primary ? Gold : Brush("#203E49"), MinWidth = 80,
            Padding = new Thickness(14, 8), HorizontalContentAlignment = HorizontalAlignment.Center
        };
        button.Click += async (_, _) =>
        {
            try { await click(); }
            catch (Exception ex) { ShowReport(ex.Message, Brush("#FFA68E")); }
        };
        return button;
    }

    private async Task ChooseLauncher()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = L("选择 Mir2Test.ini 或其他启动器配置", "Choose Mir2Test.ini or another launcher configuration"),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Crystal · INI") { Patterns = ["*.ini", "*.INI"] }]
        });
        using var chosen = files.FirstOrDefault();
        if (chosen == null) return;
        var file = chosen.TryGetLocalPath() ?? throw new IOException(L("请选择本机文件。", "Select a local file."));
        source.Text = file;
        // Only preview the configuration. Fetching the manifest requires an explicit click.
        using var preview = new AssetSource(file);
        ShowReport(L("请确认地址后点击「检查清单」或「开始更新」。", "Confirm the address before checking or updating.") +
            $"\n{preview.Identity.TrimEnd('/')}/{preview.Manifest}", Ice);
    }

    private Grid FolderRow(UI.TextBox target)
    {
        var browse = Command(L("浏览…", "Browse…"), async () =>
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = target.Watermark, AllowMultiple = false
            });
            using var chosen = folders.FirstOrDefault();
            if (chosen != null)
                target.Text = chosen.TryGetLocalPath() ?? throw new IOException(L("请选择本机目录。", "Select a local folder."));
        });
        browse.Margin = new Thickness(8, 0, 0, 0);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(browse, 1);
        grid.Children.Add(target);
        grid.Children.Add(browse);
        return grid;
    }

    private void RefreshPreference(string path)
    {
        saved.Text = L("默认目录  ", "Default  ") + (path ?? L("自动查找", "Auto-detect"));
        forget.IsEnabled = path != null;
    }

    private void ShowReport(string message, IBrush color)
    {
        report.Foreground = color;
        report.Text = message;
        results.ScrollToHome();
    }

    private void Cancel()
    {
        if (update == null || update.IsCancellationRequested) return;
        update.Cancel();
        cancel.IsEnabled = false;
        ShowReport(L("正在取消更新…", "Cancelling update…"), Muted);
    }

    private Task RunLocal(Func<string, string> operation, bool remember = false)
    {
        string path = local.Text?.Trim() ?? "";
        return Run(() => Task.Run(() => operation(path)), remember);
    }

    private Task Install(bool preview)
    {
        string location = source.Text?.Trim() ?? "";
        if (location.Length == 0)
            throw new ArgumentException(L("请选择本地补丁目录、启动器配置或输入 HTTPS 地址。",
                "Choose a patch folder or launcher file, or enter an HTTPS URL."));
        var stop = new CancellationTokenSource();
        var progress = new Progress<string>(text =>
        {
            if (update == stop && !stop.IsCancellationRequested) ShowReport(text, Ice);
        });
        update = stop;
        if (preview) return Run(() => AssetPatch.PreviewAsync(location, stop.Token), false);
        return Run(() => AssetManager.UpdateAsync(location, progress, stop.Token, requireWorld: startGame != null), true);
    }

    private async Task Run(Func<Task<string>> operation, bool remember)
    {
        choices.IsEnabled = done.IsEnabled = false;
        busy.IsVisible = busy.IsIndeterminate = true;
        cancel.IsVisible = cancel.IsEnabled = update != null;
        ShowReport(update == null ? L("正在检查…", "Checking…") : L("正在读取补丁清单…", "Reading patch manifest…"), Muted);
        try
        {
            string result = await operation();
            if (remember)
            {
                local.Text = result ?? "";
                RefreshPreference(result);
                if (startGame != null && result != null && !closePending)
                {
                    cancel.IsVisible = false;
                    ShowReport(L("正在启动游戏…", "Starting game…"), Ice);
                    await startGame(result);
                    closePending = true;
                    return;
                }
                ShowReport(startGame != null ? L("已清除默认目录。", "Saved folder cleared.") :
                    L("已保存。下次启动时生效。", "Saved. Changes apply on next launch."), Ice);
            }
            else ShowReport(result, Ivory);
        }
        catch (OperationCanceledException) when (update?.IsCancellationRequested == true)
        {
            ShowReport(L("更新已取消。", "Update cancelled."), Muted);
        }
        finally
        {
            update?.Dispose();
            update = null;
            busy.IsVisible = busy.IsIndeterminate = cancel.IsVisible = false;
            choices.IsEnabled = done.IsEnabled = true;
            if (closePending) Close();
        }
    }
}
