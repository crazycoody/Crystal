// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using static Client.Platform.Graphics.DialogArt;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MacShop")]

namespace Client.Platform.Graphics;

// Use the same rows, scroll controls and click handlers as the Lib-backed shop.
internal static class ShopArt
{
    private static string L(string zh, string en) => Settings.Language == "Chinese" ? zh : en;

    internal static void ShowTotal(MirAmountBox box, UserItem item, bool pearls)
    {
        var order = item.Clone();
        var name = JevText.Translate(item.Info.FriendlyName);
        string currency = pearls ? L("珍珠","pearls") : L("金币","gold");
        box.BeforeDraw += (_,_) =>
        {
            if (!box.OKButton.Visible) return;
            var p = box.DisplayLocation;
            order.Count = (ushort)box.Amount;
            uint cost = (uint)Math.Clamp(MirGoodsCell.Quote(order),0,uint.MaxValue);
            if (name.Length <= 15) Label(name,p.X+204,p.Y+36,14,Muted);
            Label($"× {order.Count}     {cost:N0} {currency}",p.X+303,p.Y+141,14,Gold,true);
        };
    }

    internal static void Attach(NPCGoodsDialog shop)
    {
        int available = Math.Min(610, Settings.ScreenWidth - 404);
        int width = available >= 530 ? (available - 10) / 2 : available;
        int pitch = Math.Clamp((Settings.ScreenHeight - 220 - 148) / 8, 32, 42);
        int height = pitch * shop.Cells.Length + 82;
        Setup(shop, width, height);
        // MirControl clamps drags using TrueSize, which otherwise still queries
        // the missing Lib frames even after AutoSize has been turned off.
        shop.Index = -1;
        shop.PositionBar.Index = shop.PositionBar.HoverIndex = shop.PositionBar.PressedIndex = -1;
        shop.BuyLabel.Visible = false;
        Button(shop.CloseButton, width - 35, 7, 25, 24, "×");
        Button(shop.BuyButton, width - 112, height - 37, 101, 28, L("购买", "Buy"), () => shop.BuyButton.Enabled);
        Button(shop.UpButton, width - 32, 38, 22, 22, "▲");
        Button(shop.DownButton, width - 32, height - 68, 22, 22, "▼");
        Button(shop.PositionBar, width - 32, 62, 22, 26, "≡");
        for (int i = 0; i < shop.Cells.Length; i++)
        {
            var cell = shop.Cells[i];
            cell.Location = new Point(10, 38 + i * pitch);
            cell.Size = new Size(width - 47, pitch - 2);
            cell.BeforeDraw += (_, _) => Row(shop, cell);
            var top = (cell.Size.Height - 30) / 2;
            Style(cell.NameLabel, top, 16, 10, Text);
            Style(cell.PriceLabel, top + 16, 14, 9, Gold);
            cell.CountLabel.Visible = false;

            void Style(MirLabel label, int y, int h, float size, uint color)
            {
                label.AutoSize = label.OutLine = false;
                label.Location = new Point(42, y);
                label.Size = new Size(cell.Size.Width - 87, h);
                label.Font = new Font(Settings.FontName, size);
                label.DrawFormat = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
                label.ForeColour = Color.FromArgb(unchecked((int)color));
            }
        }
        shop.BeforeDraw += (_, _) => Draw(shop);
    }

    internal static void Place(NPCGoodsDialog shop)
    {
        int x = 16;
        if (shop.PType == PanelType.BuySub && Settings.ScreenWidth - 404 >= 530) x += shop.Size.Width + 10;
        // On small viewports the variants cover the base list until closed.
        int y = GameScene.Scene.NPCDialog.DisplayRectangle.Bottom + 8;
        shop.Location = new Point(x, Math.Min(y, Settings.ScreenHeight - shop.Size.Height - 8));
    }

    internal static Rectangle Track(NPCGoodsDialog shop) =>
        new(shop.Size.Width - 32, 62, 22, shop.Size.Height - 132);

    private static void Draw(NPCGoodsDialog shop)
    {
        var r = shop.DisplayRectangle;
        Panel(shop);
        string title = shop.PType switch
        {
            PanelType.BuySub => L("商品明细", "Variants"),
            PanelType.Craft => L("制作清单", "Recipes"),
            _ => L("商店", "Shop")
        };
        Label(title, r.X + 14, r.Y + 25, 16, Gold);
        var wallet = shop.UsePearls ? L("珍珠 ", "Pearls ") + GameScene.User.PearlCount.ToString("N0") :
            L("金币 ", "Gold ") + GameScene.Gold.ToString("N0");
        Label(wallet, r.X + 94, r.Y + 24, 12, Muted);
        int count = shop.DisplayGoods.Count;
        int end = Math.Min(count, shop.StartIndex + shop.Cells.Length);
        if (count == 0) Label(L("暂无商品", "No items"), r.X + r.Width / 2, r.Y + r.Height / 2, 15, Muted, true);
        Label($"{(count == 0 ? 0 : shop.StartIndex + 1)} – {end}  /  {count}", r.X + 14, r.Bottom - 19, 13, Muted);
        var track = Track(shop);
        Box(r.X + track.X + 10, r.Y + track.Y, 2, track.Height, Edge);
    }

    private static void Row(NPCGoodsDialog shop, MirGoodsCell cell)
    {
        if (cell.Item == null) return;
        var r = cell.DisplayRectangle;
        bool selected = shop.SelectedItem == cell.Item;
        Box(r.X, r.Y, r.Width, r.Height, selected ? 0xff21494b : MirControl.MouseControl == cell ? 0xff1c3940 : Well);
        if (selected) Box(r.X + .5f, r.Y + .5f, r.Width - 1, r.Height - 1, Ice, 4, 1);
        Box(r.X + 2, r.Y + 2, 36, r.Height - 4, 0xff0a171d);
        var flags = cell.MultipleAvailable ? L("多款", "More") : cell.NewIcon.Visible ? L("旧货", "Used") : "";
        if (flags.Length > 0) Label(flags, r.Right - 24, r.Y + r.Height / 2 - 3, 11, Ice, true);
        if (cell.Item.Count > 1)
            Label(cell.CountLabel.Text, r.Right - 24, r.Y + r.Height / 2 + 11, 11, Gold, true);
    }

    internal static void Item(MirGoodsCell cell)
    {
        var r = cell.DisplayRectangle;
        int image = cell.Item.Image;
        var p = new Point(r.X + 20, r.Y + r.Height / 2);
        // Clip large original sprites to the icon well on compact screens.
        var canvas = DXManager.Device.Canvas;
        canvas.Save();
        try
        {
            canvas.ClipRect(new SkiaSharp.SKRect(r.X + 2, r.Y + 2, r.X + 38, r.Bottom - 2));
            var size = Libraries.Items.GetTrueSize(image);
            if (size.IsEmpty) DialogArt.Cursor(image, p);
            else Libraries.Items.Draw(image, p.X - size.Width / 2, p.Y - size.Height / 2);
        }
        finally { canvas.Restore(); }
    }
}
