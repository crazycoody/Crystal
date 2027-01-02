// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirNetwork;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using S = ServerPackets;

namespace Client;

public partial class CMain
{
    // Start with the actual account and four items produced by the creation test.
    private static readonly (ItemType Item, EquipmentSlot Slot, bool Remove, bool DoubleClick)[] GearActions =
    [
        (ItemType.Weapon, EquipmentSlot.Weapon, false, true),
        (ItemType.Armour, EquipmentSlot.Armour, false, false),
        (ItemType.Torch, EquipmentSlot.Torch, false, true),
        (ItemType.Weapon, EquipmentSlot.Weapon, true, false),
        (ItemType.Weapon, EquipmentSlot.Weapon, false, true)
    ];
    private int gearAction;
    private MirItemCell gearSource;
    private ulong gearId;
    private bool gearConfirmed;
    private string outfit;

    private void VerifyInterruptedItemPress()
    {
        // Use the first starter item in this isolated account. Simulate losing
        // focus while pressed, then let the real equip sequence double-click it.
        var r = gearSource.DisplayRectangle;
        var down = new MouseEventArgs(MouseButtons.Left, 1, r.X + r.Width / 2, r.Y + r.Height / 2, 0);
        CMain_MouseMove(this, down);
        CMain_MouseDown(this, down);
        if (MirControl.ActiveControl != gearSource)
            throw new InvalidOperationException("The intended starter item did not receive the press.");
        CMain_KeyDown(this, GameInput.Translate(new Avalonia.Input.KeyEventArgs
        {
            Key = Avalonia.Input.Key.LeftCtrl, KeyModifiers = Avalonia.Input.KeyModifiers.Control
        }));
        if (!Ctrl || Control.ModifierKeys != Keys.Control)
            throw new InvalidOperationException("Control was not held before focus loss.");
        CMain_Deactivate(Window, EventArgs.Empty);
        ReleasePointer(down);
        if (Ctrl || Control.ModifierKeys != Keys.None || MirControl.ActiveControl != null ||
            GameScene.SelectedCell != null || gearSource.Locked || gearSource.Item?.UniqueID != gearId)
            throw new InvalidOperationException("Interrupted press left active input or changed the starter item.");
        Console.WriteLine("INTERRUPTED_PRESS_PASS item unchanged, Control released");
    }

    private void ObserveEquipment(Packet packet)
    {
        switch (packet)
        {
            case S.EquipItem e:
                if (step != 13 || gearConfirmed || !e.Success || e.Grid != MirGridType.Inventory ||
                    e.UniqueID != gearId || GearActions[gearAction].Remove || e.To != (int)GearActions[gearAction].Slot)
                    throw new InvalidOperationException($"Unexpected EquipItem {e.UniqueID} to {e.To} success={e.Success}");
                gearConfirmed = true;
                break;
            case S.RemoveItem r:
                if (step != 13 || gearConfirmed || !r.Success || r.Grid != MirGridType.Inventory ||
                    r.UniqueID != gearId || !GearActions[gearAction].Remove || GameScene.User.Inventory[r.To]?.UniqueID != gearId)
                    throw new InvalidOperationException($"Unexpected RemoveItem {r.UniqueID} to {r.To} success={r.Success}");
                gearConfirmed = true;
                break;
            case S.UseItem p:
                if (step != 15 || consumed || !p.Success || p.Grid != MirGridType.Inventory || p.UniqueID != potionId)
                    throw new InvalidOperationException("Unexpected potion response.");
                consumed = true;
                break;
            case S.LogOutSuccess: logoutCount++; break;
            case S.LogOutFailed: throw new InvalidOperationException("Logout rejected.");
            case S.LoginSuccess: accountLogins++; break;
        }
    }

    private void SelectCharacter(SelectScene scene, string name)
    {
        int index = scene.Characters.FindIndex(c => c.Name == name);
        if (index < 0) throw new InvalidOperationException($"Missing character {name}.");
        AccountClick(scene.CharacterButtons[index]);
        if (!scene.CharacterButtons[index].Selected || !scene.StartGameButton.Enabled)
            throw new InvalidOperationException($"Could not select {name}.");
        AccountClick(scene.StartGameButton);
    }

