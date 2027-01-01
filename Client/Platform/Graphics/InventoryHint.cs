// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using static Client.Platform.Graphics.DialogArt;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MacInventory")]

namespace Client.Platform.Graphics;

// Preserve Crystal's stat, socket, requirement, binding and story labels.
// Keep action prompts scoped to the player's own items and visible personal storage.
internal sealed class InventoryHint : MirControl
{
    private readonly MirItemCell cell;
    private readonly UserItem item;
    private readonly ushort count, durability, maximum;
    private readonly List<int> dividers = [];
    private readonly bool equipment;
    private bool preview;
    private MirLabel action;
    private static string L(string zh, string en) => Settings.Language == "Chinese" ? zh : en;

    internal static MirItemCell FindCell(GameScene scene, UserItem item)
    {
        if (GameScene.User is not { } user || item == null) return null;
        int index = Array.IndexOf(user.Inventory, item);
        if (index >= 0)
        {
            if (index < user.BeltIdx) return scene.BeltDialog.Grid[index];
            int slot = index - user.BeltIdx;
            return (uint)slot < scene.InventoryDialog.Grid.Length ? scene.InventoryDialog.Grid[slot] : null;
        }
        if (scene.StorageDialog is { Visible: true } storage)
        {
            int stored = Array.IndexOf(GameScene.Storage, item);
            if ((uint)stored < storage.Grid.Length && storage.Grid[stored].Visible)
                return storage.Grid[stored];
        }
        if (scene.CharacterDialog?.Grid is not { } gear) return null;
        int worn = Array.IndexOf(user.Equipment, item);
        return (uint)worn < gear.Length ? gear[worn] : null;
    }

    internal InventoryHint(MirItemCell cell, UserItem item)
    {
        this.cell = cell;
        this.item = item;
        count = item.Count;
        durability = item.CurrentDura;
        maximum = item.MaxDura;
        NotControl = true;
        equipment = item.Info.Type is ItemType.Weapon or ItemType.Armour or ItemType.Helmet or ItemType.Necklace
            or ItemType.Bracelet or ItemType.Ring or ItemType.Amulet or ItemType.Belt or ItemType.Boots
            or ItemType.Stone or ItemType.Torch or ItemType.Mount;
    }

    internal bool IsRecovery => item.Info is { Type: ItemType.Potion, Shape: 0 or 1 };

    internal static bool UsesTimer(ItemType type) => type is ItemType.Potion or ItemType.Scroll or ItemType.Book
        or ItemType.Food or ItemType.Script or ItemType.Pets or ItemType.Transform or ItemType.Deco
        or ItemType.MonsterSpawn or ItemType.SealedHero;

    private string EffectText()
    {
        var info = item.Info;
        if (IsRecovery)
        {
            var values = new List<string>();
            if (info.Stats[Stat.HP] > 0) values.Add($"HP +{info.Stats[Stat.HP]}");
            if (info.Stats[Stat.MP] > 0) values.Add($"MP +{info.Stats[Stat.MP]}");
            if (values.Count == 0) return null;
            var mode = info.Shape == 0 ? L("持续恢复", "Over time") : L("立即恢复", "Instant");
            return mode + "   " + string.Join("   ", values);
        }
        if (info.Type == ItemType.Scroll)
            return info.Shape switch
            {
                0 => L("尝试脱离当前区域", "Attempt to escape this area"),
                1 => L("传送至绑定地点", "Return to your bind point"),
                2 => L("随机传送", "Random teleport"),
                3 => L("尝试提升武器幸运值", "Try to improve weapon luck"),
                4 => L("修理当前武器", "Repair the equipped weapon"),
                _ => null
            };
        if (equipment && maximum > 0)
            return L("剩余耐久  ", "Durability left  ") + (100d * durability / maximum).ToString("0.#") + "%";
        return null;
    }

    private string ActionText()
    {
        if (GameScene.Observing) return L("观战中", "Spectating");
        if (cell.Locked) return L("等待服务器确认", "Waiting for server");
        if (GameScene.Scene.InventoryDialog.DeleteMode)
        {
            if (cell.GridType == MirGridType.Inventory && item.RentalInformation is { BindingFlags: not BindMode.None })
                return L("租借物品不能丢弃  ·  右键取消", "Rental locked  ·  Right-click to cancel");
            return cell.GridType == MirGridType.Inventory
                ? L("单击丢弃  ·  右键取消", "Click to discard  ·  Right-click to cancel")
                : L("右键取消丢弃模式", "Right-click to cancel discard mode");
        }
        if (GameScene.SelectedCell == cell) return L("选择放置位置", "Select a destination");
        if (cell.GridType == MirGridType.Storage)
        {
            if (GameScene.SelectedCell?.GridType is MirGridType.Inventory or MirGridType.Equipment)
                return L("单击存入仓库", "Click to deposit");
            if (GameScene.SelectedCell?.GridType == MirGridType.Storage)
                return L("单击移至此处", "Click to move here");
            if (equipment && !GameScene.User.Fishing && (!GameScene.User.RidingMount || item.Info.Type == ItemType.Torch))
                return L("点选后放入背包取回  ·  右键装备", "Move to bag to withdraw  ·  Right-click to equip");
            return L("单击选择，再点背包格取回", "Click, then click a bag slot to withdraw");
        }
        if (cell.GridType == MirGridType.Inventory && GameScene.SelectedCell?.GridType == MirGridType.Storage)
            return L("单击取回仓库物品", "Click to withdraw");
        if (GameScene.User.Fishing) return L("请先结束钓鱼", "Stop fishing first");
        if (GameScene.User.RidingMount && item.Info.Type is not (ItemType.Scroll or ItemType.Potion or ItemType.Torch))
            return L("请先下马", "Dismount first");
        if (cell.GridType == MirGridType.Equipment)
            return Array.IndexOf(GameScene.User.Inventory, null) < 0
                ? L("背包和腰带已满，无法卸下", "Bag and belt full. Cannot unequip.")
                : L("双击或右键卸下", "Double-click or right-click to unequip");
        if (UsesTimer(item.Info.Type) && CMain.Time < GameScene.UseItemTime)
            return L("使用间隔  ", "Use delay  ") + ((GameScene.UseItemTime - CMain.Time + 99) / 100 * .1).ToString("0.0") + " s";
        if (!equipment && !UsesTimer(item.Info.Type)) return L("单击移动", "Click to move");
        string use = equipment ? L("双击或右键装备", "Double-click or right-click to equip")
            : L("双击或右键使用", "Double-click or right-click to use");
        if (cell.Parent is not BeltDialog) return use;
        string key = InventoryArt.Hotkey(cell.ItemSlot);
        return key.Length == 0 ? use : $"[ {key} ]   {use}";
    }

