// SPDX-License-Identifier: GPL-3.0-only
using Client;
using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using Client.Platform.Input;
using S = ServerPackets;

internal static class StorageTransferTests
{
    public static void Run(Action<bool, string> check)
    {
        var previousStorage = GameScene.Storage;
        var user = GameScene.User = new UserObject(51) { Name = "Player", Level = 1, RequireStoragePassword = false };
        using var scene = new GameScene();
        MirScene.ActiveScene = scene;
        scene.CharacterDialog = new CharacterDialog(MirGridType.Equipment, user) { Parent = scene };

        // Use the normal wire decoder and scene dispatcher. No application server is needed.
        void Reply(Packet packet)
        {
            var decoded = Packet.ReceivePacket(packet.GetPacketBytes().ToArray(), out var extra);
            check(decoded?.GetType() == packet.GetType() && extra.Length == 0, $"Invalid {packet.GetType().Name} frame.");
            scene.ProcessPacket(decoded);
        }

        var click = new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0);
        void Drag(MirItemCell source, MirItemCell target)
        {
            source.OnMouseClick(click);
            check(GameScene.SelectedCell == source, $"Failed to pick up {source.GridType}[{source.ItemSlot}].");
            target.OnMouseClick(click);
        }

        var info = new ItemInfo { Index = 51, Name = "Vial", Type = ItemType.Potion, Weight = 1, StackSize = 10 };
        ulong serial = 1000;
        UserItem Item(ushort count = 1) => new(info) { UniqueID = ++serial, Count = count };

