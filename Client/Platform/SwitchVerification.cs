// SPDX-License-Identifier: MIT
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using AC = Avalonia.Controls;
using AI = Avalonia.Input;
using Client.MirGraphics;
using Client.MirControls;
using Client.MirNetwork;
using Client.MirObjects;
using Client.MirScenes;
using S = ServerPackets;

namespace Client;

public partial class CMain
{
    private static readonly MirClass[] SwitchOrder =
        [MirClass.Warrior, MirClass.Assassin, MirClass.Wizard, MirClass.Taoist, MirClass.Archer, MirClass.Warrior];
    private int switchIndex, logoutCount, approvals;
    private string beforeSwitch;
    private Point movedPosition;
    private int rosterEditorCount;

    private static readonly (int Width, int Height, int Index)[] SwitchModes =
        [(1920,1080,3), (1280,800,1), (1366,768,2), (1024,768,0), (1920,1080,3), (1024,768,0)];
    private bool verifyDisplay => Environment.GetCommandLineArgs().Contains("--verify-display");

    private void VerifyModalKey(MirButton action, AI.Key key)
    {
        var panel = action.Parent;
        int presses = 0, clicks = 0;
        panel.KeyPress += (_, _) => presses++;
        action.Click += (_, _) => clicks++;
        var down = new AI.KeyEventArgs { Key = key, RoutedEvent = AI.InputElement.KeyDownEvent };
        Window.RaiseEvent(down);
        Window.RaiseEvent(new AI.KeyEventArgs { Key = key, RoutedEvent = AI.InputElement.KeyUpEvent });
        if (!down.Handled || presses != 1 || clicks != 1 || !panel.IsDisposed)
            throw new InvalidOperationException($"{panel.GetType().Name} {key}: {presses} key presses, {clicks} actions.");
    }

    private void SelectDisplay(int index)
    {
        if (displayWindow?.IsVisible != true) throw new InvalidOperationException("Display dialog did not open.");
        var controls = displayWindow.GetVisualDescendants().OfType<AC.Control>().ToList();
        AC.ComboBox Choice(string key) => controls.OfType<AC.ComboBox>().Single(c => c.Name == key);
        var mode = SwitchModes[index];
        Choice("ResolutionChoice").SelectedIndex = mode.Index;
        Choice("FpsChoice").SelectedIndex = 1;
        var enhanced = controls.OfType<AC.CheckBox>().Single(c => c.Name == "EnhancedToggle");
        if (!enhanced.IsEnabled || enhanced.IsChecked != Settings.EnhancedEffects)
            throw new InvalidOperationException("Extra effects preference was lost.");
        // Disable extras from the live options panel, keep them off for the
        // Wizard's two fireballs, then restore them from the roster.
        bool extras = index is not (1 or 2);
        enhanced.IsChecked = extras;
        controls.OfType<AC.Button>().Single(c => c.Name == "ApplyButton")
            .RaiseEvent(new RoutedEventArgs(AC.Button.ClickEvent));
        if (!Settings.Effect || Settings.ShowEnhancedEffects != extras)
            throw new InvalidOperationException("Original and enhanced effects are not independent.");
        if (displayWindow?.IsVisible == true || Settings.PreferredResolution != mode.Width ||
            Math.Abs(timer.Interval.TotalMilliseconds - 1000d / 60) > 0.01)
            throw new InvalidOperationException("Display changes failed.");
    }

    private void ObserveSwitch(Packet packet)
    {
        if (packet is S.LogOutFailed) throw new InvalidOperationException("Local server rejected logout.");
        if (packet is S.LogOutSuccess) logoutCount++;
        if (packet is S.ClientVersion { Result: 1 }) approvals++;
    }

