// SPDX-License-Identifier: MIT
using System.Drawing;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.Platform.Input;
using SkiaSharp;
using S = ServerPackets;

int checks = 0;
void Check(bool ok, string reason)
{
    if (!ok) throw new InvalidOperationException(reason);
    checks++;
}

void Click(MirControl control)
{
    var r = control.DisplayRectangle;
    CMain.MPoint = new Point(r.Left + r.Width / 2, r.Top + r.Height / 2);
    Check(r.Width > 0 && r.Height > 0 && control.IsMouseOver(CMain.MPoint), "Missing hit area for " + control);
    control.OnMouseClick(new MouseEventArgs(MouseButtons.Left, 1, CMain.MPoint.X, CMain.MPoint.Y, 0));
}

void TestShop(int width, int height)
{
    Settings.ScreenWidth = width;
    Settings.ScreenHeight = height;
    DXManager.Resize(width, height);
    GameScene.Gold = 100;
    GameScene.User = new UserObject { PearlCount = 44 };
    using var scene = new GameScene();
    MirScene.ActiveScene = scene;
    scene.NPCDialog.Location = new Point(16, 14);
    scene.NPCDialog.Size = new Size(Math.Min(width - 404, 610), 198);
    scene.NPCDialog.Visible = true;
    var shop = scene.NPCGoodsDialog;
    var variants = scene.NPCSubGoodsDialog;

    var stock = Enumerable.Range(1, 17).Select(i =>
    {
        var info = new ItemInfo { Index = i, Name = "药水", Image = (ushort)i, Price = 10, StackSize = 99 };
        GameScene.ItemInfoList.Add(info);
        return new UserItem(info) { UniqueID = (ulong)i, IsShopItem = true };
    }).ToList();
    var extra = stock[0].Clone();
    extra.UniqueID = 123;
    extra.Count = 2;
    extra.IsShopItem = false;
    stock.Add(extra);

    void Goods(List<UserItem> items) =>
        scene.ProcessPacket(new S.NPCGoods { List = items, Rate = 1.25f, Type = PanelType.Buy });

    Goods(stock);
    shop.Draw();
    var r = shop.DisplayRectangle;
    Check(r.Top == 220 && r.Bottom <= height && r.Right < width - 372, "NPC and bag clearance.");
    Check(DXManager.FrameBuffer.GetPixel(r.Left + 6, r.Top + 10).Alpha > 150, "Shop panel not drawn.");
    Check(shop.DisplayGoods.Count == 17 && shop.Cells[0].MultipleAvailable, "Variant grouping.");
    Check(!shop.BuyButton.Enabled && !shop.UpButton.Enabled && shop.DownButton.Enabled, "Initial button state.");
    Check(shop.Cells[0].NameLabel.Text == "药水" && shop.Cells[0].PriceLabel.Text.Contains("12"), "Name and NPC price.");
    Check(shop.Cells.All(cell => r.Contains(cell.DisplayRectangle)), "Goods row exceeds panel.");

    Click(shop.DownButton);
    Check(shop.StartIndex == 1 && shop.Cells[0].Item == stock[1] && !shop.Cells[0].MultipleAvailable, "Down arrow.");
    shop.Cells[3].OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, 0, 0, 120));
    Check(shop.StartIndex == 0 && shop.Cells[0].MultipleAvailable, "Mouse wheel.");
    var thumb = shop.PositionBar;
    CMain.MPoint = thumb.DisplayLocation;
    var press = new MouseEventArgs(MouseButtons.Left, 1, CMain.MPoint.X, CMain.MPoint.Y, 0);
    thumb.OnMouseDown(press);
    CMain.MPoint = new Point(r.Right, r.Bottom + 20);
    thumb.OnMouseMove(press);
    thumb.OnMouseUp(press);
    Check(shop.StartIndex == 9 && shop.Cells[^1].Item == stock[16] && !shop.DownButton.Enabled, "Scrollbar drag to end.");

    Goods(stock);
    Click(shop.Cells[0]);
    Click(shop.BuyButton);
    variants.Draw();
    Check(variants.Visible && variants.DisplayGoods.Count == 2, "Open variants.");
    Check(variants.DisplayRectangle.Right < width - 372 && (width < 934 || !variants.DisplayRectangle.IntersectsWith(r)),
        "Variant panel overlap.");
    Click(variants.Cells[1]);
    Check(variants.SelectedItem == extra, "Variant selection.");
    Click(variants.BuyButton);
    var order = scene.Controls.OfType<MirAmountBox>().Single();
    Check(order.MaxAmount == 2 && order.Amount == 2, "Used goods quantity limited to available stock.");
    Click(order.CancelButton);
    Click(variants.CloseButton);
    Check(!variants.Visible && shop.Visible, "Return to main list.");

    Click(shop.Cells[1]);
    Click(shop.BuyButton);
    order = scene.Controls.OfType<MirAmountBox>().Single();
    Check(order.MaxAmount == 8 && stock[1].Count == 1, "Gold and rate cap without mutating stock.");
    Click(order.CancelButton);

    scene.ProcessPacket(new S.NPCPearlGoods { List = [stock[1]], Type = PanelType.Buy, Rate = 1.1f });
    shop.Draw();
    Check(shop.StartIndex == 0 && shop.SelectedItem == null && !shop.PositionBar.Visible && !shop.BuyButton.Enabled,
        "Changing shops retained the old selection.");
    Check(shop.Cells[1].Item == null && !shop.Cells[1].Visible, "Stale row after stock replacement.");
    Check(shop.Cells[0].PriceLabel.Text.EndsWith("珍珠"), "Pearl shop currency.");
    shop.Cells[0].InvokeMouseDoubleClick(EventArgs.Empty);
    order = scene.Controls.OfType<MirAmountBox>().Single();
    Check(order.MaxAmount == 4 && stock[1].Count == 1, "Pearl cap must use the pearl balance.");
    Click(order.CancelButton);

    GameScene.User.PearlCount = 0;
    Click(shop.BuyButton);
    Check(!scene.Controls.OfType<MirAmountBox>().Any() && stock[1].Count == 1, "Insufficient pearls altered stock.");
    Goods([stock[1]]);
    Click(shop.Cells[0]);
    Array.Fill(GameScene.User.Inventory, stock[3].Clone());
    Click(shop.BuyButton);
    Check(!scene.Controls.OfType<MirAmountBox>().Any() && stock[1].Count == 1, "Full bag altered stock.");
    var partial = GameScene.User.Inventory[0] = stock[1].Clone();
    partial.Count = 97;
    Click(shop.BuyButton);
    order = scene.Controls.OfType<MirAmountBox>().Single();
    Check(order.MaxAmount == 2 && partial.Count == 97 && stock[1].Count == 1, "Partial stack capacity.");
    Click(order.CancelButton);

    Array.Clear(GameScene.User.Inventory);
    var source = scene.InventoryDialog.Grid[0];
    source.Item = stock[1].Clone();
    source.Item.Count = 3;
    scene.ProcessPacket(new S.NPCSell());
    var sell = scene.NPCDropDialog;
    sell.Draw();
    Check(sell.Visible && sell.PType == PanelType.Sell &&
        !sell.DisplayRectangle.IntersectsWith(scene.InventoryDialog.DisplayRectangle) &&
        !sell.DisplayRectangle.IntersectsWith(shop.DisplayRectangle), "Sell panel overlaps merchandise or bag");
    Check(sell.DisplayRectangle.Contains(sell.ItemCell.DisplayRectangle) &&
        sell.DisplayRectangle.Contains(sell.ConfirmButton.DisplayRectangle), "Missing sale controls");
    GameScene.SelectedCell = source;
    Click(sell.ItemCell);
    sell.Draw();
    Check(source.Locked && sell.ItemCell.Item == source.Item && sell.InfoLabel.Text.Contains("15"), "Sale quote");
    Click(sell.ItemCell);
    Check(!source.Locked && sell.ItemCell.Item == null && source.Item.Count == 3, "Releasing a sale must not consume the item");
    GameScene.SelectedCell = source;
    Click(sell.ItemCell);
    sell.Hide();
    Check(!source.Locked && sell.ItemCell.Item == null && GameScene.SelectedCell == null, "Closing a sale releases its lock");
    Goods([]);
    shop.Draw();
    Check(shop.Cells.All(c => !c.Visible && c.Item == null) && !shop.BuyButton.Enabled, "Empty shop.");
    Click(shop.CloseButton);
    Check(!shop.Visible, "Close main list.");
    GameScene.ItemInfoList.Clear();
}

var initial = Environment.CurrentDirectory;
var profile = Directory.CreateTempSubdirectory("crystal-shop-");
try
{
    Environment.CurrentDirectory = profile.FullName;
    Settings.Language = "Chinese";
    GameLanguage.LoadClientLanguage(Path.Combine(AppContext.BaseDirectory, "Localization", "Chinese.json"), updateFile: false);
    MirScene.ActiveScene.Dispose();
    TestShop(1024, 768);
    TestShop(800, 600);
    Console.WriteLine($"PASS MacShop ({checks} checks)");
}
finally
{
    DXManager.Dispose();
    Environment.CurrentDirectory = initial;
    profile.Delete(true);
}
