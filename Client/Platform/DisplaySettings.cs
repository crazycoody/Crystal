// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirScenes;
using AC = Avalonia.Controls;

namespace Client;

public partial class CMain
{
    private int serverLimit;
    private DisplayWindow displayWindow;

    internal static int ResolveResolution(int preferred, int limit) => Math.Min(preferred, limit) switch
    {
        >= 1920 => 1920,
        >= 1366 => 1366,
        >= 1280 => 1280,
        _ => 1024
    };

    internal int NegotiateResolution(int limit)
    {
        serverLimit = limit;
        return ResolveResolution(Settings.PreferredResolution, limit);
    }

    private void ApplyDisplay()
    {
        // One clock for simulation, drawing and presentation on the portable host.
        timer.Interval = TimeSpan.FromMilliseconds(1000d / Math.Clamp(Settings.MaxFPS, 30, 120));
        if (Settings.FullScreen && Window.WindowState != AC.WindowState.FullScreen)
            Window.WindowState = AC.WindowState.FullScreen;
        else if (!Settings.FullScreen && Window.WindowState == AC.WindowState.FullScreen)
            Window.WindowState = AC.WindowState.Normal;
    }

    internal async Task ShowDisplaySettings(MirControl button)
    {
        if (displayWindow != null || !button.Enabled || button.IsDisposed) return;
        button.Enabled = false;
        try
        {
            displayWindow = new DisplayWindow(() =>
            {
                Settings.SavePreferences();
                ApplyDisplay();
                if (MirScene.ActiveScene is GameScene { MapControl: { } map }) map.TextureValid = false;
            }, MirScene.ActiveScene is GameScene ? serverLimit : null);
            await displayWindow.ShowDialog(Window);
        }
        catch (Exception ex) { SaveError(ex.ToString()); }
        finally
        {
            displayWindow = null;
            if (!button.IsDisposed) button.Enabled = true;
        }
    }
}
