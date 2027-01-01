// SPDX-License-Identifier: MIT
using Client;
using Client.MirGraphics;
using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using Client.Platform.Graphics;
using SkiaSharp;
using System.Drawing;
using S = ServerPackets;

static class GroundDropTests
{
    internal static void Run(Action<bool,string> check)
    {
        Settings.Language = "Chinese";
        GameScene.Observing = false;
        GameScene.User = new UserObject(370) { Name = "Scout" };
        using var scene = new GameScene();
        MirScene.ActiveScene = scene;
        scene.MapControl = new MapControl { Parent = scene, M2CellInfo = new CellInfo[5,1], Width = 5, Height = 1 };
        for (int x = 0; x < 5; x++) scene.MapControl.M2CellInfo[x,0] = new CellInfo();

        var blade = new ItemInfo { Image = 660, Type = ItemType.Weapon, Name = "OakSword" };
        GameScene.ItemInfoList.Add(blade);
        ItemObject Item(uint id, int x, string name, ushort image)
        {
            var item = new ItemObject(id);
            item.Load(new S.ObjectItem { ObjectID = id, Location = new Point(x,0), Image = image, Name = name, NameColour = Color.White });
            return item;
        }
        var gold = new ItemObject(371);
        gold.Load(new S.ObjectGold { ObjectID = 371, Location = Point.Empty, Gold = 1500 });
        var tonic = Item(372, 1, "(HP)DrugSmall (2)", 14);
        var sword = Item(373, 2, blade.Name, blade.Image);
        var chest = Item(374, 3, "Unknown", 63000);
        var drops = new[] { gold, tonic, sword, chest };
        var image = DXManager.FrameBuffer;
        image.Erase(SKColors.Transparent);
        foreach (var drop in drops)
        {
            drop.Process();
            drop.Draw();
            var pos = MapControl.ToMouseLocation(drop.CurrentLocation);
            check(drop.Size is { Width: > 0 and <= 48, Height: > 0 and <= 32 }, "Invalid floor icon bounds");
            check(image.GetPixel(pos.X + 24, pos.Y + 16).Alpha != 0, "Empty center on ground drop");
            MapControl.MouseLocation = pos.Add(new Point(24,16));
            check(drop.MouseOver(MapControl.MouseLocation), "Ground drop changed original map hit test");
            drop.DrawName(0);
            check(drop.NameLabel != null && drop.NameLabel.Size.Width > 0, "Missing hovered item label");
        }
        check(tonic.Name == "(HP)DrugSmall (2)" && tonic.NameLabel.Text.EndsWith("×2"), "Amount or packet data changed");
        check(gold.DrawFrame == 116 && gold.NameLabel.Text.Contains("1,500"), "Lost gold amount or frame");
        check(GroundDropArt.PickupHint(false) == "左键拾取" && GroundDropArt.PickupHint(true).Contains("Tab"), "Incorrect pickup action");
        GameScene.Observing = true;
        check(GroundDropArt.PickupHint(true) == null, "Spectators cannot pick up drops");
        GameScene.Observing = false;
        var second = Item(375, 1, "(MP)DrugSmall", 15);
        second.Process();
        MapControl.MouseLocation = Point.Empty;
        tonic.DrawName();
        check(tonic.NameLabel.Text.EndsWith("+1") && GroundDropArt.Caption(second, second.Name, null) == null,
            "Collapse only the idle stack caption");
        MapControl.MouseLocation = MapControl.ToMouseLocation(tonic.CurrentLocation);
        check(GroundDropArt.Caption(sword, sword.Name, null) == null, "Adjacent labels should yield to the hovered pile");
        tonic.DrawName(0);
        second.DrawName(-tonic.NameLabel.Size.Height);
        check(!second.NameLabel.DisplayRectangle.IntersectsWith(tonic.NameLabel.DisplayRectangle),
            "Hovered stack captions overlap");
        GameScene.ItemInfoList.Remove(blade);
    }
}
