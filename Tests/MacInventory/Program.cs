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
using A = Avalonia.Input;
using S = ServerPackets;
using SkiaSharp;

bool library = args.Contains("--library");
int checks = 0;
void Check(bool ok, string reason)
{
    if (!ok) throw new InvalidOperationException(reason);
    checks++;
}

void TestInventory()
{
    var user = GameScene.User = new UserObject(1) { Name = "Scout", Level = 12 };
    using var scene = new GameScene();
    MirScene.ActiveScene = scene;
    var bag = scene.InventoryDialog;
    var belt = scene.BeltDialog;
    var tonic = new ItemInfo
    {
        Index = 1, Name = "Red vial", Type = ItemType.Potion, StackSize = 20, Weight = 1,
        Stats = new Stats { [Stat.HP] = 30 }
    };
    for (int i = 0; i < belt.Grid.Length; i++)
        user.Inventory[i] = new UserItem(tonic) { UniqueID = (ulong)i + 1, Count = 4 };
    var sword = new UserItem(new ItemInfo
    {
        Index = 2, Name = "Bronze sword", Type = ItemType.Weapon, Durability = 12_000, RequiredAmount = 9,
        Stats = new Stats { [Stat.MinDC] = 2, [Stat.MaxDC] = 8 }
    }) { UniqueID = 7, MaxDura = 12_000, CurrentDura = 6_300, AddedStats = new Stats { [Stat.MaxDC] = 2 } };
    user.Inventory[user.BeltIdx] = sword;
    var instant = user.Inventory[user.BeltIdx + 1] = new UserItem(new ItemInfo
    {
        Index = 3, Name = "Blue vial", Type = ItemType.Potion, StackSize = 12, Shape = 1,
        Stats = new Stats { [Stat.MP] = 12, [Stat.HP] = 18 }
    }) { UniqueID = 8, Count = 9 };
    CMain.Time = 10_000;
    bag.Show();
    if (library) bag.Location = new Point(24, 60);
    bag.RefreshInventory();
    bag.Process();
    bag.Draw();
    belt.Draw();
    if (library)
    {
        Check(bag.DrawImage && bag.Grid[0].Location == new Point(9, 37) &&
              belt.DrawImage && belt.Grid[0].Location == new Point(12, 3), "Original slot layout changed.");
        var point = bag.Grid[0].DisplayLocation;
        Check(DXManager.FrameBuffer.GetPixel(bag.DisplayLocation.X + 2, bag.DisplayLocation.Y + 2).Red == 51 &&
              DXManager.FrameBuffer.GetPixel(belt.DisplayLocation.X + 2, belt.DisplayLocation.Y + 2).Red == 82 &&
              DXManager.FrameBuffer.GetPixel(point.X + 18, point.Y + 16).Red == 132,
              "Expected original bag, belt and item frames.");
    }

    string Text() => string.Join("\n", scene.ItemLabel.Controls.OfType<MirLabel>().Select(label => label.Text));
    void Hover(MirItemCell cell)
    {
        var r = cell.DisplayRectangle;
        CMain.MPoint = new Point(r.X + 10, r.Y + 10);
        cell.OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, CMain.MPoint.X, CMain.MPoint.Y, 0));
        var tip = scene.ItemLabel;
        Check(tip is InventoryHint, "Missing portable hint.");
        tip.Location = new Point(Settings.ScreenWidth - tip.Size.Width, Settings.ScreenHeight - tip.Size.Height);
        tip.Draw();
        Check(!tip.DisplayRectangle.IntersectsWith(r), "Hint covers its own slot.");
        Check(new Rectangle(0, 0, Settings.ScreenWidth, Settings.ScreenHeight).Contains(tip.DisplayRectangle), "Hint off screen.");
    }
    void Key(A.Key key) => scene.OnKeyDown(GameInput.Translate(new A.KeyEventArgs { Key = key }));
    void Used(UserItem item, bool success) => scene.ProcessPacket(new S.UseItem
        { Grid = MirGridType.Inventory, UniqueID = item.UniqueID, Success = success });

    Check(bag.WeightLabel.Text == "38", "Free bag count must exclude the six belt slots.");
    Hover(belt.Grid[0]);
    Check(Text().Contains("持续恢复") && Text().Contains("HP +30") && !Text().Contains("最大生命值"), "Normal potion effect.");
    Check(Text().Contains("× 4") && Text().Contains("[ 1 ]"), "Missing count or assigned key.");
    Key(A.Key.D1);
    bag.Process();
    Check(Text().Contains("等待服务器") && belt.Grid[0].Locked, "Awaiting server acknowledgement.");
    var rect = belt.Grid[0].DisplayRectangle;
    SKColor LockPixel()
    {
        DXManager.FrameBuffer.Erase(SKColors.Transparent);
        belt.Draw();
        return DXManager.FrameBuffer.GetPixel(rect.Right - 6, rect.Top + 6);
    }
    var lockedPixel = LockPixel();
    Check(user.Inventory[0].Count == 4 && GameScene.UseItemTime == CMain.Time + 300, "Consumption predicted locally.");
    Used(user.Inventory[0], false);
    bag.Process();
    Check(!belt.Grid[0].Locked && user.Inventory[0].Count == 4 && Text().Contains("使用间隔"), "Rejected use.");
    Check(lockedPixel.Red == 244 && lockedPixel != LockPixel(), "Waiting marker did not clear.");
    Key(A.Key.D2);
    Check(!belt.Grid[1].Locked, "Shared use interval was ignored.");
    SKColor BarPixel()
    {
        DXManager.FrameBuffer.Erase(SKColors.Transparent);
        belt.Draw();
        return DXManager.FrameBuffer.GetPixel(rect.X + 4, rect.Bottom - 4);
    }
    var busy = BarPixel();
    CMain.Time += 310;
    bag.Process();
    Check(busy != BarPixel() && !Text().Contains("使用间隔"), "Cooldown overlay did not clear.");
    foreach (var first in new[] { A.Key.D1, A.Key.NumPad1 })
    {
        for (int i = 0; i < 6; i++)
        {
            Check(InventoryArt.Hotkey(i) == (i + 1).ToString(), "Wrong belt key badge.");
            var item = user.Inventory[i];
            var before = item.Count;
            Key(first + i);
            Check(belt.Grid[i].Locked && belt.Grid.Count(c => c.Locked) == 1, $"Wrong slot for {first + i}.");
            Used(item, true);
            bag.Process();
            Check(!belt.Grid[i].Locked && item.Count == before - 1, "Successful use did not decrement once.");
            if (i == 0) Check(Text().Contains($"× {item.Count}"), "Stale count after use.");
            CMain.Time += 310;
        }
    }

    Hover(bag.Grid[0]);
    Check(Text().Contains("耐久") && Text().Contains("2~10") && Text().Contains("(+2)") &&
          Text().Contains("装备"), "Equipment stats or action missing.");
    sword.CurrentDura = 3_000;
    bag.Process();
    Check(Text().Contains("25%"), "Updated durability missing.");
    Hover(bag.Grid[1]);
    Check(Text().Contains("立即恢复") && Text().Contains("HP +18") && Text().Contains("MP +12"), "Instant potion.");
    var right = new MouseEventArgs(MouseButtons.Right, 1, CMain.MPoint.X, CMain.MPoint.Y, 0);
    bag.Grid[1].OnMouseClick(right);
    Check(bag.Grid[1].Locked && instant.Count == 9, "Right-click did not use the item.");
    Used(instant, true);
    CMain.Time += 310;
    bag.Grid[1].OnMouseDoubleClick(new MouseEventArgs(MouseButtons.Left, 2, right.X, right.Y, 0));
    Check(bag.Grid[1].Locked && instant.Count == 8, "Double-click did not use the item.");
    Used(instant, true);
    CMain.Time += 310;

    Settings.Language = "English";
    GameLanguage.LoadClientLanguage(Path.Combine(AppContext.BaseDirectory, "Localization", "English.json"), updateFile: false);
    Hover(belt.Grid[1]);
    Check(Text().Contains("Over time") && Text().Contains("right-click to use"), "English potion hint.");
    Hover(bag.Grid[0]);
    Check(Text().Contains("Durability left") && Text().Contains("right-click to equip"), "English equipment hint.");
    belt.Flip();
    belt.Draw();
    Check(belt.Grid[^1].DisplayRectangle.Bottom < Settings.ScreenHeight && belt.Grid[^1].Location.Y > belt.Grid[0].Location.Y,
        "Vertical belt layout.");
    var binding = CMain.InputKeys.Keylist.Single(b => b.function == KeybindOptions.Belt2);
    binding.Key = Keys.W;
    Check(InventoryArt.Hotkey(1) == "W", "Rebound key badge.");
    belt.Draw();
    if (library) Check(belt.Key[1].Text == "W" && !belt.Key[1].IsMouseOver(belt.Key[1].DisplayLocation), "Stale or clickable original key badge.");
    Hover(belt.Grid[1]);
    Check(Text().Contains("[ W ]"), "Rebound key hint.");
    GameScene.Observing = true;
    bag.ToggleDeleteMode(true);
    bag.PromptDelete(belt.Grid[1]);
    bag.Process();
    Check(Text().Contains("Spectating") && !bag.DeleteMode && !scene.Controls.OfType<MirAmountBox>().Any(),
        "Spectator offered discard or use.");
    Key(A.Key.W);
    Check(!belt.Grid[1].Locked, "Spectator attempted to consume an item.");
    GameScene.Observing = false;
    Key(A.Key.D2);
    Check(!belt.Grid[1].Locked, "Unbound key still activates a slot.");
    Key(A.Key.W);
    Check(belt.Grid[1].Locked, "Rebound key did not activate its slot.");
    Used(user.Inventory[1], false);
    CMain.Time += 310;
    var pending = new UserItem(new ItemInfo { Index = 4, Name = "Elixir", Type = ItemType.Potion, Shape = 4 })
        { UniqueID = 15 };
    belt.Grid[3].Item = pending;
    Key(A.Key.D4);
    var dialog = scene.Controls.OfType<MirMessageBox>().Single();
    belt.Grid[3].Item = null;
    dialog.YesButton.InvokeMouseClick(EventArgs.Empty);
    Check(!belt.Grid[3].Locked && GameScene.UseItemTime <= CMain.Time, "Stale confirmation used a missing item.");
    belt.Grid[3].Item = pending;
    Key(A.Key.D4);
    scene.Controls.OfType<MirMessageBox>().Single().YesButton.InvokeMouseClick(EventArgs.Empty);
    Check(belt.Grid[3].Locked && GameScene.UseItemTime == CMain.Time + 100, "Confirmed elixir use was not locked.");
    Used(pending, true);
    Check(!belt.Grid[3].Locked && belt.Grid[3].Item == null, "Last elixir did not clear.");
    var scroll = new UserItem(new ItemInfo { Index = 5, Name = "Home", Type = ItemType.Scroll, Shape = 1 })
        { UniqueID = 18 };
    belt.Grid[4].Item = scroll;
    Hover(belt.Grid[4]);
    Check(Text().Contains("bind point"), "Missing scroll behaviour.");
    bag.ToggleDeleteMode(true);
    Hover(belt.Grid[0]);
    Check(Text().Contains("Click to discard"), "Missing discard warning.");
    bag.PromptDelete(belt.Grid[0]);
    var amount = scene.Controls.OfType<MirAmountBox>().Single();
    belt.Grid[0].Locked = true;
    amount.CloseButton.InvokeMouseClick(EventArgs.Empty);
    Check(!bag.DeleteMode && belt.Grid[0].Locked, "Closing discard cleared an unrelated lock.");
    belt.Grid[0].Locked = false;

    scene.CharacterDialog = new CharacterDialog(MirGridType.Equipment, user) { Parent = scene };
    scene.CharacterDialog.Show();
    scene.CharacterDialog.ShowCharacterPage();
    bag.Process();
    var worn = scene.CharacterDialog.Grid[(int)EquipmentSlot.Weapon];
    Hover(bag.Grid[0]);
    bag.Grid[0].Locked = worn.Locked = true;
    scene.ProcessPacket(new S.EquipItem { Grid = MirGridType.Inventory, UniqueID = sword.UniqueID,
        To = (int)EquipmentSlot.Weapon, Success = true });
    bag.Process();
    Check(scene.ItemLabel == null && worn.Item == sword, "Equipping left a stale hint.");
    Hover(worn);
    Check(Text().Contains("right-click to unequip"), "Missing equipped item action.");
    worn.UseItem();
    bag.Process();
    Check(worn.Locked && Text().Contains("Waiting for server"), "Missing removal feedback.");
    scene.ProcessPacket(new S.RemoveItem { Grid = MirGridType.Inventory, UniqueID = sword.UniqueID,
        To = user.BeltIdx, Success = true });
    bag.Process();
    Check(scene.ItemLabel == null && worn.Item == null && bag.Grid[0].Item == sword, "Stale equipped hint.");
    Hover(bag.Grid[0]);
    bag.ToggleDeleteMode(true);
    bag.Hide();
    bag.Process();
    Check(!bag.DeleteMode && scene.ItemLabel == null && GameScene.HoverItem == null, "Hiding bag left stale state.");
}

string initial = Environment.CurrentDirectory;
var profile = Directory.CreateTempSubdirectory("crystal-inventory-");
try
{
    Environment.CurrentDirectory = profile.FullName;
    if (library) InventoryLibraries.Write();
    Settings.Language = "Chinese";
    Settings.ScreenWidth = 1024;
    Settings.ScreenHeight = 768;
    GameLanguage.LoadClientLanguage(Path.Combine(AppContext.BaseDirectory, "Localization", "Chinese.json"), updateFile: false);
    DXManager.Create();
    MirScene.ActiveScene.Dispose();
    TestInventory();
    BagTabTests.Run(Check);
    StorageViewTests.Run(Check, library);
    StorageTransferTests.Run(Check);
    GuildTransferTests.Run(Check);
    EquipmentTests.Run(Check);
    GroundDropTests.Run(Check);
    Console.WriteLine($"PASS MacInventory ({checks} checks)");
}
finally
{
    DXManager.Dispose();
    Environment.CurrentDirectory = initial;
    profile.Delete(true);
}
