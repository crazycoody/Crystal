// SPDX-License-Identifier: GPL-3.0-only
using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using Client.Platform.Input;
using S = ServerPackets;

internal static class GuildTransferTests
{
    public static void Run(Action<bool, string> check)
    {
        var user = GameScene.User = new UserObject(73) { Id = 17, Name = "Member", Level = 1, GuildName = "Test" };
        using var scene = new GameScene();
        MirScene.ActiveScene = scene;
        scene.CharacterDialog = new CharacterDialog(MirGridType.Equipment, user) { Parent = scene };
        var info = new ItemInfo { Index = 117, Name = "Tonic", Type = ItemType.Potion, Weight = 2, StackSize = 20 };
        var guild = scene.GuildDialog;
        var slots = guild.StorageGrid;
        var original = GameScene.GuildStorage;
        var rights = GuildDialog.MyOptions;
        GameScene.GuildStorage = new UserItem[slots.Length];
        GameScene.ItemInfoList.Add(info);
        var click = new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0);
        UserItem Item(ulong id) => new(info) { UniqueID = id, Count = 3 };
        void Reply(byte type, int from, int to, int actor = 17, UserItem item = null)
        {
            var packet = new S.GuildStorageItemChange
            {
                Type = type, From = from, To = to, User = actor,
                Item = item == null ? null : new GuildStorageItem { Item = item, UserId = actor }
            };
            var decoded = Packet.ReceivePacket(packet.GetPacketBytes().ToArray(), out var extra);
            check(decoded is S.GuildStorageItemChange && extra.Length == 0, "Invalid guild item packet.");
            scene.ProcessPacket(decoded);
        }
        void Move(MirItemCell source, MirItemCell target)
        {
            source.OnMouseClick(click);
            check(GameScene.SelectedCell == source, "Guild transfer failed to select the source.");
            target.OnMouseClick(click);
            check(source.Locked && target.Locked && GameScene.SelectedCell == null, "Missing transfer locks.");
        }

