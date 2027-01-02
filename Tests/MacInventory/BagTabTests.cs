// SPDX-License-Identifier: GPL-3.0-only
using Client;
using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using Client.Platform.Input;
using AI = Avalonia.Input;
using S = ServerPackets;

internal static class BagTabTests
{
    internal static void Run(Action<bool, string> check)
    {
        var user = GameScene.User = new UserObject(91) { Name = "Bag" };
        using var scene = new GameScene();
        MirScene.ActiveScene = scene;
        scene.CharacterDialog = new CharacterDialog(MirGridType.Equipment, user) { Parent = scene };
        var bag = scene.InventoryDialog;
        var belt = scene.BeltDialog.Grid;
        var cells = bag.Grid;
        var info = new ItemInfo { Index = 3, Name = "Vial", Type = ItemType.Potion, StackSize = 10 };
        ulong serial = 100;
        UserItem NewItem() => new(info) { UniqueID = ++serial, Count = 1 };
        var click = new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0);

        void Send(MirItemCell source, MirButton tab)
        {
            source.OnMouseClick(click);
            check(GameScene.SelectedCell == source, "Failed to pick up a bag item.");
            GameInput.Translate(new AI.KeyEventArgs { Key = AI.Key.LeftCtrl, KeyModifiers = AI.KeyModifiers.Control });
            try { tab.InvokeMouseClick(click); }
            finally { CMain.ResetKeys(); }
        }

        void Reply(MirItemCell from, MirItemCell to, bool success)
        {
            var move = new S.MoveItem { Grid = MirGridType.Inventory, From = from.ItemSlot, To = to.ItemSlot, Success = success };
            scene.ProcessPacket(Packet.ReceivePacket(move.GetPacketBytes().ToArray(), out var extra));
            check(extra.Length == 0 && !from.Locked && !to.Locked, "Move reply left pending slots.");
        }

        void NoMove(MirItemCell source, MirButton tab)
        {
            var item = source.Item;
            Send(source, tab);
            check(!source.Locked && source.Item == item && GameScene.SelectedCell == source,
                "An unavailable bag page consumed the selection.");
            GameScene.SelectedCell = null;
        }

        bag.Show();
        var first = cells[0].Item = NewItem();
        var second = cells[1].Item = NewItem();
        NoMove(cells[0], bag.ItemButton);
        NoMove(cells[0], bag.ItemButton2);
        scene.ProcessPacket(new S.ResizeInventory { Size = 50 });
        bag.RefreshInventory();
        var kept = cells[40].Item = NewItem();
        cells[41].Locked = cells[42].Locked = cells[43].Locked = true;
        NoMove(cells[0], bag.ItemButton2);
        cells[41].Locked = cells[43].Locked = false;
        Send(cells[0], bag.ItemButton2);
        Send(cells[1], bag.ItemButton2);
        check(cells[0].Locked && cells[1].Locked && cells[41].Locked && cells[43].Locked &&
              cells[0].Item == first && cells[1].Item == second && cells[41].Item == null && cells[43].Item == null,
            "Two pending tab moves reused the same empty slot.");
        belt[0].Item = NewItem();
        NoMove(belt[0], bag.ItemButton2);
        Reply(cells[0], cells[41], false);
        check(cells[0].Item == first && cells[41].Item == null && cells[1].Locked && cells[43].Locked,
            "Rejection changed another tab move.");
        Send(cells[0], bag.ItemButton2);
        check(cells[41].Locked, "Rejected slot did not become available.");
        Reply(cells[1], cells[43], true);
        Reply(cells[0], cells[41], true);
        check(cells[40].Item == kept && cells[41].Item == first && cells[42].Locked &&
              cells[43].Item == second && cells[0].Item == null && cells[1].Item == null,
            "Expansion placement changed item ownership.");

        bag.RefreshInventory2();
        Send(cells[41], bag.ItemButton);
        Send(belt[0], bag.ItemButton);
        check(cells[0].Locked && cells[1].Locked && !belt[1].Locked, "Main page included a belt or pending slot.");
        Reply(cells[41], cells[0], true);
        Reply(belt[0], cells[1], false);
        check(cells[0].Item == first && belt[0].Item != null && cells[1].Item == null, "Wrong belt item after rejection.");
        for (int i = 1; i < 40; i++) cells[i].Item = NewItem();
        NoMove(cells[43], bag.ItemButton);
        check(cells[41].Item == null && !cells[41].Locked, "A full main bag spilled into expansion slots.");

        scene.ProcessPacket(new S.ResizeInventory { Size = user.BeltIdx + cells.Length });
        bag.RefreshInventory();
        for (int i = 40; i < cells.Length - 1; i++) cells[i].Locked = true;
        Send(cells[0], bag.ItemButton2);
        check(cells[^1].Locked, "Last expanded slot could not be reserved.");
        Reply(cells[0], cells[^1], true);
        check(cells[^1].Item == first && cells[0].Item == null, "Last expanded slot used the wrong index.");
    }
}