    internal void Arrange(MirControl[] outlines)
    {
        var name = Controls.OfType<MirLabel>().First();
        var title = item.Info.FriendlyName;
        if (title.Length > 0) name.Text = name.Text.Replace(title, JevText.Translate(title));
        if (item.Info.StackSize > 1) name.Text += $"   × {item.Count}";
        name.Font = new Font(Settings.FontName, 11f, FontStyle.Bold);
        if (item.Info.Grade == ItemGrade.None) name.ForeColour = Color.FromArgb(unchecked((int)Gold));
        foreach (var line in Controls.OfType<MirLabel>())
        {
            line.OutLine = false;
            line.Location = line.Location.Add(9, line == name ? 6 : 12);
        }
        foreach (var outline in outlines)
        {
            if (outline == null) continue;
            outline.Visible = false;
            dividers.Add(outline.Size.Height + 12);
        }
        Size = new Size(Math.Max(282, Math.Max(name.Size.Width + 26, Size.Width + 18)), Size.Height + 18);
        preview = !Libraries.Items.HasImages && name.Size.Width + 80 < Size.Width && dividers.Count > 0 && dividers[0] >= 48 &&
            DialogArt.Icon(item.Image) != null;
        if (EffectText() is { } effect) AddLine(effect, Ice);
        action = AddLine(ActionText(), Muted);
        // A server reply can rebuild the hint after GameScene positioned it this frame.
        Location = CMain.MPoint.Add(28, 28);
    }

    private MirLabel AddLine(string text, uint color)
    {
        var label = new MirLabel
        {
            AutoSize = true, NotControl = true, OutLine = false,
            Location = new Point(12, Size.Height), Parent = this,
            Text = text, Font = new Font(Settings.FontName, 9f),
            ForeColour = Color.FromArgb(unchecked((int)color))
        };
        Size = new Size(Math.Max(Size.Width, label.Size.Width + 24), Size.Height + label.Size.Height + 8);
        return label;
    }

    internal void Refresh()
    {
        var scene = GameScene.Scene;
        if (cell.IsDisposed || !cell.Visible || cell.Item != item || count != item.Count ||
            durability != item.CurrentDura || maximum != item.MaxDura)
        {
            scene.DisposeItemLabel();
            GameScene.HoverItem = null;
            if (!cell.IsDisposed && cell.Visible && MouseControl == cell) scene.CreateItemLabel(cell.Item);
            return;
        }
        var text = ActionText();
        if (action.Text == text) return;
        action.Text = text;
        if (action.Size.Width + 24 > Size.Width)
            Size = new Size(action.Size.Width + 24, Size.Height);
    }

    public override Point DisplayLocation
    {
        get
        {
            var p = base.DisplayLocation;
            if (action == null || Size.IsEmpty) return p;
            var source = cell.DisplayRectangle;
            p.X = Math.Clamp(p.X, 0, Math.Max(0, Settings.ScreenWidth - Size.Width));
            p.Y = Math.Clamp(p.Y, 0, Math.Max(0, Settings.ScreenHeight - Size.Height));
            if (new Rectangle(p, Size).IntersectsWith(source))
            {
                if (source.Left >= Size.Width + 10) p.X = source.Left - Size.Width - 10;
                else if (source.Right + Size.Width + 10 <= Settings.ScreenWidth) p.X = source.Right + 10;
                else if (source.Top >= Size.Height + 10) p.Y = source.Top - Size.Height - 10;
                else if (source.Bottom + Size.Height + 10 <= Settings.ScreenHeight) p.Y = source.Bottom + 10;
            }
            return p;
        }
    }

    protected internal override void DrawControl()
    {
        Panel(this);
        var p = DisplayLocation;
        foreach (int y in dividers) Box(p.X + 11, p.Y + y, Size.Width - 22, 1, Edge);
        if (preview)
        {
            Box(p.X + Size.Width - 53, p.Y + 9, 40, 40, Well);
            DialogArt.Cursor(item.Image, new Point(p.X + Size.Width - 33, p.Y + 29));
        }
    }
}