    // Use the same host, selectors, reconnects and in-memory server throughout.
    // A fresh --verify directory keeps this test separate from the player's saves.
    private void VerifySwitch()
    {
        if (!loginCaptured)
        {
            Network.Received += ObserveSwitch;
            loginCaptured = true;
        }
        if (Time < next) return;
        MirClass job = SwitchOrder[switchIndex];
        var current = MirScene.ActiveScene;
        if (current is LoginScene login)
        {
            if (GameInput.Controls.Any(e => e.IsVisible || !string.IsNullOrEmpty(e.Text)))
                throw new InvalidOperationException("Local login exposed an editor or populated its credentials.");
            var picker = login.Controls.OfType<LocalRoster>().FirstOrDefault(c => c.Visible);
            if (picker == null) return;
            if (GameScene.ItemInfoList.Count != 0 || GameScene.RecipeInfoList.Count != 0 || GameScene.Storage.Any(i => i != null))
                throw new InvalidOperationException("Previous account cache survived reconnect.");
            if (switchIndex == 0) rosterEditorCount = GameInput.Controls.Count;
            else if (picker.Selected != SwitchOrder[switchIndex - 1] || GameInput.Controls.Count != rosterEditorCount ||
                     Program.Profile(MirClass.Warrior) is not { } warrior ||
                     warrior.X != movedPosition.X || warrior.Y != movedPosition.Y ||
                     MapControl.ObjectsList.Count != 0 || MapObject.TargetObject != null || GameScene.User != null)
                throw new InvalidOperationException("Stale game state or roster after logout.");
            if (approvals != switchIndex + 1 || logoutCount != switchIndex)
                throw new InvalidOperationException($"Handshake mismatch: {approvals} / {logoutCount}.");
            if (verifyDisplay && step == 0 && switchIndex != 1)
            {
                CMain_KeyDown(this, new KeyEventArgs(Keys.F7));
                CMain_KeyUp(this, new KeyEventArgs(Keys.F7));
                step = -1;
                next = Time + 120;
                return;
            }
            if (step == -1)
            {
                SelectDisplay(switchIndex);
                step = -2;
                next = Time + 120;
                return;
            }
            if (verifyDisplay && (Settings.ScreenWidth != 1024 || DXManager.FrameBuffer.Height != 768))
                throw new InvalidOperationException("Roster resolution was changed.");
            if (switchIndex == 1) Snapshot("updated-roster");
            CMain_KeyDown(this, new KeyEventArgs(Keys.D1 + (int)job));
            if (picker.Selected != job) throw new InvalidOperationException("Roster shortcut failed.");
            CMain_KeyDown(this, new KeyEventArgs(Keys.Enter));
            next = Time + 100;
            step = 1;
            return;
        }
        if (current is not GameScene scene || GameScene.User is not { } me ||
            scene.MapControl?.Width != 700 || me.Name != Program.Profile(job)?.Name) return;
        if (me.Class != job || me.GetMagic(Professions.FirstSkill(job)) == null)
            throw new InvalidOperationException("Unexpected character skills.");
        if (step >= 10)
        {
            VerifyShortcuts(scene, me);
            return;
        }
        switch (step)
        {
            case 6:
                if (!scene.OptionDialog.Visible) throw new InvalidOperationException("Options did not open.");
                var button = scene.OptionDialog.DisplayButton.DisplayRectangle;
                if (!scene.OptionDialog.DisplayRectangle.Contains(button))
                    throw new InvalidOperationException("Display button outside options.");
                pointer = new MouseEventArgs(MouseButtons.Left, 1, button.X + button.Width / 2, button.Y + button.Height / 2, 0);
                CMain_MouseMove(this,pointer);
                CMain_MouseDown(this,pointer);
                ReleasePointer(pointer);
                step = 7;
                next = Time + 120;
                return;
            case 7:
                SelectDisplay(1);
                if (Settings.Resolution != 1920 || Settings.ScreenWidth != 1920)
                    throw new InvalidOperationException("Resolution changed while playing.");
                CMain_KeyDown(this, new KeyEventArgs(Keys.O));
                CMain_KeyUp(this, new KeyEventArgs(Keys.O));
                next = Time + 200;
                step = 2;
                return;
            case 1:
                if (verifyDisplay)
                {
                    var mode = SwitchModes[switchIndex];
                    if (Settings.Resolution != mode.Width || Settings.ScreenWidth != mode.Width ||
                        Settings.ScreenHeight != mode.Height || DXManager.FrameBuffer.Width != mode.Width ||
                        DXManager.FrameBuffer.Height != mode.Height || serverLimit != 1920)
                        throw new InvalidOperationException($"Bad display size {Settings.ScreenWidth}x{Settings.ScreenHeight}, cap {serverLimit}.");
                    Console.WriteLine($"DISPLAY_PASS {mode.Width}x{mode.Height}");
                }
                Console.WriteLine($"SWITCH_ENTER {me.Name} {job} {me.CurrentLocation}");
                next = Time + 550;
                step++;
                if (verifyDisplay && job == MirClass.Wizard) step = 10;
                if (verifyDisplay && switchIndex == 0)
                {
                    CMain_KeyDown(this, new KeyEventArgs(Keys.O));
                    CMain_KeyUp(this, new KeyEventArgs(Keys.O));
                    step = 6;
                }
                break;
            case 2:
                if (switchIndex == SwitchOrder.Length - 1)
                {
                    if (Progress(me, scene) != beforeSwitch)
                        throw new InvalidOperationException("Local character data changed across character selection.");
                    Snapshot("restored");
                    Network.Received -= ObserveSwitch;
                    Console.WriteLine($"SWITCH_PASS approvals={approvals} logout={logoutCount} {me.Name} {movedPosition}");
                    Passed(me);
                    return;
                }
                if (switchIndex == 0)
                {
                    // Walk away from spawn. The next login must show the new position.
                    movedPosition = me.CurrentLocation.Add(0,-1);
                    var at = MapControl.ToMouseLocation(movedPosition);
                    pointer = new MouseEventArgs(MouseButtons.Left,1,at.X+24,at.Y+16,0);
                    CMain_MouseMove(this,pointer);
                    CMain_MouseDown(this,pointer);
                    step++;
                }
                else step = 4;
                break;
            case 3:
                if (me.CurrentLocation != movedPosition) return;
                ReleasePointer(pointer);
                next = Time + 800;
                step++;
                break;
            case 4:
                if (Time < GameScene.LogTime) return;
                if (switchIndex == 0) beforeSwitch = Progress(me, scene);
                CMain_KeyDown(this, new KeyEventArgs(Keys.Alt | Keys.X));
                CMain_KeyUp(this, new KeyEventArgs(Keys.X));
                next = Time + 150;
                step++;
                break;
            case 5:
                var prompt = scene.Controls.OfType<MirMessageBox>().SingleOrDefault(c => c.Visible);
                if (prompt?.Buttons != MirMessageBoxButtons.YesNo) throw new InvalidOperationException("Missing logout prompt.");
                if (switchIndex == 0 && !picked)
                {
                    // Stack the three original modal types. A key must never reach
                    // the dialog revealed by the first action in the same event.
                    var input = new MirInputBox("Input");
                    input.Show();
                    var amount = new MirAmountBox("Amount", 116, "1");
                    amount.Show();
                    VerifyModalKey(amount.OKButton, AI.Key.Return);
                    if (input.IsDisposed || prompt.IsDisposed) throw new InvalidOperationException("Amount Enter leaked.");
                    ActiveControl = null; // Exercise the window path after leaving the native editor.
                    VerifyModalKey(input.CancelButton, AI.Key.Escape);
                    if (prompt.IsDisposed) throw new InvalidOperationException("Input Escape leaked.");
                    VerifyModalKey(prompt.NoButton, AI.Key.Escape);
                    if (!prompt.IsDisposed || !scene.Enabled) throw new InvalidOperationException("Could not cancel logout.");
                    picked = true;
                    step = 4;
                }
                else
                {
                    VerifyModalKey(prompt.YesButton, AI.Key.Return);
                    if (scene.Enabled) throw new InvalidOperationException("Logout was not submitted.");
                    switchIndex++;
                    step = 0;
                }
                next = Time + 120;
                break;
        }
    }
}
