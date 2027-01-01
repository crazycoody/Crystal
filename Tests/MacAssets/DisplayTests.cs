// SPDX-License-Identifier: MIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Client;

internal static class DisplayTests
{
    internal static void Run(Action<bool, string> check, string screenshot)
    {
        check(CMain.ResolveResolution(1920, 1366) == 1366 && CMain.ResolveResolution(1366, 1300) == 1280 &&
              CMain.ResolveResolution(1280, 1920) == 1280 && CMain.ResolveResolution(1920, 0) == 1024,
              "Resolution is bounded by the server and quantized to a supported mode");
        var initial = (Settings.PreferredResolution, Settings.MaxFPS, Settings.FullScreen, Settings.Effect,
            Settings.EnhancedEffects, Settings.LevelEffect, Settings.DisplayDamage, Settings.HighlightTarget);
        var live = Settings.Resolution;
        Settings.PreferredResolution = 1024;
        Settings.MaxFPS = 100;
        int calls = 0;
        void Save()
        {
            if (++calls == 1) throw new IOException("TEST_READ_ONLY");
        }
        foreach (bool cancel in new[] { true, false })
        {
            var window = new DisplayWindow(Save, 1280);
            window.Show();
            T Find<T>(string name) where T : Control =>
                window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
            void Click(string name) => Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (cancel && !string.IsNullOrEmpty(screenshot))
            {
                var extra = Find<CheckBox>("EnhancedToggle");
                extra.IsChecked = false;
                window.UpdateLayout();
                using var shot = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)window.Width, (int)window.Height));
                shot.Render(window);
                shot.Save(Path.Combine(Path.GetDirectoryName(screenshot), "display-settings.png"));
            }
            Find<ComboBox>("ResolutionChoice").SelectedIndex = 3;
            Find<ComboBox>("FpsChoice").SelectedIndex = 1;
            var effects = Find<CheckBox>("EffectsToggle");
            var enhanced = Find<CheckBox>("EnhancedToggle");
            effects.IsChecked = true;
            enhanced.IsChecked = !initial.EnhancedEffects;
            effects.IsChecked = false;
            check(!enhanced.IsEnabled && enhanced.IsChecked == !initial.EnhancedEffects,
                "Master switch must disable the extra layer without forgetting the choice.");
            effects.IsChecked = true;
            check(enhanced.IsEnabled && enhanced.IsChecked == !initial.EnhancedEffects,
                "Master switch must restore the choice.");
            effects.IsChecked = initial.Effect;
            foreach (string key in new[] { "Fullscreen", "Effects", "Level", "Damage", "Highlight" })
            {
                var box = Find<CheckBox>(key + "Toggle");
                box.IsChecked = !box.IsChecked;
            }
            Click(cancel ? "CancelButton" : "ApplyButton");
            check(window.IsVisible != cancel && calls == (cancel ? 0 : 1) && Settings.PreferredResolution == 1024 &&
                Settings.MaxFPS == 100 && Settings.FullScreen == initial.FullScreen && Settings.Effect == initial.Effect &&
                Settings.EnhancedEffects == initial.EnhancedEffects && Settings.LevelEffect == initial.LevelEffect && Settings.DisplayDamage == initial.DisplayDamage &&
                Settings.HighlightTarget == initial.HighlightTarget, "Cancel and failed writes restore the original values");
            if (cancel) continue;
            window.UpdateLayout();
            check(window.GetVisualDescendants().OfType<TextBlock>().Any(c => c.Text?.Contains("TEST_READ_ONLY") == true),
                  "Failure reason displayed");
            Click("ApplyButton");
            check(!window.IsVisible && calls == 2 && Settings.PreferredResolution == 1920 && Settings.MaxFPS == 60 &&
                Settings.Resolution == live && Settings.FullScreen != initial.FullScreen && Settings.Effect != initial.Effect &&
                Settings.EnhancedEffects != initial.EnhancedEffects && Settings.LevelEffect != initial.LevelEffect && Settings.DisplayDamage != initial.DisplayDamage &&
                Settings.HighlightTarget != initial.HighlightTarget, "Save retry changes the preference without resizing a live scene");
        }
        (Settings.PreferredResolution, Settings.MaxFPS, Settings.FullScreen, Settings.Effect,
            Settings.EnhancedEffects, Settings.LevelEffect, Settings.DisplayDamage, Settings.HighlightTarget) = initial;
    }
}
