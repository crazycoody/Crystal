// SPDX-License-Identifier: MIT
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Color = Avalonia.Media.Color;
using Control = Avalonia.Controls.Control;

namespace Client;

internal sealed class DisplayWindow : Window
{
    private static readonly (int Width, int Height)[] Modes =
        [(1024, 768), (1280, 800), (1366, 768), (1920, 1080)];
    private static readonly int[] Rates = [30, 60, 90, 100, 120];

    private static readonly IBrush Ink = Paint("#0C1E27"), Ivory = Paint("#F4F2E7"),
        Gold = Paint("#F4D49D"), Ice = Paint("#75EAD9"), Muted = Paint("#ADC4CA"),
        Edge = Paint("#2D4D58"), Surface = Paint("#122B35");

    // The live resolution is negotiated on entry. Never change a running map's dimensions here.
    private readonly record struct Options(int Width, int Fps, bool Fullscreen, bool Effects,
        bool Enhanced, bool Levels, bool Damage, bool Highlight)
    {
        internal static Options Read() => new(Settings.PreferredResolution, Settings.MaxFPS, Settings.FullScreen,
            Settings.Effect, Settings.EnhancedEffects, Settings.LevelEffect, Settings.DisplayDamage, Settings.HighlightTarget);

        internal void Write()
        {
            Settings.PreferredResolution = Width;
            Settings.MaxFPS = Fps;
            Settings.FullScreen = Fullscreen;
            Settings.Effect = Effects;
            Settings.EnhancedEffects = Enhanced;
            Settings.LevelEffect = Levels;
            Settings.DisplayDamage = Damage;
            Settings.HighlightTarget = Highlight;
        }
    }