    private void VerifyEquipment(string name)
    {
        const string other = WarehouseDonor;
        if (MirScene.ActiveScene is SelectScene select)
        {
            if (GameScene.User != null || MapControl.ObjectsList.Count != 0 || GameScene.SelectedCell != null ||
                GameScene.HoverItem != null || MapObject.TargetObject != null || GameScene.Hero != null ||
                GameScene.HeroObject != null || GameScene.HeroStorage.Any(h => h != null) ||
                GameScene.MaximumHeroCount != 0 || GameScene.SelectedItem != null || GameScene.ItemInfoList.Count == 0)
                throw new InvalidOperationException("Previous character still active after logout.");
            switch (step)
            {
                case 18:
                    AccountClick(select.NewCharacterButton);
                    AccountAdvance(19);
                    break;
                case 19:
                    var dialog = select.Controls.OfType<NewCharacterDialog>().Single();
                    AccountClick(dialog.WizardButton);
                    AccountClick(dialog.FemaleButton);
                    dialog.NameTextBox.Text = other;
                    AccountClick(dialog.OKButton);
                    AccountAdvance(20);
                    break;
                case 20:
                    if (!created) return;
                    AccountClick(select.Controls.OfType<MirMessageBox>().Single().OKButton);
                    AccountAdvance(21);
                    break;
                case 21:
                    SelectCharacter(select, other);
                    AccountAdvance(22);
                    break;
                case 25:
                    SelectCharacter(select, name);
                    AccountAdvance(26);
                    break;
            }
            return;
        }
        if (MirScene.ActiveScene is not GameScene scene || GameScene.User is not { } me ||
            !statsReceived || scene.MapControl?.Width is not > 0) return;

        void Press(Keys key)
        {
            CMain_KeyDown(this, new KeyEventArgs(key));
            CMain_KeyUp(this, new KeyEventArgs(key));
        }

        switch (step)
        {
            case 11:
                Press(Keys.I);
                Press(Keys.C);
                AccountAdvance(12);
                break;
            case 12:
            {
                if (!scene.InventoryDialog.Visible || !scene.CharacterDialog.CharacterPage.Visible)
                    throw new InvalidOperationException("Inventory or equipment not visible.");
                var action = GearActions[gearAction];
                gearSource = action.Remove ? scene.CharacterDialog.Grid[(int)action.Slot]
                    : scene.InventoryDialog.Grid.Single(c => c.Item?.Info?.Type == action.Item);
                gearId = gearSource.Item.UniqueID;
                gearConfirmed = false;
                var slot = gearSource.DisplayRectangle;
                CMain_MouseMove(this, new MouseEventArgs(MouseButtons.None, 0, slot.X + slot.Width / 2, slot.Y + slot.Height / 2, 0));
                AccountAdvance(27);
                break;
            }
            case 27:
                var actionToSend = GearActions[gearAction];
                if (scene.ItemLabel is not InventoryHint hint || GameScene.HoverItem != gearSource.Item ||
                    !hint.Visible || hint.DisplayRectangle.IntersectsWith(gearSource.DisplayRectangle) ||
                    !new Rectangle(0, 0, Settings.ScreenWidth, Settings.ScreenHeight).Contains(hint.DisplayRectangle))
                    throw new InvalidOperationException($"Missing or misplaced item hint for {actionToSend}.");
                Console.WriteLine($"GEAR_HINT {actionToSend.Slot} {hint.DisplayRectangle}");
                if (gearAction == 0) VerifyInterruptedItemPress();
                if (actionToSend.DoubleClick)
                {
                    AccountClick(gearSource);
                    AccountClick(gearSource);
                }
                else AccountClick(gearSource, MouseButtons.Right);
                if (!gearSource.Locked || gearSource.Item?.UniqueID != gearId || GameScene.SelectedCell != null)
                    throw new InvalidOperationException($"Invalid pending {actionToSend} slot={gearSource.ItemSlot}.");
                AccountAdvance(13);
                break;
            case 13:
                if (!gearConfirmed) return;
                var current = GearActions[gearAction];
                var worn = scene.CharacterDialog.Grid[(int)current.Slot];
                if (gearSource.Locked || worn.Locked || gearSource.Item != null ||
                    (current.Remove ? me.Inventory.Single(i => i?.UniqueID == gearId) : worn.Item)?.UniqueID != gearId)
                    throw new InvalidOperationException($"Incorrect inventory after {current}.");
                Console.WriteLine($"GEAR_REPLY {current.Slot} remove={current.Remove} id={gearId}");
                AccountAdvance(++gearAction == GearActions.Length ? 14 : 12);
                break;
            case 14:
                if (Time < GameScene.UseItemTime) return;
                var potion = scene.BeltDialog.Grid[0];
                if (potion.Item?.Info.Type != ItemType.Potion || potion.Item.Count != 1)
                    throw new InvalidOperationException("Starter potion missing.");
                potionId = potion.Item.UniqueID;
                Press(Keys.D1);
                if (!potion.Locked || potion.Item?.UniqueID != potionId)
                    throw new InvalidOperationException("Potion moved before acknowledgement.");
                AccountAdvance(15);
                break;
            case 15:
                if (!consumed) return;
                if (scene.BeltDialog.Grid[0].Locked || me.Inventory.Any(i => i != null) ||
                    me.Equipment.Count(i => i != null) != 3)
                    throw new InvalidOperationException("Unexpected items after potion use.");
                outfit = Progress(me, scene);
                Console.WriteLine("GEAR_PASS equip=4 remove=1 potion=1");
                AccountAdvance(16);
                break;
            case 16:
            case 23:
                if (Time < GameScene.LogTime) return;
                Press(Keys.Alt | Keys.X);
                AccountAdvance(step + 1);
                break;
            case 17:
            case 24:
                var prompt = scene.Controls.OfType<MirMessageBox>().Single(m => m.Visible);
                AccountClick(prompt.YesButton);
                statsReceived = false;
                AccountAdvance(step + 1);
                break;
            case 22:
                if (me.Name != other || me.Class != MirClass.Wizard || me.Gender != MirGender.Female ||
                    me.Equipment.Any(i => i != null) || !me.Inventory.Any(i => i?.Info.Type == ItemType.Potion) ||
                    me.HP != me.Stats[Stat.HP] || me.MP != me.Stats[Stat.MP] || me.Magics.Count != 0)
                    throw new InvalidOperationException("Second character did not receive its own fresh state.");
                AccountAdvance(23);
                break;
            case 26:
                if (me.Name != name || logoutCount != 2 || accountLogins != 1 || Progress(me, scene) != outfit)
                    throw new InvalidOperationException("State mismatch after switching characters.");
                Network.Received -= ObserveCreation;
                Network.Received -= ObserveEquipment;
                Console.WriteLine("SAME_ACCOUNT_PASS logins=1 logout=2");
                Passed(me);
                break;
        }
    }
}
