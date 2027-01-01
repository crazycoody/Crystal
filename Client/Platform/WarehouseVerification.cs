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
    private const string WarehouseDonor = "次行者";
    private ulong warehouseSword;
    private MirItemCell warehouseFrom, warehouseTo;
    private bool warehouseOpened, warehouseLoaded, warehouseUnlocked, warehouseMoved;

    private void ObserveWarehouse(Packet packet)
    {
        switch (packet)
        {
            case S.LoginSuccess: accountLogins++; break;
            case S.LogOutSuccess: logoutCount++; break;
            case S.LogOutFailed: throw new InvalidOperationException("Warehouse logout rejected.");
            case S.MapChanged m:
                if (m.FileName != "0140" || m.Location != new Point(2, 10))
                    throw new InvalidOperationException($"Wrong warehouse entrance: {m.FileName} {m.Location}");
                Console.WriteLine($"WAREHOUSE_ENTER {m.FileName} {m.Location}");
                break;
            case S.NPCStorage: warehouseOpened = true; break;
            case S.UserStorage: warehouseLoaded = true; break;
            case S.StoragePasswordResult p:
                if (p.Result != 4 || !p.HasPassword || p.Removing || GameScene.User.Name != WarehouseDonor)
                    throw new InvalidOperationException($"Warehouse setup failed: {p.Result}");
                warehouseUnlocked = true;
                break;
            case S.StorageUnlockResult u:
                if (u.Result != 0 || !u.HasPassword || GameScene.User.Name == WarehouseDonor)
                    throw new InvalidOperationException($"Warehouse unlock failed: {u.Result}");
                warehouseUnlocked = true;
                break;
            case S.StoreItem deposit:
                Confirm(true, deposit.Success, deposit.From, deposit.To);
                break;
            case S.TakeBackItem withdrawal:
                Confirm(false, withdrawal.Success, withdrawal.From, withdrawal.To);
                break;
        }

        void Confirm(bool store, bool success, int from, int to)
        {
            if (step != 19 || warehouseMoved || !success || from != warehouseFrom.ItemSlot || to != warehouseTo.ItemSlot ||
                Program.VerifySession != (store ? "store" : "withdraw"))
                throw new InvalidOperationException($"Unexpected warehouse transfer: store={store} {from}->{to} success={success}");
            warehouseMoved = true;
        }
    }

    // One account, two characters. The warehouse is the only transfer mechanism.
    // Persist just the donor's item ID across the three isolated server processes.
    private void VerifyWarehouse(string name)
    {
        if (step == 23 && MirScene.ActiveScene is SelectScene select)
        {
            if (logoutCount != 1 || accountLogins != 1 || GameScene.User != null)
                throw new InvalidOperationException("Expected same-account selection after deposit.");
            SelectCharacter(select, name);
            AccountAdvance(8);
            return;
        }
        if (MirScene.ActiveScene is not GameScene scene || GameScene.User is not { } me ||
            !statsReceived || scene.MapControl?.Width is not > 0) return;

        bool store = Program.VerifySession == "store";
        bool donor = me.Name == WarehouseDonor;
        bool restored = Program.VerifySession == "return-withdraw";
        string record = Path.Combine(Program.VerifyRoot, "warehouse-sword.txt");
        var map = scene.MapControl;
        var panel = scene.BigMapDialog;
        var npc = scene.NPCDialog;
        var storage = scene.StorageDialog;
        string file = Path.GetFileNameWithoutExtension(map.FileName);

        void Press(Keys key)
        {
            CMain_KeyDown(this, new KeyEventArgs(key));
            CMain_KeyUp(this, new KeyEventArgs(key));
        }
        static void Type(MirTextBox field, string text)
        {
            var input = field.TextBox;
            if (!input.Focused || !input.IsVisible || !input.IsEnabled || !string.IsNullOrEmpty(input.Text))
                throw new InvalidOperationException("Warehouse editor not ready.");
            input.RaiseEvent(new AI.TextInputEventArgs { Text = text, RoutedEvent = AI.InputElement.TextInputEvent });
            if (input.Text != text) throw new InvalidOperationException("Warehouse text entry failed.");
        }
        void CheckSword(bool inBag)
        {
            var bag = me.Inventory.Where(i => i != null).ToArray();
            var vault = GameScene.Storage.Where(i => i != null).ToArray();
            var sword = (inBag ? bag : vault).Single(i => i.UniqueID == warehouseSword);
            if (sword.Info?.Name != "WoodenSword" || sword.Count != 1 ||
                bag.Concat(vault).Concat(me.Equipment).Count(i => i?.UniqueID == warehouseSword) != 1 ||
                vault.Length != (inBag ? 0 : 1) || (!donor && bag.Length != (inBag ? 1 : 0)))
                throw new InvalidOperationException($"Warehouse item missing or duplicated: {warehouseSword}");
        }
        void Finish(string marker)
        {
            Network.Received -= ObserveWarehouse;
            Network.Received -= ObserveCreation;
            Console.WriteLine($"{marker} id={warehouseSword}");
            Passed(me);
        }

        switch (step)
        {
            case 8:
                if (donor != (store && logoutCount == 0) || me.Name != (donor ? WarehouseDonor : name) ||
                    me.Class != (donor ? MirClass.Wizard : MirClass.Warrior) || accountLogins != 1 ||
                    !me.RequireStoragePassword || me.HasStoragePassword == donor)
                    throw new InvalidOperationException("Unexpected warehouse character or password state.");
                warehouseOpened = warehouseLoaded = warehouseUnlocked = warehouseMoved = false;
                if (!store)
                {
                    warehouseSword = ulong.Parse(File.ReadAllText(record));
                    if (file != "0140" || me.CurrentLocation != new Point(2, 10))
                        throw new InvalidOperationException($"Indoor login not restored: {file} {me.CurrentLocation}");
                    AccountAdvance(12);
                    break;
                }
                if (file != "0") throw new InvalidOperationException($"Expected Bichon, got {file}.");
                Press(Keys.B);
                AccountAdvance(9);
                break;
            case 9:
                if (!panel.Visible || panel.CurrentRecord?.Index != map.Index) return;
                AccountClick(panel.SearchTextBox);
                AccountAdvance(10);
                break;
            case 10:
                Type(panel.SearchTextBox, "307,627");
                AccountClick(panel.SearchButton);
                if (!map.AutoPath) throw new InvalidOperationException("No route to village warehouse.");
                if (panel.Visible) AccountClick(panel.CloseButton);
                AccountAdvance(11);
                break;
            case 11:
                if (file != "0140" || map.AutoPath || me.CurrentLocation != new Point(2, 10)) return;
                AccountAdvance(12);
                break;
            case 12:
                var keeper = MapControl.ObjectsList.OfType<NPCObject>()
                    .SingleOrDefault(o => o.CurrentLocation == new Point(8, 9));
                if (keeper == null) return;
                var at = MapControl.ToMouseLocation(keeper.CurrentLocation);
                pointer = new MouseEventArgs(MouseButtons.Left, 1, at.X + 24, at.Y + 16, 0);
                CMain_MouseMove(this, pointer);
                AccountAdvance(13);
                break;
            case 13:
                if (MapObject.MouseObject is not NPCObject hovered || hovered.CurrentLocation != new Point(8, 9)) return;
                CMain_MouseDown(this, pointer);
                ReleasePointer(pointer);
                AccountAdvance(14);
                break;
            case 14:
                if (!npc.Visible || Time <= GameScene.NPCTime) return;
                var link = npc.TextButtons.Cast<MirControl>().Concat(npc.BigButtons).FirstOrDefault(b =>
                    b.Visible && string.Equals(NPCDialog.ActionFor(b), "@Storage", StringComparison.OrdinalIgnoreCase));
                if (link == null) return;
                AccountClick(link);
                AccountAdvance(15);
                break;
            case 15:
            case 16:
                if (!warehouseOpened || scene.Controls.OfType<MirInputBox>().SingleOrDefault(b => b.Visible) is not { } prompt) return;
                if (!prompt.InputTextBox.Password) throw new InvalidOperationException("Unmasked warehouse password.");
                Type(prompt.InputTextBox, "TestVault12");
                AccountClick(prompt.OKButton);
                AccountAdvance(donor && step == 15 ? 16 : 17);
                break;
            case 17:
                if (!warehouseUnlocked || !warehouseLoaded || !storage.Visible || !scene.InventoryDialog.Visible) return;
                if (donor)
                {
                    warehouseFrom = scene.InventoryDialog.Grid.Single(c => c.Item?.Info?.Name == "WoodenSword");
                    warehouseSword = warehouseFrom.Item.UniqueID;
                    CheckSword(true);
                    warehouseTo = storage.Grid[0];
                }
                else
                {
                    CheckSword(restored);
                    if (store || restored)
                    {
                        Finish(store ? "SHARED_STORAGE_PASS" : "STORAGE_RESTORE_PASS");
                        return;
                    }
                    warehouseFrom = storage.Grid.Single(c => c.Item?.UniqueID == warehouseSword);
                    warehouseTo = scene.InventoryDialog.Grid[0];
                }
                if (warehouseTo.Item != null) throw new InvalidOperationException("Occupied warehouse transfer target.");
                AccountClick(warehouseFrom);
                AccountAdvance(18);
                break;
            case 18:
                if (GameScene.SelectedCell != warehouseFrom) throw new InvalidOperationException("Sword not selected.");
                AccountClick(warehouseTo);
                if (!warehouseFrom.Locked || !warehouseTo.Locked || GameScene.SelectedCell != null)
                    throw new InvalidOperationException("Missing pending warehouse transfer.");
                AccountAdvance(19);
                break;
            case 19:
                if (!warehouseMoved) return;
                if (warehouseFrom.Locked || warehouseTo.Locked || warehouseFrom.Item != null || warehouseTo.Item?.UniqueID != warehouseSword)
                    throw new InvalidOperationException("Warehouse transfer not applied.");
                CheckSword(!donor);
                if (!donor) { Finish("WITHDRAW_PASS"); return; }
                File.WriteAllText(record, warehouseSword.ToString());
                Press(Keys.Escape);
                AccountAdvance(20);
                break;
            case 20:
                if (Time < GameScene.LogTime) return;
                Press(Keys.Alt | Keys.X);
                AccountAdvance(21);
                break;
            case 21:
                if (scene.Controls.OfType<MirMessageBox>().SingleOrDefault(m => m.Visible) is not { } confirm) return;
                AccountClick(confirm.YesButton);
                statsReceived = false;
                AccountAdvance(23);
                break;
        }
    }
}
