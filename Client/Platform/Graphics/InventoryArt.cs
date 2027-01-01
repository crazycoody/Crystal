// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using static Client.Platform.Graphics.DialogArt;
using static System.Math;

namespace Client.Platform.Graphics;

internal static class InventoryArt
{
    private static string L(string zh, string en) => Settings.Language == "Chinese" ? zh : en;

    internal static void Attach(InventoryDialog bag, MirImageControl cursor)
    {
        foreach (var cell in bag.Grid) cell.AfterDraw += Feedback;
        bag.VisibleChanged += (_, _) =>
        {
            if (!bag.Visible && bag.DeleteMode) bag.ToggleDeleteMode(false);
        };
        if (bag.Library.HasImages) return;

        Setup(bag, 352, 329);
        Anchor(bag, () => new Point(Settings.ScreenWidth-372, Settings.ScreenHeight-421));
        Button(bag.CloseButton,313,10,26,24,"×");
        Button(bag.ItemButton,14,45,77,25,L("行囊","Items"), () => bag.Grid[0].Visible);
        Button(bag.ItemButton2,96,45,77,25,L("扩展","Extra"), () => bag.Grid[40].Visible);
        Button(bag.QuestButton,178,45,77,25,L("任务","Quest"), () => bag.QuestGrid[0].Visible);
        Button(bag.AddButton,260,45,78,25,L("＋ 扩容","+ Slots"));
        Button(bag.DelItemButton,281,289,57,26,L("丢弃","Drop"), () => bag.DeleteMode, Danger);
        bag.GoldLabel.Location = new Point(49,294);
        bag.GoldLabel.Size = new Size(98,19);
        bag.GoldLabel.Font = new Font(Settings.FontName, 9F);
        bag.GoldLabel.ForeColour = Color.FromArgb(unchecked((int)Gold));
        bag.WeightBar.Visible = bag.WeightLabel.Visible = false;
        foreach (var cell in bag.Grid.Concat(bag.QuestGrid))
        {
            int i = cell.GridType == MirGridType.Inventory ? cell.ItemSlot-6 : cell.ItemSlot;
            cell.Size = new Size(37,37);
            cell.BeforeDraw += (_, _) => Slot(cell);
            cell.Location = new Point(14 + i%8*41, 80 + i/8%5*41);
        }
        for (int i = 0; i < bag.LockBar.Length; i++)
        {
            var blocks = bag.LockBar[i];
            Setup(blocks,160,37);
            blocks.Location = new Point(14 + i%2*164,80 + i/2*41);
            blocks.BeforeDraw += (_, _) =>
            {
                var p = blocks.DisplayLocation;
                Box(p.X,p.Y,160,37,Well);
                Label(L("未解锁","Locked"),p.X+80,p.Y+23,12,Muted,true);
            };
        }
        Setup(cursor,42,22);
        cursor.BeforeDraw += (_, _) =>
        {
            Point p = cursor.DisplayLocation;
            Box(p.X,p.Y,42,22,Ink);
            Label(L("丢弃","Drop"),p.X+21,p.Y+15,12,Danger,true);
        };
        bag.BeforeDraw += (_, _) =>
        {
            Panel(bag);
            var p = bag.DisplayLocation;
            Label(L("背包","Bag"),p.X+15,p.Y+28,17,Gold);
            Label(bag.DeleteMode ? L("选择要丢弃的物品 · 右键取消","Click to drop · Right-click to cancel") :
                L("空位  ","Free  ") + bag.WeightLabel.Text, p.X+62,p.Y+27,12,bag.DeleteMode ? Danger : Muted);
            if (!bag.DeleteMode)
                Label(L("双击使用  ·  单击移动","Double-click to use"),p.X+165,p.Y+27,12,Muted);
            Label(L("金币","Gold"),p.X+15,p.Y+306,12,Gold);
            var user = GameScene.User;
            int load = user?.CurrentBagWeight ?? 0, total = user?.Stats?[Stat.BagWeight] ?? 0;
            Label(L("负重  ","Load  ") + $"{load} / {total}",p.X+148,p.Y+301,12,Muted);
            Box(p.X+148,p.Y+309,115,4,Edge,2);
            Box(p.X+148,p.Y+309,115*Clamp(load/(float)Max(1,total),0,1),4,load > total ? Danger : Ice,2);
        };
    }

