// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirNetwork;
using Client.MirScenes;
using AI = Avalonia.Input;
using S = ServerPackets;

namespace Client;

public partial class CMain
{
    private readonly Queue<(int From, int To, ulong Id)> pendingBagMoves = new();

    private void ObserveBagMove(Packet packet)
    {
        if (packet is not S.MoveItem move) return;
        if (!pendingBagMoves.TryDequeue(out var expected) || move.Grid != MirGridType.Inventory ||
            !move.Success || move.From != expected.From || move.To != expected.To ||
            GameScene.User.Inventory[move.To]?.UniqueID != expected.Id || GameScene.User.Inventory[move.From] != null)
            throw new InvalidOperationException($"Unexpected inventory move {move.From} -> {move.To}.");
        Console.WriteLine($"BAG_MOVE {move.From} -> {move.To} id={expected.Id}");
    }

    // Only the isolated account verification uses this path. Move two starter
    // items to the belt, then send both tab requests before the next network poll.
    private void VerifyBagTabs()
    {
        if (pendingBagMoves.Count != 0) return;
        var scene = GameScene.Scene;
        var bag = scene.InventoryDialog;
        var belt = scene.BeltDialog.Grid;
        var first = bag.Grid[0];
        var second = bag.Grid[1];
        if (!bag.Visible || new[] { first, second, belt[1], belt[2] }.Any(c => c.Locked))
            throw new InvalidOperationException("Missing bag or stale item lock after server replies.");

        void Move(MirItemCell from, MirItemCell to, bool tab)
        {
            if (from.Item == null || to.Item != null || from.Locked || to.Locked)
                throw new InvalidOperationException("Unexpected starter item layout.");
            var item = from.Item;
            pendingBagMoves.Enqueue((from.ItemSlot, to.ItemSlot, item.UniqueID));
            AccountClick(from);
            if (tab)
            {
                CMain_KeyDown(this, GameInput.Translate(new AI.KeyEventArgs
                    { Key = AI.Key.LeftCtrl, KeyModifiers = AI.KeyModifiers.Control }));
                try { AccountClick(bag.ItemButton); }
                finally { CMain_KeyUp(this, GameInput.Translate(new AI.KeyEventArgs { Key = AI.Key.LeftCtrl })); }
            }
            else AccountClick(to);
            if (!from.Locked || !to.Locked || from.Item != item || to.Item != null || GameScene.SelectedCell != null)
                throw new InvalidOperationException($"Move did not reserve {from.ItemSlot} -> {to.ItemSlot}.");
        }

        switch (step)
        {
            case 11:
                Move(first, belt[1], false);
                Move(second, belt[2], false);
                AccountAdvance(12);
                // The next press is on the same belt slot. It must not equip the item.
                next = Time + SystemInformation.DoubleClickTime + 1;
                break;
            case 12:
                // Leave a distinct saved layout for the restart check.
                Move(belt[2], first, true);
                Move(belt[1], second, true);
                AccountAdvance(13);
                break;
            case 13:
                Network.Received -= ObserveBagMove;
                Console.WriteLine("BAG_TAB_PASS moves=4 simultaneous=2");
                Passed(GameScene.User);
                break;
        }
    }
}