        try
        {
            GuildDialog.MyOptions = GuildRankOptions.CanStoreItem | GuildRankOptions.CanRetrieveItem;
            guild.Visible = true;
            guild.LeftDialog(2);
            scene.InventoryDialog.Show();
            var belt = scene.BeltDialog.Grid;
            var bag = scene.InventoryDialog.Grid;
            slots[0].Item = Item(101);
            foreach (var target in new[] { belt[0], belt[^1], bag[0], bag[user.Inventory.Length - user.BeltIdx - 1] })
            {
                var item = slots[0].Item;
                Move(slots[0], target);
                check(user.CurrentBagWeight == 0 && target.Item == null, "Weight changed before confirmation.");
                Reply(4, 0, target.ItemSlot, 0);
                check(user.CurrentBagWeight == 0 && target.Item == null && slots[0].Item == item &&
                    !slots[0].Locked && !target.Locked, "Rejected retrieval changed inventory or retained a lock.");
                Move(slots[0], target);
                Reply(1, 0, target.ItemSlot);
                check(target.Item == item && slots[0].Item == null && !slots[0].Locked && !target.Locked &&
                    item.Weight > 0 && user.CurrentBagWeight == item.Weight, $"Guild retrieval to {target.ItemSlot} left stale bag weight {user.CurrentBagWeight}.");
                Move(target, slots[0]);
                Reply(0, target.ItemSlot, 0, item: item);
                check(user.CurrentBagWeight == 0 && target.Item == null && slots[0].Item?.UniqueID == item.UniqueID &&
                    !slots[0].Locked && !target.Locked, "Guild deposit failed to update weight or items.");
            }

            // Other members' broadcasts update guild contents but cannot acknowledge our requests.
            Move(slots[0], belt[0]);
            Reply(1, 0, 75, 18);
            check(slots[0].Item == null && slots[0].Locked && belt[0].Locked && user.CurrentBagWeight == 0,
                "Another member's withdrawal cleared a local lock.");
            Reply(4, 0, 0, 0);
            check(!slots[0].Locked && !belt[0].Locked, "Local rejection left stale locks.");

            belt[0].Item = Item(201);
            user.RefreshStats();
            Move(belt[0], slots[1]);
            slots[2].Item = Item(202);
            Move(slots[2], slots[3]);
            Reply(0, 75, 1, 18, Item(301));
            check(slots[1].Item?.UniqueID == 301 && slots[1].Locked && belt[0].Locked &&
                belt[0].Item?.UniqueID == 201, "A shared deposit acknowledged a pending local deposit.");
            Reply(2, 2, 3, 18, Item(202));
            check(slots[2].Item == null && slots[3].Item?.UniqueID == 202 && slots[2].Locked && slots[3].Locked,
                "Another member's move cleared local reservations.");
            Reply(5, 2, 3, 0);
            check(!slots[2].Locked && !slots[3].Locked && slots[1].Locked && belt[0].Locked,
                "One rejection unlocked an independent transfer.");
            Reply(3, 0, 1, 0);
            check(!slots[1].Locked && !belt[0].Locked && user.CurrentBagWeight == belt[0].Item.Weight,
                "Deposit rejection did not preserve our item and weight.");

            // The empty bag tab still has controls for slots outside current capacity.
            int unavailable = user.Inventory.Length;
            slots[3].Locked = true;
            Reply(4, 3, -1, 0);
            check(!slots[3].Locked && slots[3].Item?.UniqueID == 202, "Invalid destination kept a guild lock.");
            slots[3].Locked = true;
            Reply(1, 3, unavailable);
            check(!slots[3].Locked && slots[3].Item?.UniqueID == 202, "Unavailable bag slot lost a guild item.");
            belt[0].Locked = true;
            Reply(3, 0, slots.Length, 0);
            check(!belt[0].Locked && belt[0].Item?.UniqueID == 201, "Invalid storage slot kept a bag lock.");
            slots[3].Locked = true;
            Reply(5, -1, 3, 0);
            check(!slots[3].Locked && slots[3].Item?.UniqueID == 202, "Invalid move kept a storage lock.");
            Reply(2, 3, 2);
            Reply(0, 0, 2);
            check(slots[2].Item == null && slots[3].Item?.UniqueID == 202 && belt[0].Item?.UniqueID == 201,
                "Incomplete guild update moved an item.");
            Reply(2, 3, 1, 17, Item(202));
            check(slots[1].Item?.UniqueID == 202 && slots[3].Item?.UniqueID == 301,
                "A valid guild swap lost its source or destination.");

            void Select(MirItemCell cell)
            {
                cell.OnMouseClick(click);
                check(GameScene.SelectedCell == cell, $"Failed to select guild slot {cell.ItemSlot}.");
            }
            Select(slots[1]);
            guild.StorageDownButton.InvokeMouseClick(EventArgs.Empty);
            check(GameScene.SelectedCell == null && !slots[1].Visible, "Hidden guild selection survived scrolling.");
            slots[9].Item = Item(401);
            Select(slots[9]);
            guild.StorageUpButton.InvokeMouseClick(EventArgs.Empty);
            check(GameScene.SelectedCell == slots[9] && slots[9].Visible, "Scroll cancelled a visible selection.");
            guild.LeftDialog(1);
            check(GameScene.SelectedCell == null, "Hidden guild selection survived tab change.");
            guild.LeftDialog(2);
            Select(slots[9]);
            guild.Hide();
            check(GameScene.SelectedCell == null, "Closing the guild window retained the selected slot.");
            guild.Visible = true;
            Select(slots[9]);
            scene.CreateItemLabel(slots[9].Item);
            Reply(1, 9, 6, 18);
            check(GameScene.SelectedCell == null && GameScene.HoverItem == null && scene.ItemLabel == null,
                "A withdrawn item remained selected or visible in the tooltip.");
            Select(slots[1]);
            Reply(2, 3, 1, 18, slots[3].Item);
            check(GameScene.SelectedCell == null && slots[1].Item?.UniqueID == 301,
                "A replaced guild item inherited the previous selection.");
            Select(belt[0]);
            guild.Hide();
            check(GameScene.SelectedCell == belt[0], "Closing guild storage cleared an unrelated bag selection.");

            // Broadcasts can also arrive before reopening the shared storage panel.
            Reply(0, 75, 11, 18, Item(501));
            Reply(2, 11, 12, 18, Item(501));
            check(!guild.Visible && slots[11].Item == null && slots[12].Item?.UniqueID == 501 &&
                GameScene.SelectedCell == belt[0] && belt[0].Item?.UniqueID == 201,
                "A background guild update changed the current player's inventory or selection.");
            Reply(1, 12, 75, 18);
            check(slots[12].Item == null && user.CurrentBagWeight == belt[0].Item.Weight,
                "An off-panel withdrawal changed local bag weight.");
        }
        finally
        {
            GuildDialog.MyOptions = rights;
            GameScene.GuildStorage = original;
            GameScene.SelectedCell = null;
            GameScene.ItemInfoList.Remove(info);
        }
    }
}