    private static void Anchor(MirControl dialog, Func<Point> defaultPosition)
    {
        Size viewport = Size.Empty;
        void Reposition()
        {
            var current = new Size(Settings.ScreenWidth,Settings.ScreenHeight);
            if (current == viewport) return;
            viewport = current;
            Point p = defaultPosition();
            dialog.Location = new Point(Max(0,p.X),Max(0,p.Y));
        }
        Reposition();
        // The legacy NPC and trade dialogs reset bag coordinates to (0,0)
        // during scene setup. Re-anchor on first show, then retain user drags.
        dialog.BeforeShown += (_, _) => viewport = Size.Empty;
        dialog.VisibleChanged += (_, _) =>
        {
            if (dialog.Visible && dialog.Location.IsEmpty) viewport = Size.Empty;
        };
        dialog.BeforeDraw += (_, _) => Reposition();
        // Missing images have a TrueSize of zero in the legacy drag code.
        dialog.OnMoving += (_, _) => dialog.Location = new Point(
            Clamp(dialog.Location.X,0,Max(0,Settings.ScreenWidth-dialog.Size.Width)),
            Clamp(dialog.Location.Y,0,Max(0,Settings.ScreenHeight-dialog.Size.Height)));
    }

    internal static string Hotkey(int slot)
    {
        var option = KeybindOptions.Belt1 + slot * 2;
        string key = CMain.InputKeys.GetKey(option);
        if (key.Length == 0) key = CMain.InputKeys.GetKey(option + 1);
        return HelpArt.FormatKey(key);
    }

    private static string Badge(int slot) =>
        Hotkey(slot).Replace("Ctrl+", "C+").Replace("Alt+", "A+").Replace("Shift+", "S+").Replace("NumPad", "N");

    internal static void Feedback(object sender, EventArgs args)
    {
        var cell = (MirItemCell)sender;
        var r = cell.DisplayRectangle;
        if (cell.Locked)
        {
            Box(r.Right-10,r.Y+2,8,8,Ink);
            Box(r.Right-8,r.Y+4,4,4,Gold);
        }
        long remaining = GameScene.UseItemTime - CMain.Time;
        if (remaining <= 0 || cell.GridType != MirGridType.Inventory ||
            cell.Item?.Info is not { } info || !InventoryHint.UsesTimer(info.Type)) return;
        // Leave the original stack count in the bottom-right corner readable.
        int width = cell.Library.HasImages ? r.Width / 2 - 3 : r.Width - 4;
        Box(r.X+2,r.Bottom-5,width,3,Ink,1);
        Box(r.X+2,r.Bottom-5,width*Min(1,remaining/300f),3,Ice,1);
    }

    internal static void Attach(BeltDialog belt)
    {
        foreach (var cell in belt.Grid) cell.AfterDraw += Feedback;
        foreach (var key in belt.Key) key.NotControl = true;
        belt.BeforeDraw += (_, _) =>
        {
            belt.CloseButton.Hint = GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.CloseKey,
                HelpArt.Binding(KeybindOptions.Belt));
            if (!belt.Library.HasImages) return;
            for (int i = 0; i < belt.Key.Length; i++)
                SkillArt.FitLabel(belt.Key[i], Badge(i), belt.Key[i].Size.Width, belt.Key[i].Size.Height);
        };
        if (belt.Library.HasImages) return;

        Button(belt.CloseButton,0,0,19,19,"×");
        Button(belt.RotateButton,0,0,19,19,"↻");
        for (int i = 0; i < belt.Grid.Length; i++)
        {
            belt.Key[i].Visible = false;
            var slot = belt.Grid[i];
            slot.Size = new Size(36,36);
            slot.BeforeDraw += (_, _) => Slot(slot);
            slot.AfterDraw += (_, _) =>
            {
                var p = slot.DisplayLocation;
                var key = Badge(slot.ItemSlot);
                if (key.Length == 0) return;
                int width = Clamp(6 + key.Length * 7, 13, slot.Size.Width);
                Box(p.X-3,p.Y-5,width,14,Ink,3);
                Label(key,p.X-3+width*.5f,p.Y+6,key.Length > 4 ? 9 : 11,Gold,true,width-2);
            };
        }
        LayoutBelt(belt);
        Anchor(belt, () => BeltPosition(belt));
        belt.BeforeDraw += (_, _) => Panel(belt);
    }

    private static Point BeltPosition(BeltDialog belt) =>
        new(Max(0,Settings.ScreenWidth-belt.Size.Width-20),Max(0,Settings.ScreenHeight-belt.Size.Height-20));

    internal static void LayoutBelt(BeltDialog belt)
    {
        bool vertical = belt.Index != 1932;
        Setup(belt,vertical ? 56 : 270,vertical ? 270 : 56);
        belt.Location = BeltPosition(belt);
        for (int i = 0; i < belt.Grid.Length; i++)
        {
            int offset = 10 + i*39;
            belt.Grid[i].Location = vertical ? new Point(10,offset) : new Point(offset,10);
        }
        belt.RotateButton.Location = vertical ? new Point(7,244) : new Point(244,7);
        belt.CloseButton.Location = vertical ? new Point(30,244) : new Point(244,30);
    }
}
