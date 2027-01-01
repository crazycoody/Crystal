// SPDX-License-Identifier: MIT
using System.Drawing;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using Client.Platform.Graphics;
using Client.Platform.Input;
using S = ServerPackets;

internal static class StorageViewTests
{
    internal static void Run(Action<bool, string> check, bool library)
    {
        var oldStorage = GameScene.Storage;
        var language = Settings.Language;
        try
        {
            Settings.Language = "English";
            const int slots = Globals.StorageGridSize;
            GameScene.Storage = new UserItem[slots];
            var vial = GameScene.Storage[0] = new UserItem(new ItemInfo
            {
                Index = 41, Name = "Red vial", Type = ItemType.Potion, StackSize = 20,
                Stats = new Stats { [Stat.HP] = 30 }
            }) { UniqueID = 401, Count = 2 };
            var user = GameScene.User = new UserObject(1) { Name = "Keeper", Level = 5, RequireStoragePassword = true };
            using var scene = new GameScene();
            MirScene.ActiveScene = scene;
            scene.CharacterDialog = new CharacterDialog(MirGridType.Equipment, user) { Parent = scene, Visible = false };
            var storage = scene.StorageDialog;
            var bag = scene.InventoryDialog;

            // The mismatch retry must replace the confirmation, not stack more editors.
            storage.Show();
            var initial = scene.Controls.OfType<MirInputBox>().Single();
            check(!storage.Visible && !bag.Visible && initial.InputTextBox.Password, "Setup exposed locked storage.");
            initial.InputTextBox.Text = "TestOne";
            initial.OKButton.InvokeMouseClick(EventArgs.Empty);
            var confirmation = scene.Controls.OfType<MirInputBox>().Single();
            confirmation.InputTextBox.Text = "TestTwo";
            confirmation.OKButton.InvokeMouseClick(EventArgs.Empty);
            var retry = scene.Controls.OfType<MirInputBox>().Single();
            check(confirmation.IsDisposed && retry.InputTextBox.Password && retry.InputTextBox.Text.Length == 0,
                "Password mismatch left a stale confirmation.");
            retry.CancelButton.InvokeMouseClick(EventArgs.Empty);
            check(!storage.Visible && !scene.Controls.OfType<MirInputBox>().Any(), "Setup cancellation exposed storage.");

            user.RequireStoragePassword = false;
            storage.Show();
            bag.Draw();
            storage.Draw();
            check(storage.Visible && bag.Visible && !storage.DisplayRectangle.IntersectsWith(bag.DisplayRectangle),
                "Storage overlaps the bag.");
            check(storage.DrawImage == library && storage.Grid[0].Location == new Point(9, 60) &&
                storage.Grid.Count(c => c.Visible) == slots && storage.View.CapacityText == $"Free {slots-1} / {slots}",
                "Storage layout or capacity incorrect.");
            check(storage.Grid.Where(c => c.Visible).All(c => storage.DisplayRectangle.Contains(c.DisplayRectangle)),
                "Storage contains inaccessible slots.");
            if (library)
                check(DXManager.FrameBuffer.GetPixel(4, 25).Red == 82 &&
                    DXManager.FrameBuffer.GetPixel(27, 76).Red == 132, "Storage art was obscured.");

            void PointAt(MirControl target)
            {
                var r = target.DisplayRectangle;
                CMain.MPoint = new Point(r.Left + r.Width / 2, r.Top + r.Height / 2);
                check(storage.IsMouseOver(CMain.MPoint), "Pointer outside storage.");
                storage.OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, CMain.MPoint.X, CMain.MPoint.Y, 0));
                check(MirControl.MouseControl == target, "Storage control cannot be reached.");
            }
            void Click(MirControl target)
            {
                if (target.Parent == storage) PointAt(target);
                target.OnMouseClick(new MouseEventArgs(MouseButtons.Left, 1, CMain.MPoint.X, CMain.MPoint.Y, 0));
            }
            bool Hint(string text) => scene.ItemLabel is InventoryHint hint &&
                hint.Controls.OfType<MirLabel>().Any(label => label.Text.Contains(text));
            var first = storage.Grid[0];
            PointAt(first);
            check(Hint("withdraw") && !Hint("right-click to use"), "Stored potion advertised direct consumption.");
            Click(first);
            Click(bag.Grid[0]);
            bag.Process();
            storage.Draw();
            check(first.Locked && bag.Grid[0].Locked && Hint("Waiting for server") &&
                DXManager.FrameBuffer.GetPixel(first.DisplayRectangle.Right - 6, first.DisplayRectangle.Top + 6).Red == 244,
                "Withdrawal had no lock feedback.");
            scene.ProcessPacket(new S.TakeBackItem { From = 0, To = user.BeltIdx, Success = false });
            bag.Process();
            check(!first.Locked && !bag.Grid[0].Locked && first.Item == vial && Hint("withdraw"),
                "Rejected withdrawal changed storage.");
            Click(first);
            Click(bag.Grid[0]);
            scene.ProcessPacket(new S.TakeBackItem { From = 0, To = user.BeltIdx, Success = true });
            bag.Process();
            storage.Draw();
            check(first.Item == null && bag.Grid[0].Item == vial && scene.ItemLabel == null &&
                storage.View.CapacityText == $"Free {slots} / {slots}", "Withdrawal left stale state.");

