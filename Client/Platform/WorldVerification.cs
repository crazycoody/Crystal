using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using S = ServerPackets;

namespace Client;

// Observe real responses after GameScene has applied them. No synthetic packets
// or direct calls to NPCScript, inventory mutation, or map loading.
public partial class CMain
{
    private uint goldBefore, paid, earned, quoted;
    private ulong soldId;
    private int transitions, routeIndex;
    private static readonly (string Destination, string File, Point Position, string ReturnNpc, string Frame)[] Routes =
    [
        ("@Serpent","2",new(500,485),"Chandler","valley"),
        ("@MudWall","3",new(361,342),"Edwin","mud-wall"),
        ("@TaoVillage","11",new(163,337),"Sigmund","school"),
        ("@CastleGi","4",new(264,257),"Denzel","castle"),
        ("@BichonWall","0",new(296,222),"Jason","bichon-wall"),
        ("@Camp","1",new(315,82),null,"camp")
    ];
    private string receivedMap;
    private UserItem purchase;
    private bool sold;
    private MirItemCell acquired;

    private void ObserveWorld(Packet packet)
    {
        switch (packet)
        {
            case S.NPCResponse page:
                Console.WriteLine("NPC " + string.Join(" ",page.Page));
                break;
            case S.NPCGoods goods:
                Console.WriteLine($"STOCK {goods.Type} {goods.List.Count} rate={goods.Rate}");
                break;
            case S.LoseGold debit:
                paid += debit.Gold;
                Console.WriteLine($"DEBIT {debit.Gold}");
                break;
            case S.GainedGold credit:
                earned += credit.Gold;
                Console.WriteLine($"CREDIT {credit.Gold}");
                break;
            case S.GainedItem gained:
                purchase = gained.Item;
                Console.WriteLine($"ITEM {purchase.FriendlyName} id={purchase.UniqueID}");
                break;
            case S.SellItem sale:
                sold = sale.Success && sale.UniqueID == soldId && sale.Count == 2;
                Console.WriteLine($"SOLD {sale.Success} id={sale.UniqueID} quantity={sale.Count}");
                break;
            case S.ChangeQuest change:
                Console.WriteLine($"QUEST {change.QuestState} {change.Quest.Id} complete={change.Quest.Completed}");
                break;
            case S.GainedQuestItem carry:
                Console.WriteLine($"CARRY {carry.Item.FriendlyName}");
                break;
            case S.GainExperience xp:
                Console.WriteLine($"XP {xp.Amount}");
                break;
            case S.MapChanged map:
                transitions++;
                receivedMap = map.FileName;
                Console.WriteLine($"MAP_CHANGED {map.FileName} {map.Title} {map.Location}");
                break;
        }
    }

