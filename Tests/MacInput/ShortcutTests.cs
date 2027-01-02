// SPDX-License-Identifier: MIT
using Client;
using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using Client.Platform.Graphics;
using Client.Platform.Input;
using AI = Avalonia.Input;

internal static class ShortcutTests
{
    internal static void CheckBagModifiers(Action<bool, string> check)
    {
        var user = GameScene.User = new UserObject(318) { Inventory = new UserItem[50] };
        using var scene = new GameScene();
        MirScene.ActiveScene = scene;
        var bag = scene.InventoryDialog;
        bag.Show();
        var source = bag.Grid[0];
        var target = bag.Grid[40];
        user.Inventory[source.ItemSlot] = new UserItem(new ItemInfo { Index = 1, Name = "Vial", Type = ItemType.Potion })
            { UniqueID = 1, Count = 1 };
        var click = new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0);
        void HoldControl() => CMain.CMain_KeyDown(null, GameInput.Translate(new AI.KeyEventArgs
            { Key = AI.Key.LeftCtrl, KeyModifiers = AI.KeyModifiers.Control }));
        foreach (Action reset in new Action[] { () => CMain.CMain_Deactivate(null, EventArgs.Empty), CMain.ResetKeys })
        {
            bag.RefreshInventory();
            GameScene.SelectedCell = source;
            HoldControl();
            reset();
            bag.ItemButton2.InvokeMouseClick(click);
            check(target.Visible && !source.Locked && !target.Locked,
                "A plain bag tab click after losing Control tried to move an item.");
            check(!CMain.Ctrl && Control.ModifierKeys == Keys.None, "Game and inventory modifiers disagree.");
        }
        bag.RefreshInventory();
        GameScene.SelectedCell = source;
        HoldControl();
        bag.ItemButton2.InvokeMouseClick(click);
        check(!target.Visible && source.Locked && target.Locked && GameScene.SelectedCell == null,
            "A genuine Control-click should reserve both slots until the server replies.");
        check(source.Item != null && target.Item == null, "Client predicted a transfer before confirmation.");
        CMain.ResetKeys();
    }

    private static void CheckWheel(ChatDialog chat, KeyboardLayoutDialog panel, Action<bool, string> check)
    {
        var wheel = new WheelInput();
        for (int i = 0; i < 12; i++) chat.ReceiveChat($"Scroll {i}", ChatType.Hint);
        chat.StartIndex = 4;
        chat.Update();
        for (int i = 0; i < 4; i++)
        {
            int delta = wheel.Read(chat, 0.25, i);
            if (delta != 0) chat.OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, 0, 0, delta));
            check(chat.StartIndex == (i == 3 ? 3 : 4), "Quarter-step scroll lost or applied too early.");
        }
        check(wheel.Read(chat, -1, 5) == -120 && wheel.Read(chat, 2, 6) == 240, "Discrete wheel changed.");
        check(wheel.Read(chat, -1.75, 7) == -120 && wheel.Read(chat, -0.25, 8) == -120, "Fractional remainder lost.");
        check(wheel.Read(chat, 0.75, 9) == 0 && wheel.Read(panel, 0.25, 10) == 0, "New panel inherited scroll.");
        check(wheel.Read(panel, 0.75, 1010) == 0, "Idle gesture inherited scroll.");
        check(wheel.Read(panel, -0.5, 1011) == 0 && wheel.Read(panel, -0.5, 1012) == -120, "Direction change lost.");
        wheel.Read(panel, 0.75, 1013);
        wheel.Reset();
        check(wheel.Read(panel, 0.25, 1014) == 0, "Focus loss retained scroll.");
        wheel.Reset();
        int fine = 0;
        for (int i = 0; i < 10; i++) fine += wheel.Read(panel, 0.1, i);
        check(fine == 120, "Ten tenths did not produce one line.");
    }

    internal static void Run(Action<bool, string> check)
    {
        const string profile = "./KeyBinds.ini";
        const string fixture = "[Extra]\nNote=保留\n[TargetSpellLockOn]\nRequireKey=57\nRequireCtrl=1\nRequireShift=0\n" +
            "[Inventory]\nRequireKey=NotAKey\nRequireCtrl=255\n[Skills]\nRequireKey\n";
        File.WriteAllText(profile, fixture);
        var keys = CMain.InputKeys;
        keys.Load();
        check(File.ReadAllText(profile) == fixture && keys.GetKey(KeybindOptions.Inventory) == "F9" &&
              keys.GetKey(KeybindOptions.Skills) == "F11", "Bad legacy bindings did not fall back safely.");
        KeyBind Find(KeybindOptions option) => keys.Keylist.Single(k => k.function == option);
        var binding = Find(KeybindOptions.TargetSpellLockOn);
        check(keys.Keylist.All(k => !k.Description.Contains("{0}")), "Unformatted key binding description.");
        check(binding.Key == Keys.D9 && binding.RequireCtrl == 1 && Find(KeybindOptions.Inventory).RequireCtrl == 2,
            "Legacy key code or invalid modifier.");
        check(HelpArt.FormatKey(keys.GetKey(binding.function)) == "Ctrl+9" &&
              HelpArt.FormatKey("Shift + NumPad9") == "Shift+NumPad9", "Main and numeric row keys must be distinct.");
        check(SkillArt.Binding(1) == "F1" && SkillArt.Binding(9) == "Ctrl+F1" &&
              SkillArt.Binding(17) == "Shift+F1" && SkillArt.Binding(24) == "Shift+F8", "Skill slots mapped to wrong keys.");
        static void Down(Keys key) => CMain.CMain_KeyDown(null, new KeyEventArgs(key));
        static void Up(Keys key) => CMain.CMain_KeyUp(null, new KeyEventArgs(key));
        static void Press(Keys key) { Down(key); Up(key); }
        CMain.ResetKeys();
        Down(Keys.D9);
        check(!CMain.SpellTargetLock, "Lock ignored required modifier.");
        Down(Keys.Control | Keys.ControlKey);
        check(CMain.SpellTargetLock, "Modifier pressed after main key did not activate lock.");
        Press(Keys.Control | Keys.D0);
        check(CMain.SpellTargetLock, "Unrelated key reset lock.");
        Down(Keys.Control | Keys.Shift | Keys.ShiftKey);
        check(!CMain.SpellTargetLock, "Lock ignored excluded modifier.");
        Up(Keys.Control | Keys.ShiftKey);
        check(CMain.SpellTargetLock, "Lock did not recover after extra modifier release.");
        Up(Keys.D9 | Keys.Control);
        check(!CMain.SpellTargetLock, "Bound key release left lock enabled.");
        Down(Keys.D9 | Keys.Control);
        Up(Keys.ControlKey);
        check(!CMain.SpellTargetLock, "Modifier release left lock enabled.");
        Down(Keys.D9 | Keys.Control);
        CMain.ResetKeys();
        Press(Keys.Control | Keys.D0);
        check(!CMain.SpellTargetLock, "Focus loss left lock key held.");
        CMain.ResetKeys();
        binding.RequireTilde = 1;
        Down(Keys.D9 | Keys.Control);
        check(!CMain.SpellTargetLock, "Lock ignored tilde.");
        Down(Keys.Oem8 | Keys.Control);
        check(CMain.SpellTargetLock, "Tilde chord rejected.");
        Up(Keys.Oem8 | Keys.Control);
        check(!CMain.SpellTargetLock, "Tilde release ignored.");
        CMain.ResetKeys();
        keys.Load();

        GameScene.User = new UserObject(321) { Name = "Keys" };
        using var scene = new GameScene();
        MirScene.ActiveScene = scene;
        var panel = scene.KeyboardLayoutDialog;
        check(scene.Controls.OfType<KeyboardLayoutDialog>().Count() == 1, "Duplicate shortcut panel.");
        CheckWheel(scene.ChatDialog, panel, check);
        Press(Keys.U);
        check(panel.Visible && panel.DisplayRectangle.Contains(panel.ResetButton.DisplayRectangle), "Missing shortcut panel.");
        panel.TopLine = int.MaxValue;
        panel.UpdateText();
        check(panel.TopLine == panel.MaxTopLine && panel.Rows.Count == panel.LineCount &&
              panel.PositionBar.Location.Y == panel.PosMaxY && !panel.ScrollDownButton.Enabled, "End of table inaccessible.");
        check(KeyboardLayoutDialog.FindConflict(Find(KeybindOptions.Pickup)) == null, "Default Tab conflict.");
        panel.ToggleCapture(binding);
        Press(Keys.Escape);
        check(panel.WaitingForBind == null && panel.Visible && binding.Key == Keys.D9, "Escape leaked or rebound.");
        panel.ToggleCapture(binding);
        panel.Hide();
        check(panel.WaitingForBind == null, "Hidden panel still capturing.");
        panel.Show();
        panel.ToggleCapture(binding);
        Press(Keys.Alt | Keys.Enter);
        check(panel.StatusWarning && binding.Key == Keys.D9, "Reserved full-screen command captured.");
        panel.ToggleCapture(binding);
        Press(Keys.I);
        check(binding.Key == Keys.I && panel.StatusWarning && !scene.InventoryDialog.Visible,
            "Conflict ignored or capture opened inventory.");
        check(File.ReadAllText(profile).Contains("Note=保留") && new KeyBindSettings().GetKey(binding.function) == "I",
            "Binding not committed or unrelated section lost.");
        panel.ToggleCapture(binding);
        Press(Keys.Delete);
        check(binding.Key == Keys.None && new KeyBindSettings().GetKey(binding.function) == "", "Unbind lost on reload.");
        panel.ToggleCapture(binding);
        Down(Keys.D9);
        Down(Keys.D9);
        check(!CMain.SpellTargetLock, "Captured auto-repeat reached combat.");
        Up(Keys.D9);
        Down(Keys.D9);
        check(CMain.SpellTargetLock, "Single-key lock failed.");
        Up(Keys.D9);
        check(!CMain.SpellTargetLock, "Release activated single-key lock.");
        var primary = Find(KeybindOptions.Bar1Skill1);
        panel.ToggleCapture(primary);
        Press(Keys.Control | Keys.D0);
        scene.ChangeSkillMode(false);
        scene.ChangeSkillMode(false);
        check(Settings.SkillMode && SkillArt.Binding(9) == "~+F1" && SkillArt.Binding(1) == "Ctrl+0" &&
              new KeyBindSettings().GetKey(KeybindOptions.Bar2Skill1) == "~ + F1", "Mode switch damaged custom keys.");
        scene.ChangeSkillMode(true);
        check(!Settings.SkillMode && SkillArt.Binding(9) == "Ctrl+F1" && SkillArt.Binding(1) == "Ctrl+0", "Ctrl mode failed.");
        var bar = scene.SkillBarDialogs[0];
        var spell = new ClientMagic { Spell = Spell.FireBall, Key = 1, CastTime = CMain.Time, Delay = 5, Name = "Fireball" };
        GameScene.User.Magics.Add(spell);
        bar.Visible = true;
        bar.Update();
        bar.Process();
        check(bar.KeyNameLabels[0].Text == "C+0" && bar.Cells[0].Hint.Contains("Ctrl+0") &&
              bar.CoolDowns[0].Visible && bar.CoolDowns[0].Index == 1260, "Skill bar ignored a remap or short cooldown.");
        spell.CastTime = CMain.Time - 300;
        bar.Process();
        check(!bar.CoolDowns[0].Visible, "A skipped last frame left a stale skill cooldown.");
        spell.CastTime = CMain.Time;
        bar.Process();
        spell.Key = 2;
        bar.Process();
        check(!bar.CoolDowns[0].Visible && bar.CoolDowns[1].Visible, "Cooldown did not follow the moved spell.");
        File.Move(profile, "previous.ini");
        Directory.CreateDirectory(profile);
        panel.ToggleCapture(binding);
        Press(Keys.D0);
        check(panel.StatusWarning && binding.Key == Keys.D9 && panel.WaitingForBind == null,
            "Failed write did not restore the old binding.");
        Directory.Delete(profile);
        File.Move("previous.ini", profile);
        panel.ResetButton.InvokeMouseClick(EventArgs.Empty);
        check(!panel.StatusWarning && binding.Key == Keys.None && new KeyBindSettings().GetKey(binding.function) == "",
            "Restore defaults failed.");

        var chat = scene.ChatDialog;
        for (int i = 0; i < 15; i++) chat.ReceiveChat($"Line {i}", ChatType.Hint);
        const int middle = 7;
        int last = chat.History.Count - 1;
        spell.Key = 1;
        foreach (var (key, destination) in new[]
        {
            (Keys.Up, middle - 1), (Keys.Down, middle + 1),
            (Keys.PageUp, middle - chat.LineCount), (Keys.PageDown, middle + chat.LineCount),
            (Keys.End, last), (Keys.Home, 0)
        })
        {
            chat.StartIndex = middle;
            panel.ToggleCapture(primary);
            Press(Keys.Control | key);
            check(primary.Key == key && chat.StartIndex == middle && GameScene.User.NextMagic == null,
                $"Capturing Ctrl+{key} leaked to chat or skills.");
            Press(key);
            check(chat.StartIndex == destination && GameScene.User.NextMagic == null,
                $"Unmodified {key} failed to scroll independently of its Ctrl binding.");
            foreach (int position in new[] { 0, middle, last })
            {
                chat.StartIndex = position;
                Press(Keys.Control | key);
                check(chat.StartIndex == position && GameScene.User.NextMagic == spell,
                    $"Ctrl+{key} failed to queue FireBall at chat index {position}.");
                GameScene.User.ClearMagic();
            }
        }
        panel.Hide();
        chat.StartIndex = middle;
        using (var prompt = new MirMessageBox("Test"))
        {
            prompt.Show();
            Press(Keys.Control | Keys.Home);
            check(prompt.Visible && GameScene.User.NextMagic == null && chat.StartIndex == middle,
                "Modal let a remapped navigation key reach the game.");
        }
        var editor = chat.ChatTextBox.TextBox;
        editor.Text = "typed";
        editor.RaiseEvent(new AI.KeyEventArgs { Key = AI.Key.Home, KeyModifiers = AI.KeyModifiers.Control,
            RoutedEvent = AI.InputElement.KeyDownEvent });
        check(GameScene.User.NextMagic == null && chat.StartIndex == middle && editor.Text == "typed",
            "Text editor leaked a navigation key to the game.");
        panel.Show();
        panel.ResetButton.InvokeMouseClick(EventArgs.Empty);
        CMain.ResetKeys();
    }
}
