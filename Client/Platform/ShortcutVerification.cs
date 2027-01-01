// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirNetwork;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using AI = Avalonia.Input;
using S = ServerPackets;

namespace Client;

public partial class CMain
{
    private int confirmedCasts;

    private void ObserveShortcut(Packet packet)
    {
        if (packet is S.Magic { Spell: Spell.FireBall, Cast: true } cast && cast.TargetID == target?.ObjectID)
            confirmedCasts++;
    }

    private void VerifyChatShortcut(ChatDialog chat)
    {
        void PageUp(AI.KeyModifiers modifiers, bool expectLock)
        {
            Window.RaiseEvent(new AI.KeyEventArgs { Key = AI.Key.PageUp, KeyModifiers = modifiers,
                RoutedEvent = AI.InputElement.KeyDownEvent });
            if (SpellTargetLock != expectLock) throw new InvalidOperationException("Page Up lock mismatch.");
            Window.RaiseEvent(new AI.KeyEventArgs { Key = AI.Key.PageUp, KeyModifiers = modifiers,
                RoutedEvent = AI.InputElement.KeyUpEvent });
            Window.RaiseEvent(new AI.KeyEventArgs { Key = AI.Key.LeftCtrl, RoutedEvent = AI.InputElement.KeyUpEvent });
            if (SpellTargetLock) throw new InvalidOperationException("Page Up release left targeting locked.");
        }

        for (int i = 0; i < 2 * chat.LineCount + 1; i++) chat.ReceiveChat($"Line {i}", ChatType.Hint);
        int middle = chat.LineCount;
        chat.StartIndex = middle;
        chat.Update();
        if (OperatingSystem.IsMacOS())
        {
            PageUp(AI.KeyModifiers.Meta, false);
            if (chat.StartIndex != middle) throw new InvalidOperationException("Command+PageUp scrolled game chat.");
            Window.RaiseEvent(new AI.KeyEventArgs { Key = AI.Key.PageUp, KeyModifiers = AI.KeyModifiers.Control,
                RoutedEvent = AI.InputElement.KeyDownEvent });
            if (!SpellTargetLock) throw new InvalidOperationException("Ctrl+PageUp failed to lock.");
            Window.RaiseEvent(new AI.KeyEventArgs { Key = AI.Key.PageUp,
                KeyModifiers = AI.KeyModifiers.Meta | AI.KeyModifiers.Control, RoutedEvent = AI.InputElement.KeyUpEvent });
            if (SpellTargetLock) throw new InvalidOperationException("Command release left targeting locked.");
        }
        PageUp(AI.KeyModifiers.Control, true);
        if (chat.StartIndex != middle) throw new InvalidOperationException("Bound Page Up also scrolled chat.");
        PageUp(AI.KeyModifiers.None, false);
        if (chat.StartIndex != 0) throw new InvalidOperationException("Unbound Page Up failed to scroll chat.");
        PageUp(AI.KeyModifiers.Control, true);
        if (OperatingSystem.IsMacOS()) Console.WriteLine("COMMAND_PASS capture, chat and lock release");
        Console.WriteLine("CHAT_SHORTCUT_PASS Ctrl+PageUp lock, PageUp scroll");
    }