    private void VerifyWorld(GameScene scene, UserObject me, Action<MirControl> click,
        Action<int,int> hover, Action<int> advance)
    {
        var npc = scene.NPCDialog;
        var shop = scene.NPCGoodsDialog;
        var variant = scene.NPCSubGoodsDialog;
        var sell = scene.NPCDropDialog;
        var map = scene.MapControl;
        bool used = Program.VerifySession == "buy-used";
        bool travel = Expected == MirClass.Archer;
        bool returning = (routeIndex & 1) != 0;
        var route = Routes[Program.VerifySession == "cave" ? 1 : routeIndex/2];
        string person = !travel ? "Ruben" : returning ? route.ReturnNpc : "Gilbert";

        bool SelectLink(string key)
        {
            if (!npc.Visible) return false;
            var link = npc.TextButtons.Cast<MirControl>().Concat(npc.BigButtons)
                .FirstOrDefault(b => b.Visible && string.Equals(NPCDialog.ActionFor(b),key,StringComparison.OrdinalIgnoreCase));
            if (link == null) return false;
            click(link);
            return true;
        }

        switch (step)
        {
            case 30:
                var merchant = MapControl.ObjectsList.OfType<NPCObject>()
                    .FirstOrDefault(o => o.Name.Contains(person,StringComparison.OrdinalIgnoreCase));
                if (merchant == null) return;
                if (routeIndex == 0) goldBefore = GameScene.Gold;
                hover(merchant.CurrentLocation.X-me.CurrentLocation.X,merchant.CurrentLocation.Y-me.CurrentLocation.Y);
                advance(140);
                break;
            case 31:
                if (MapObject.MouseObject is not NPCObject hovered ||
                    !hovered.Name.Contains(person,StringComparison.OrdinalIgnoreCase)) return;
                CMain_MouseDown(this,pointer);
                ReleasePointer(pointer);
                advance(300);
                break;
            case 32:
                if (!npc.Visible) return;
                if (routeIndex < 2) Snapshot(person);
                if (travel)
                {
                    if (SelectLink("@tele")) advance(300);
                    break;
                }
                click(npc.HelpButton);
                step = 44;
                next = Time + 230;
                break;
            case 44:
                if (!scene.HelpDialog.Visible || scene.HelpDialog.CurrentPage.ImageID != 10) return;
                Snapshot("help");
                click(scene.HelpDialog.NextButton);
                advance(175);
                break;
            case 45:
                if (scene.HelpDialog.CurrentPage.ImageID != 11) return;
                click(scene.HelpDialog.PreviousButton);
                advance(175);
                break;
            case 46:
                if (scene.HelpDialog.CurrentPage.ImageID != 10) return;
                click(scene.HelpDialog.CloseButton);
                advance(175);
                break;
            case 47:
                if (scene.HelpDialog.Visible || !SelectLink("@BuySell")) return;
                Console.WriteLine("HELP_PASS purchase / sell / purchase");
                step = 33;
                next = Time + 320;
                break;
            case 33 when travel:
                if (!npc.BigButtons.Any()) return;
                if (routeIndex < 2) Snapshot(returning ? "return-routes" : "routes");
                if (SelectLink(returning ? "@Border" : route.Destination)) advance(750);
                break;
            case 34 when travel:
                if (transitions != routeIndex+1 || paid != transitions * 2000 || GameScene.Gold != goldBefore-paid) return;
                string file = returning ? "0" : route.File;
                Point destination = returning ? new Point(289,617) : route.Position;
                if (receivedMap != file || Path.GetFileNameWithoutExtension(map.FileName) != file ||
                    !File.Exists(map.FileName) || me.CurrentLocation != destination || me.MapLocation != destination ||
                    map.Width <= destination.X || map.Height <= destination.Y || npc.Visible ||
                    !MapControl.ObjectsList.Contains(me)) return;
                if (!returning || routeIndex == 1) Snapshot(returning ? "return" : route.Frame);
                Console.WriteLine($"ARRIVED {file} {map.Title} {map.Width}x{map.Height} at {destination}");
                if (Program.VerifySession == "cave")
                {
                    step = 1;
                    next = Time + 400;
                    break;
                }
                routeIndex++;
                if (route.ReturnNpc == null)
                {
                    Console.WriteLine($"TRAVEL_PASS destinations={Routes.Length} transfers={transitions} gold={goldBefore}->{GameScene.Gold}");
                    Passed(me);
                }
                else
                {
                    step = 30;
                    next = Time + 200;
                }
                break;
            case 33:
                if (!shop.Visible || !sell.Visible || !scene.InventoryDialog.Visible || sell.PType != PanelType.Sell) return;
                if (Program.VerifySession == "return-used")
                {
                    var owned = me.Inventory.Single(i => i?.Info.Name == "(MP)DrugSmall");
                    if (owned.Count != 2 || shop.Goods.Any(i => !i.IsShopItem) ||
                        !shop.Goods.Any(i => i.Info.Name == owned.Info.Name))
                        throw new InvalidOperationException("Sold-out stock returned or shop list missing.");
                    Console.WriteLine($"USED_RESTORE_PASS id={owned.UniqueID} count={owned.Count} gold={GameScene.Gold}");
                    Passed(me);
                    break;
                }
                Snapshot("store");
                var row = shop.Cells.FirstOrDefault(c => c.Visible && c.Item?.Info.Name == "(MP)DrugSmall");
                if (row == null) return;
                click(row);
                advance(160);
                break;
            case 34:
                if (shop.SelectedItem == null) return;
                click(shop.BuyButton);
                advance(180);
                break;
            case 35:
                if (!variant.Visible) return;
                Snapshot("variants");
                var pack = variant.Cells.FirstOrDefault(c => c.Visible && c.Item?.Count == (used ? 2 : 5) &&
                    c.Item.IsShopItem != used);
                if (used && pack == null) throw new InvalidOperationException("Sold stack missing from used goods.");
                if (pack == null) return;
                click(pack);
                advance(160);
                break;
            case 36:
                if (variant.SelectedItem?.Count != (used ? 2 : 5)) return;
                if (used) soldId = variant.SelectedItem.UniqueID;
                click(variant.BuyButton);
                advance(200);
                break;
            case 37:
                if (scene.Controls.OfType<MirAmountBox>().LastOrDefault() is not { } quantity) return;
                if (quantity.Amount != (used ? 2 : 5) || used && quantity.MaxAmount != 2) throw new InvalidOperationException("Wrong purchase default");
                quantity.InputTextBox.Text = "0";
                if (quantity.OKButton.Visible) throw new InvalidOperationException("Zero quantity accepted");
                quantity.InputTextBox.Text = "2";
                advance(180);
                break;
            case 38:
                var box = scene.Controls.OfType<MirAmountBox>().Last();
                if (box.Amount != 2 || !box.OKButton.Visible || variant.SelectedItem.Count != (used ? 2 : 5)) return;
                var quote = variant.SelectedItem.Clone();
                quote.Count = 2;
                quoted = (uint)(quote.Price() * (double)GameScene.NPCRate);
                Snapshot("quantity");
                click(box.OKButton);
                advance(350);
                break;
            case 39:
                if (purchase?.Info.Name != "(MP)DrugSmall" || purchase.Count != 2 || paid == 0 ||
                    paid != quoted || GameScene.Gold != goldBefore - paid) return;
                acquired = scene.InventoryDialog.GetCell(purchase.UniqueID) ?? scene.BeltDialog.GetCell(purchase.UniqueID);
                if (acquired?.Item?.Count != 2) return;
                if (used)
                {
                    if (purchase.UniqueID != soldId || acquired.Item.UniqueID != soldId)
                        throw new InvalidOperationException("Used goods identity changed.");
                    if (shop.Goods.Any(i => !i.IsShopItem)) return;
                    Console.WriteLine($"USED_PURCHASE_PASS id={soldId} count={purchase.Count} debit={paid} gold={GameScene.Gold}");
                    Passed(me);
                    break;
                }
                soldId = acquired.Item.UniqueID;
                quoted = acquired.Item.Price()/2;
                Snapshot("bought");
                click(acquired);
                advance(150);
                break;
            case 40:
                if (GameScene.SelectedCell != acquired) return;
                click(sell.ItemCell);
                advance(180);
                break;
            case 41:
                if (!acquired.Locked || sell.ItemCell.Item?.UniqueID != soldId || GameScene.SelectedCell != null) return;
                Snapshot("sell");
                click(sell.ConfirmButton);
                advance(350);
                break;
            case 42:
                if (!sold || earned == 0 || earned != quoted || GameScene.Gold != goldBefore - paid + earned ||
                    acquired.Locked || acquired.Item != null || me.Inventory.Any(i => i?.UniqueID == soldId)) return;
                Snapshot("sold");
                click(npc.CloseButton);
                advance(180);
                break;
            case 43:
                if (npc.Visible || sell.Visible || shop.Visible || variant.Visible) return;
                Console.WriteLine($"TRADE_PASS 2x MP drug debit={paid} credit={earned} balance={GameScene.Gold}");
                Passed(me);
                break;
        }
    }
}