        try
        {
            Reply(new S.UserStorage { Storage = new UserItem[Globals.StorageGridSize] });
            Reply(new S.HeroInformation
            {
                ObjectID = 52, Name = "Hero", Level = 1,
                Inventory = new UserItem[42], Equipment = new UserItem[user.Equipment.Length]
            });
            Reply(new S.UpdateHeroSpawnState { State = HeroSpawnState.Summoned });
            var hero = GameScene.Hero;
            var store = scene.StorageDialog.Grid;
            var bag = scene.InventoryDialog.Grid;
            var belt = scene.BeltDialog.Grid;
            var heroBag = scene.HeroInventoryDialog.Grid;
            var heroBelt = scene.HeroBeltDialog.Grid;
            scene.StorageDialog.Show();
            scene.HeroInventoryDialog.Show();

            void Transfer(MirItemCell source, MirItemCell target, Func<bool, Packet> reply)
            {
                string route = $"{source.GridType}[{source.ItemSlot}] to {target.GridType}[{target.ItemSlot}]";
                var item = source.Item;
                foreach (bool success in new[] { false, true })
                {
                    Drag(source, target);
                    check(GameScene.SelectedCell == null && source.Locked && target.Locked &&
                          source.Item == item && target.Item == null, $"Premature change or missing lock for {route}.");
                    Reply(reply(success));
                    check(!source.Locked && !target.Locked && source.Item == (success ? null : item) &&
                          target.Item == (success ? item : null), $"Wrong transfer after Success={success} for {route}.");
                }
            }

            void StorageTrip(MirItemCell player, int slot)
            {
                player.Item = Item();
                Transfer(player, store[slot], ok => new S.StoreItem { From = player.ItemSlot, To = slot, Success = ok });
                Transfer(store[slot], player, ok => new S.TakeBackItem { From = slot, To = player.ItemSlot, Success = ok });
                player.Item = null;
            }
            void HeroTrip(MirItemCell player, MirItemCell ally)
            {
                player.Item = Item();
                Transfer(player, ally, ok => new S.TransferHeroItem { From = player.ItemSlot, To = ally.ItemSlot, Success = ok });
                Transfer(ally, player, ok => new S.TakeBackHeroItem { From = ally.ItemSlot, To = player.ItemSlot, Success = ok });
                player.Item = null;
            }

            StorageTrip(belt[0], 0);
            StorageTrip(belt[^1], Globals.StorageGridSize - 1);
            HeroTrip(belt[^1], heroBelt[^1]);
            HeroTrip(bag[0], heroBag[0]);
            Reply(new S.ResizeInventory { Size = user.BeltIdx + bag.Length });
            Reply(new S.ResizeStorage { Size = store.Length, HasExpandedStorage = true });
            StorageTrip(bag[^1], Globals.StorageGridSize);
            StorageTrip(bag[^1], store.Length - 1);
            HeroTrip(bag[^1], heroBag[^1]);
            scene.InventoryDialog.RefreshInventory();
            scene.StorageDialog.RefreshStorage1();

            // Two clicks on an occupied slot before the first reply must reserve
            // different destinations, without spilling into either actor's belt.
            void Pending(MirItemCell first, MirItemCell second, MirItemCell[] targets,
                Func<int, int, bool, Packet> reply)
            {
                var kept = targets[0].Item = Item(info.StackSize);
                var one = first.Item = Item();
                var two = second.Item = Item();
                Drag(first, targets[0]);
                Drag(second, targets[0]);
                check(targets[1].Locked && targets[2].Locked && !targets[0].Locked &&
                      first.Locked && second.Locked && GameScene.SelectedCell == null,
                    $"Repeated transfer into {targets[0].GridType} reused a waiting slot.");
                Reply(reply(first.ItemSlot, targets[1].ItemSlot, false));
                check(!first.Locked && first.Item == one && !targets[1].Locked && targets[1].Item == null &&
                      second.Locked && targets[2].Locked, "Rejection unlocked the other pending transfer.");
                Reply(reply(second.ItemSlot, targets[2].ItemSlot, true));
                check(!second.Locked && second.Item == null && targets[2].Item == two && !targets[2].Locked &&
                      targets[0].Item == kept, "Reply changed a different item.");
                first.Item = targets[0].Item = targets[2].Item = null;
            }
            Pending(belt[0], belt[1], store, (a, b, ok) => new S.StoreItem { From = a, To = b, Success = ok });
            Pending(store[0], store[1], bag, (a, b, ok) => new S.TakeBackItem { From = a, To = b, Success = ok });
            Pending(belt[0], belt[1], heroBag, (a, b, ok) => new S.TransferHeroItem { From = a, To = b, Success = ok });
            Pending(heroBelt[0], heroBelt[1], bag, (a, b, ok) => new S.TakeBackHeroItem { From = a, To = b, Success = ok });

            var first = store[0].Item = Item(info.StackSize);
            var last = store[Globals.StorageGridSize - 1];
            var second = last.Item = Item(info.StackSize);
            foreach (bool success in new[] { false, true })
            {
                Drag(store[0], last);
                check(store[0].Locked && last.Locked && store[0].Item == first && last.Item == second,
                    "Storage swap moved an item before the reply.");
                Reply(new S.MoveItem { Grid = MirGridType.Storage, From = 0, To = last.ItemSlot, Success = success });
                check(!store[0].Locked && !last.Locked && store[0].Item == (success ? second : first) &&
                      last.Item == (success ? first : second), "Storage swap lost an item or a lock.");
            }

            var stack = belt[^1].Item = Item(4);
            var destination = heroBelt[^1].Item = Item(8);
            user.RefreshStats();
            hero.RefreshStats();
            foreach (bool success in new[] { false, true })
            {
                Drag(belt[^1], heroBelt[^1]);
                check(belt[^1].Locked && heroBelt[^1].Locked && stack.Count == 4 && destination.Count == 8,
                    "A merge must wait for the server.");
                Reply(new S.MergeItem { GridFrom = MirGridType.Inventory, GridTo = MirGridType.HeroInventory,
                    IDFrom = stack.UniqueID, IDTo = destination.UniqueID, Success = success });
                check(!belt[^1].Locked && !heroBelt[^1].Locked && stack.Count == (success ? 2 : 4) &&
                      destination.Count == (success ? 10 : 8) && user.CurrentBagWeight == stack.Weight &&
                      hero.CurrentBagWeight == destination.Weight, "Hero merge left stale counts, locks or weights.");
            }

            // Storage expiry retains the second page's backing array on the server.
            Reply(new S.ResizeStorage { Size = store.Length, HasExpandedStorage = false });
            scene.StorageDialog.RefreshStorage1();
            for (int i = 0; i < Globals.StorageGridSize; i++) store[i].Item = Item(info.StackSize);
            Drag(belt[^1], store[0]);
            check(!belt[^1].Locked && !store.Any(c => c.Locked), "A full first page selected an expired slot.");
            GameScene.SelectedCell = null;

            // The original server echoes invalid indices in its rejection packets.
            store[0].Locked = true;
            Reply(new S.StoreItem { From = -1, To = 0 });
            check(!store[0].Locked, "Valid endpoint stayed locked after an invalid source.");
            Reply(new S.TakeBackItem { From = store.Length, To = 0 });
            Reply(new S.TransferHeroItem { From = 0, To = hero.Inventory.Length });
            Reply(new S.TakeBackHeroItem { From = 0, To = user.Inventory.Length });
            Reply(new S.MoveItem { Grid = MirGridType.Storage, From = 0, To = -1 });
            check(belt[^1].Item == stack && heroBelt[^1].Item == destination && store[0].Item.Count == info.StackSize,
                "Out-of-range rejections changed a valid slot.");
            hero.Inventory = new UserItem[10];
            scene.HeroInventoryDialog.RefreshInterface();
            var playerInventory = user.Inventory;
            var scroll = heroBag[0].Item = new UserItem(new ItemInfo { Name = "Expansion", Type = ItemType.Scroll, Shape = 15 })
                { UniqueID = ++serial, Count = 2 };
            check(!heroBag[8].Enabled, "Extra hero slots initially open.");
            Reply(new S.UseItem { Grid = MirGridType.HeroInventory, UniqueID = scroll.UniqueID, Success = true, HeroInventorySize = 18 });
            check(hero.Inventory.Length == 18 && heroBag[15].Enabled && !heroBag[16].Enabled &&
                  scroll.Count == 1 && user.Inventory == playerInventory, "Hero expansion affected the wrong slots.");
            Reply(new S.UseItem { Grid = MirGridType.HeroInventory, UniqueID = scroll.UniqueID, Success = false, HeroInventorySize = 26 });
            check(hero.Inventory.Length == 18 && scroll.Count == 1, "Rejected expansion was applied.");
            var legacy = new S.UseItem { Grid = MirGridType.HeroInventory, UniqueID = scroll.UniqueID, Success = true };
            check(legacy.GetPacketBytes().Count() == 14, "Normal UseItem wire format changed.");
            Reply(legacy);
            check(hero.Inventory.Length == 18 && heroBag[0].Item == null, "Unexpected result for a legacy server reply.");
            var elixir = new ItemInfo { Index = 89, Name = "Elixir", Type = ItemType.Potion, Shape = 4 };
            foreach (bool ally in new[] { true, false })
            {
                var active = ally ? heroBelt[0] : belt[0];
                var reserve = ally ? heroBag[0] : bag[0];
                var other = ally ? bag[0] : heroBag[0];
                other.Item = new UserItem(elixir) { UniqueID = ++serial };
                foreach (bool refill in new[] { false, true })
                {
                    CMain.Time += 500;
                    active.Item = new UserItem(elixir) { UniqueID = ++serial };
                    reserve.Item = refill ? new UserItem(elixir) { UniqueID = ++serial } : null;
                    var next = reserve.Item;
                    active.UseItem();
                    scene.Controls.OfType<MirMessageBox>().Single().NoButton.InvokeMouseClick(EventArgs.Empty);
                    check(!active.Locked && !reserve.Locked, "Cancelled use locked a slot.");
                    active.UseItem();
                    scene.Controls.OfType<MirMessageBox>().Single().YesButton.InvokeMouseClick(EventArgs.Empty);
                    check(active.Locked && reserve.Locked == refill && !other.Locked, "Refill reserved the wrong bag.");
                    Reply(new S.UseItem { Grid = active.GridType, UniqueID = active.Item.UniqueID, Success = true });
                    if (refill)
                        Reply(new S.MoveItem { Grid = active.GridType, From = reserve.ItemSlot, To = active.ItemSlot, Success = true });
                    check(!active.Locked && !reserve.Locked && active.Item == next && reserve.Item == null && other.Item != null,
                        "Confirmed elixir used the wrong inventory or belt.");
                }
                other.Item = active.Item = null;
            }
            GameScene.Hero = null;
            belt[0].Locked = true;
            Reply(new S.TransferHeroItem { From = 0, To = 0 });
            check(!belt[0].Locked, "Hero departure left a pending transfer locked.");
        }
        finally
        {
            GameScene.SelectedCell = null;
            GameScene.Hero = null;
            GameScene.Storage = previousStorage;
        }
    }
}