    internal DisplayWindow(Action apply, int? serverLimit = null)
    {
        ArgumentNullException.ThrowIfNull(apply);
        Title = L("Crystal · 画面设置", "Crystal · Display settings");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 532;
        Height = 518;
        MinWidth = 370;
        MinHeight = 300;
        Background = Ink;
        ShowInTaskbar = false;

        var current = Options.Read();
        var labels = Modes.Select(mode => $"{mode.Width} × {mode.Height}").ToArray();
        var resolution = Choice("ResolutionChoice", labels,
            Math.Max(0, Array.FindIndex(Modes, mode => mode.Width == current.Width)));
        var fps = Choice("FpsChoice", Rates.Select(rate => $"{rate} FPS").ToArray(),
            Array.IndexOf(Rates, Rates.Contains(current.Fps) ? current.Fps : 100));
        var fullscreen = Toggle("FullscreenToggle", L("全屏显示", "Full screen"), current.Fullscreen);
        var effects = Toggle("EffectsToggle", L("技能特效", "Skill effects"), current.Effects);
        var enhanced = Toggle("EnhancedToggle", L("增强光效", "Extra effects"), current.Enhanced);
        var effectNote = Label("", Muted);
        void RefreshEffects()
        {
            enhanced.IsEnabled = effects.IsChecked == true;
            effectNote.Text = !enhanced.IsEnabled
                ? L("开启技能特效后，可选择是否叠加光效。", "Turn on skill effects to choose extra effects.")
                : enhanced.IsChecked == true
                    ? L("在原版动画上叠加刀光、粒子等光效。", "Add blade trails and particles to the original animations.")
                    : L("保留原版技能动画，关闭附加光效。", "Use the original skill animations without extra effects.");
        }
        effects.IsCheckedChanged += (_, _) => RefreshEffects();
        enhanced.IsCheckedChanged += (_, _) => RefreshEffects();
        RefreshEffects();
        var level = Toggle("LevelToggle", L("等级光效", "Level auras"), current.Levels);
        var damage = Toggle("DamageToggle", L("伤害数字", "Damage numbers"), current.Damage);
        var highlight = Toggle("HighlightToggle", L("高亮目标", "Target highlight"), current.Highlight);

        var notice = Label("", Muted);
        void RefreshNotice()
        {
            notice.Foreground = Muted;
            if (serverLimit is not > 0)
            {
                notice.Text = L("分辨率在下次进入世界时生效，以服务器上限为准。",
                    "Resolution takes effect on your next entry, subject to the server limit.");
                return;
            }
            int limit = serverLimit.Value;
            int index = Array.FindIndex(Modes, mode => mode.Width == limit);
            string maximum = index >= 0 ? labels[index] : $"{limit} px";
            if (resolution.SelectedIndex >= 0 && Modes[resolution.SelectedIndex].Width > limit)
            {
                notice.Foreground = Gold;
                notice.Text = L($"将保留所选分辨率。下次进入本服时，最高可用 {maximum}。",
                    $"Your preference will be saved. This server allows up to {maximum} on your next entry.");
            }
            else notice.Text = L($"分辨率下次进入世界时生效。本服上限为 {maximum}。",
                $"Resolution applies on your next entry. This server allows up to {maximum}.");
        }
        resolution.SelectionChanged += (_, _) => RefreshNotice();
        RefreshNotice();

        var heading = Label(L("画面设置", "Display settings"), Ivory, 23);
        heading.FontWeight = FontWeight.SemiBold;
        var screen = Panel(
            Columns(Field(L("游戏分辨率", "Game resolution"), resolution),
                    Field(L("帧率上限", "Frame rate limit"), fps)),
            notice, Columns(fullscreen, level));
        var combat = Panel(Label(L("战斗显示", "Combat visuals"), Ice, 15),
            Columns(effects, enhanced), effectNote, Columns(damage, highlight));
        var body = new StackPanel
        {
            Spacing = 12,
            Children = { heading, screen, combat,
                Label(L("除分辨率外，其他设置保存后立即生效。",
                    "All other settings take effect as soon as you save."), Muted) }
        };

        var save = Command("ApplyButton", L("保存设置", "Save changes"), true);
        var cancel = Command("CancelButton", L("取消", "Cancel"), false);
        var error = Label("", Paint("#FFAC94"));
        var feedback = new ScrollViewer { Content = error, MaxHeight = 62, IsVisible = false };
        cancel.Click += (_, _) => Close();
        save.Click += (_, _) =>
        {
            if (resolution.SelectedIndex < 0 || fps.SelectedIndex < 0) return;
            var previous = Options.Read();
            var next = new Options(Modes[resolution.SelectedIndex].Width, Rates[fps.SelectedIndex],
                fullscreen.IsChecked == true, effects.IsChecked == true, enhanced.IsChecked == true, level.IsChecked == true,
                damage.IsChecked == true, highlight.IsChecked == true);
            next.Write();
            try { apply(); }
            catch (Exception ex)
            {
                previous.Write();
                error.Text = L("保存失败。", "Unable to save. ") + ex.Message;
                feedback.IsVisible = true;
                feedback.ScrollToHome();
                return;
            }
            Close();
        };

        // Keep actions and validation visible while a small window scrolls the settings.
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0), Spacing = 10, Children = { cancel, save }
        };
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto,Auto"), Margin = new Thickness(20, 16) };
        Grid.SetRow(feedback, 1);
        Grid.SetRow(footer, 2);
        layout.Children.Add(new ScrollViewer { Content = body, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        layout.Children.Add(feedback);
        layout.Children.Add(footer);
        Content = layout;
        Opened += (_, _) => resolution.Focus();
    }

    private static string L(string zh, string en) => Settings.Language == "Chinese" ? zh : en;
    private static IBrush Paint(string hex) => new SolidColorBrush(Color.Parse(hex));
    private static TextBlock Label(string text, IBrush ink, int size = 13) => new()
    {
        Text = text, Foreground = ink, FontSize = size, TextWrapping = TextWrapping.Wrap
    };

    private static ComboBox Choice(string name, string[] labels, int index) => new()
    {
        Name = name, ItemsSource = labels, SelectedIndex = index, HorizontalAlignment = HorizontalAlignment.Stretch,
        Background = Ink, Foreground = Ivory, BorderBrush = Edge, CornerRadius = new CornerRadius(5), MinHeight = 36
    };

    private static StackPanel Field(string text, ComboBox choice)
    {
        AutomationProperties.SetName(choice, text);
        return new StackPanel { Spacing = 7, Children = { Label(text, Ice, 15), choice } };
    }

    private static CheckBox Toggle(string name, string text, bool value) => new()
    {
        Name = name, Content = text, IsChecked = value, Foreground = Ivory, FontSize = 14
    };

    private static Button Command(string name, string text, bool primary) => new()
    {
        Name = name, Content = text, IsDefault = primary, IsCancel = !primary,
        Foreground = primary ? Ink : Ivory, Background = primary ? Gold : Paint("#203E49"),
        HorizontalContentAlignment = HorizontalAlignment.Center, MinWidth = 86,
        Padding = new Thickness(16, 8), CornerRadius = new CornerRadius(6)
    };

    private static Grid Columns(Control left, Control right)
    {
        Grid.SetColumn(right, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 14, Children = { left, right } };
    }

    private static Border Panel(params Control[] children)
    {
        var content = new StackPanel { Spacing = 9 };
        foreach (var child in children) content.Children.Add(child);
        return new Border
        {
            Child = content, Padding = new Thickness(16, 13), CornerRadius = new CornerRadius(9),
            Background = Surface, BorderBrush = Edge, BorderThickness = new Thickness(1)
        };
    }
}
