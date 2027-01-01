// SPDX-License-Identifier: MIT
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Color = Avalonia.Media.Color;
using TextBox = Avalonia.Controls.TextBox;

namespace Client;

internal sealed class DatabaseWindow : Window
{
    private static readonly IBrush Ink = Paint("#0C1E27"), Ivory = Paint("#F4F2E7"),
        Gold = Paint("#F4D49D"), Ice = Paint("#75EAD9"), Muted = Paint("#ADC4CA"),
        Edge = Paint("#2D4D58"), Surface = Paint("#122B35"), Error = Paint("#FFAC94");

    internal DatabaseWindow(string initialFolder, string message, Func<string, Task> accept, bool nextLaunch = false)
    {
        ArgumentNullException.ThrowIfNull(accept);
        Title = L("Crystal · 本机世界", "Crystal · Local world");
        WindowStartupLocation = nextLaunch ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        ShowInTaskbar = !nextLaunch;
        Width = 588;
        Height = 390;
        MinWidth = 360;
        MinHeight = 280;
        Background = Ink;

        var heading = Label(L("本机世界", "Local world"), Ivory, 23);
        heading.FontWeight = FontWeight.SemiBold;
        var note = Label(nextLaunch
            ? L("选择 Crystal.Database 或其中的 Jev 文件夹。新目录将在下次启动本机世界时生效。",
                "Choose Crystal.Database or its Jev subfolder for the next local game. Your current game will keep running.")
            : L("选择 Crystal.Database 文件夹或其中的 Jev 文件夹。",
                "Choose the Crystal.Database folder or its Jev subfolder."), Muted, 14);

        string caption = L("本机数据库目录", "Local database folder");
        var folder = new TextBox
        {
            Name = "DatabaseFolder", Text = initialFolder ?? "", Watermark = "Crystal.Database / Jev",
            Background = Ink, Foreground = Ivory, BorderBrush = Edge, CornerRadius = new CornerRadius(5),
            MinWidth = 0, MinHeight = 38, MaxHeight = 78, TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = false, VerticalContentAlignment = VerticalAlignment.Center
        };
        folder.Resources["TextControlBackgroundFocused"] = Ink;
        folder.Resources["TextControlPlaceholderForegroundFocused"] = Muted;
        folder.Resources["TextControlForegroundFocused"] = Ivory;
        AutomationProperties.SetName(folder, caption);
        var browse = Command("BrowseButton", L("浏览…", "Browse…"));
        browse.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(browse, 1);
        var picker = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8,
            Children = { folder, browse }
        };
        var panel = new Border
        {
            Padding = new Thickness(16, 14), CornerRadius = new CornerRadius(9),
            Background = Surface, BorderBrush = Edge, BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    Label(caption, Ice, 15), picker,
                    Label(L("Jev 目录中应有 Server.MirDB 文件、Maps 和 Envir 文件夹。",
                        "Jev must contain Server.MirDB and the Maps and Envir folders."), Ivory),
                    Label(L("客户端图库请在「资源管理」中另行选择。",
                        "Select client artwork separately in Assets."), Muted)
                }
            }
        };
        var body = new StackPanel { Spacing = 12, Children = { heading, note, panel } };
        var report = Label(message ?? "", Gold);
        var feedback = new ScrollViewer
        {
            Content = report, MaxHeight = 64, Margin = new Thickness(0, 10, 0, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            IsVisible = !string.IsNullOrWhiteSpace(message)
        };
        var cancel = Command("CancelButton", L("取消", "Cancel"));
        cancel.IsCancel = true;
        var confirm = Command("UseDatabase", nextLaunch ? L("保存目录", "Save folder") : L("继续", "Continue"), true);
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0), Spacing = 10, Children = { cancel, confirm }
        };
        Grid.SetRow(feedback, 1);
        Grid.SetRow(footer, 2);
        Content = new Grid
        {
            RowDefinitions = new RowDefinitions("*,Auto,Auto"), Margin = new Thickness(20, 16),
            Children =
            {
                new ScrollViewer { Content = body, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
                feedback, footer
            }
        };

        bool busy = false;
        void ShowReport(string text, IBrush ink)
        {
            report.Text = text;
            report.Foreground = ink;
            feedback.IsVisible = true;
            feedback.ScrollToHome();
        }

        async Task Run(bool submit)
        {
            if (busy) return;
            busy = true;
            folder.IsEnabled = browse.IsEnabled = confirm.IsEnabled = cancel.IsEnabled = false;
            try
            {
                if (submit)
                {
                    ShowReport(nextLaunch ? L("正在保存目录…", "Saving folder…") :
                        L("正在检查本机数据库…", "Checking the local database…"), Ice);
                    await accept(folder.Text ?? "");
                }
                else
                {
                    var selected = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                    {
                        Title = L("选择 Crystal.Database 或 Jev 目录", "Choose Crystal.Database or Jev"),
                        AllowMultiple = false
                    });
                    using var choice = selected.FirstOrDefault();
                    if (choice == null) return;
                    folder.Text = choice.TryGetLocalPath() ?? throw new IOException(
                        L("请选择本机文件夹。", "Choose a local folder."));
                    folder.CaretIndex = folder.Text.Length;
                    feedback.IsVisible = false;
                }
            }
            catch (Exception ex)
            {
                ShowReport(ex.Message, Error);
                return;
            }
            finally
            {
                busy = false;
                folder.IsEnabled = browse.IsEnabled = confirm.IsEnabled = cancel.IsEnabled = true;
            }
            if (submit) Close();
        }

        browse.Click += async (_, _) => await Run(false);
        confirm.Click += async (_, _) => await Run(true);
        cancel.Click += (_, _) => { if (!busy) Close(); };
        Closing += (_, e) => { if (busy) e.Cancel = true; };
        Opened += (_, _) => { folder.Focus(); folder.SelectAll(); };
    }

    private static string L(string zh, string en) => Settings.Language == "English" ? en : zh;
    private static IBrush Paint(string hex) => new SolidColorBrush(Color.Parse(hex));
    private static TextBlock Label(string text, IBrush color, int size = 13) => new()
    {
        Text = text, Foreground = color, FontSize = size, TextWrapping = TextWrapping.Wrap
    };

    private static Button Command(string name, string text, bool primary = false) => new()
    {
        Name = name, Content = text, IsDefault = primary, Foreground = primary ? Ink : Ivory,
        Background = primary ? Gold : Paint("#203E49"), CornerRadius = new CornerRadius(6),
        HorizontalContentAlignment = HorizontalAlignment.Center,
        MinWidth = 86, MinHeight = 38, Padding = new Thickness(16, 8)
    };
}