            Click(storage.Storage2Button);
            storage.Draw();
            check(storage.LockedPage.Visible && storage.RentButton.Visible && storage.RentalLabel.Visible &&
                storage.Grid.All(c => !c.Visible) && storage.View.CapacityText == "Locked", "Locked slots are reachable.");
            PointAt(storage.RentButton);
            scene.ProcessPacket(new S.ResizeStorage
            {
                Size = slots * 2, HasExpandedStorage = true, ExpiryTime = new DateTime(2030, 12, 31)
            });
            var last = storage.Grid[^1];
            check(!storage.LockedPage.Visible && !first.Visible && last.Visible &&
                !storage.RentalLabel.DisplayRectangle.IntersectsWith(last.DisplayRectangle),
                "Expanded page obscured or hidden.");
            Click(bag.Grid[0]);
            Click(last);
            storage.Draw();
            check(last.Locked && bag.Grid[0].Locked && storage.View.CapacityText == $"Free {slots-1} / {slots}",
                "Deposit did not reserve an empty slot.");
            scene.ProcessPacket(new S.StoreItem { From = user.BeltIdx, To = last.ItemSlot, Success = true });
            bag.Process();
            storage.Draw();
            check(last.Item == vial && !last.Locked && !bag.Grid[0].Locked && Hint("withdraw") &&
                storage.View.CapacityText == $"Free {slots-1} / {slots}", "Deposit left stale slot or capacity.");
            Click(last);
            check(GameScene.SelectedCell == last, "Missing selection before switching pages.");
            Settings.Language = "Chinese";
            Click(storage.Storage1Button);
            check(GameScene.SelectedCell == null, "Switching pages retained a hidden slot.");
            check(first.Visible && !last.Visible && !storage.RentButton.Visible && scene.ItemLabel == null &&
                storage.View.CapacityText == $"空位 {slots} / {slots}", "Page switch did not reset the hint.");
            Click(storage.Storage2Button);
            Click(last);
            check(GameScene.SelectedCell == last && Hint("取回"), "Chinese storage action missing.");
            Click(storage.CloseButton);
            check(!storage.Visible && GameScene.SelectedCell == null && scene.ItemLabel == null, "Storage selection leaked.");
            storage.Show();
            check(first.Visible && !last.Visible, "Reopened storage did not start on the first page.");
            Click(storage.Storage2Button);
            Click(last);
            scene.ProcessPacket(new S.ResizeStorage { Size = slots * 2, HasExpandedStorage = false });
            check(!last.Visible && last.Item == vial && storage.LockedPage.Visible &&
                GameScene.SelectedCell == null && scene.ItemLabel == null, "Expired rental left a usable item.");
            scene.ProcessPacket(new S.ResizeStorage { Size = slots + 1, HasExpandedStorage = true });
            check(storage.Grid.Count(c => c.Visible) == 1 && storage.Grid[slots].Visible &&
                storage.View.CapacityText == "空位 1 / 1", "Slots beyond the server array accepted input.");
        }
        finally
        {
            GameScene.Storage = oldStorage;
            Settings.Language = language;
        }
    }
}