    // Run only in the isolated switch profile. Release both shortcuts before
    // the next frame, so the queued action must retain the original intent.
    private void VerifyShortcuts(GameScene scene, UserObject me)
    {
        var panel = scene.KeyboardLayoutDialog;
        void Press(Keys key)
        {
            CMain_KeyDown(this, new KeyEventArgs(key));
            CMain_KeyUp(this, new KeyEventArgs(key));
        }
        void Click(MirControl control)
        {
            var r = control.DisplayRectangle;
            var e = new MouseEventArgs(MouseButtons.Left, 1, r.X+r.Width/2, r.Y+r.Height/2, 0);
            CMain_MouseMove(this, e);
            if (MirControl.MouseControl != control) throw new InvalidOperationException($"Missed shortcut button at {r}.");
            CMain_MouseDown(this, e);
            ReleasePointer(e);
        }
        void Bind(KeybindOptions option, Keys key)
        {
            while (true)
            {
                var row = panel.Rows.OfType<KeybindRow>().FirstOrDefault(b => b.KeyBind.function == option);
                if (row != null)
                {
                    Click(row.CurrentBindButton);
                    if (panel.WaitingForBind != row.KeyBind) throw new InvalidOperationException("Key capture did not start.");
                    if (OperatingSystem.IsMacOS())
                    {
                        Window.RaiseEvent(new AI.KeyEventArgs { Key = AI.Key.C, KeyModifiers = AI.KeyModifiers.Meta,
                            RoutedEvent = AI.InputElement.KeyDownEvent });
                        Window.RaiseEvent(new AI.KeyEventArgs { Key = AI.Key.C, RoutedEvent = AI.InputElement.KeyUpEvent });
                        if (panel.WaitingForBind != row.KeyBind)
                            throw new InvalidOperationException("Command+C was captured as a game binding.");
                    }
                    Press(key | Keys.Control);
                    CMain_KeyUp(this, new KeyEventArgs(Keys.ControlKey));
                    if (panel.StatusWarning || panel.WaitingForBind != null || row.KeyBind.Key != key || row.KeyBind.RequireCtrl != 1)
                        throw new InvalidOperationException($"Binding {option} failed. {panel.StatusText}");
                    return;
                }
                int last = panel.TopLine;
                var wheel = new MouseEventArgs(MouseButtons.None, 0, panel.DisplayLocation.X+90,
                    panel.DisplayLocation.Y+150, 0);
                CMain_MouseMove(this, wheel);
                for (int part = 0; part < 4; part++)
                {
                    DispatchWheel(wheel, -0.25);
                    if (part < 3 && panel.TopLine != last)
                        throw new InvalidOperationException("Fractional scroll advanced too soon.");
                }
                if (panel.TopLine <= last) throw new InvalidOperationException($"Unable to scroll to {option} from {last}.");
                if (last == 0) Console.WriteLine($"WHEEL_PASS four quarter steps: {last} -> {panel.TopLine}");
            }
        }
        next = Time + 130;
        switch (step)
        {
            case 10:
                Press(Keys.U);
                step++;
                break;
            case 11:
                if (!panel.Visible) throw new InvalidOperationException("Keyboard shortcuts did not open.");
                Bind(KeybindOptions.TargetSpellLockOn, Keys.PageUp);
                VerifyChatShortcut(scene.ChatDialog);
                Bind(KeybindOptions.TargetSpellLockOn, Keys.D9);
                step++;
                break;
            case 12:
                Snapshot("shortcut-lock");
                Bind(KeybindOptions.Bar1Skill1, Keys.D0);
                var saved = new KeyBindSettings();
                if (saved.GetKey(KeybindOptions.Bar1Skill1) != "Ctrl + D0" ||
                    saved.GetKey(KeybindOptions.TargetSpellLockOn) != "Ctrl + D9" || me.GetMagic(Spell.FireBall).Key != 1)
                    throw new InvalidOperationException("Remapping changed the spell slot or failed to save.");
                step++;
                break;
            case 13:
                var bar = scene.SkillBarDialogs[0];
                if (!bar.Visible || bar.KeyNameLabels[0].Text != "C+0" || !bar.Cells[0].Hint.Contains("Ctrl+0"))
                    throw new InvalidOperationException("Skill label or hint did not reflect the remapped slot.");
                Snapshot("shortcut-skill");
                Press(Keys.U);
                if (panel.Visible) throw new InvalidOperationException("Keyboard shortcuts did not close.");
                Press(Keys.F1);
                if (me.NextMagic != null) throw new InvalidOperationException("Previous skill shortcut still active.");
                var location = MapControl.ToMouseLocation(me.CurrentLocation.Add(4,-2));
                CMain_MouseMove(this, new MouseEventArgs(MouseButtons.None, 0, location.X+24, location.Y+16, 0));
                Network.Received += ObserveShortcut;
                step++;
                break;
            case 14:
            case 16:
                // UseMagic also checks the individual spell cooldown, which starts
                // at the server acknowledgement and can outlast the animation.
                var fireball = me.GetMagic(Spell.FireBall);
                if (Time < GameScene.SpellTime || Time < MapControl.NextAction ||
                    Time <= fireball.CastTime + fireball.Delay || me.CurrentAction == MirAction.Spell) return;
                if (MapObject.MouseObject is not { Name: "Quartz" } dummy) return;
                bool locked = step == 14;
                target = dummy;
                if (locked) CMain_KeyDown(this, new KeyEventArgs(Keys.Control | Keys.D9));
                Press(Keys.Control | Keys.D0);
                if (SpellTargetLock != locked) throw new InvalidOperationException("Lock state changed during spell input.");
                if (locked) CMain_KeyUp(this, new KeyEventArgs(Keys.Control | Keys.D9));
                CMain_KeyUp(this, new KeyEventArgs(Keys.ControlKey));
                if (SpellTargetLock || me.NextMagic?.Spell != Spell.FireBall || me.NextMagicTargetLock != locked)
                    throw new InvalidOperationException("Incorrect lock state on pending fireball.");
                step++;
                break;
            case 15:
                if (confirmedCasts == 1) step++;
                break;
            case 17:
                if (confirmedCasts != 2) return;
                if (Settings.EnhancedEffects || !Settings.Effect)
                    throw new InvalidOperationException("Expected original spell effects while casting.");
                if (Program.MetricsOnly && !Program.TestArtwork)
                {
                    // Fireball flight uses the 16 directional groups between
                    // the casting frames (0..9) and the impact frames (170+).
                    string flight = MirGraphics.Libraries.Magic.DrawnSample(10, 160);
                    if (flight == null) throw new InvalidOperationException("No original fireball flight frame drawn.");
                    Console.WriteLine($"ORIGINAL_EFFECT_PASS flight={flight} casts={confirmedCasts}");
                }
                Network.Received -= ObserveShortcut;
                Press(Keys.U);
                step++;
                break;
            case 18:
                Click(panel.ResetButton);
                if (panel.StatusWarning || InputKeys.GetKey(KeybindOptions.Bar1Skill1) != "F1" ||
                    new KeyBindSettings().GetKey(KeybindOptions.TargetSpellLockOn) != "")
                    throw new InvalidOperationException("Reset failed.");
                Click(panel.CloseButton);
                Console.WriteLine($"SHORTCUT_PASS casts={confirmedCasts} target={target.ObjectID}");
                step = 2;
                break;
        }
    }
}
