// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Server.MirNetwork;

if (args.Length != 1) throw new ArgumentException("MacGoodsSave <Jev>");
string database = Path.GetFullPath(args[0]);
string original = Environment.CurrentDirectory;
var temp = Directory.CreateTempSubdirectory("crystal-shop-test-");
string root = Path.Combine(temp.FullName, "accounts");
string adb = Path.Combine(root, "Server.MirADB");
string meta = Path.Combine(root, "save.json");
try
{
    Environment.CurrentDirectory = temp.FullName;
    Packet.IsServer = true;
    Settings.Load();
    File.Copy(Path.Combine(database, "Server.MirDB"), Envir.DatabasePath);
    foreach (string file in new[] { "0.map", "1.map", "2.map", "3.map", "4.map", "11.map" })
        File.Copy(Path.Combine(database, "Maps", file), Path.Combine(Settings.MapPath, file));
    var world = Envir.Main;
    Check(world.LoadDB(), "Jev load");
    var map = new Map(world.MapInfoList.Single(m => m.FileName == "0"));
    world.MapList.Add(map);

    NPCInfo Merchant(int x, int y)
    {
        var info = world.NPCInfoList.Single(n => n.MapIndex == map.Info.Index && n.Location.X == x && n.Location.Y == y);
        info.FileName = info.FileName.Replace('\\', '/');
        string relative = info.FileName + ".txt";
        Check(!Path.IsPathRooted(relative) && !relative.Split('/').Contains(".."), "Invalid merchant path");
        string copy = Path.Combine(Settings.NPCPath, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.Copy(Path.Combine(database, "Envir", "NPCs", relative), copy);
        return info;
    }

    NPCObject Open(NPCInfo info)
    {
        var npc = new NPCObject(info) { CurrentMap = map };
        map.NPCs.Add(npc);
        Check(NPCScript.Get(npc.ScriptID).Goods.Count > 0, $"Missing goods in {info.FileName}");
        return npc;
    }

    LocalSave Restart()
    {
        world.Objects.Clear();
        world.NPCs.Clear();
        world.GuildList.Clear();
        world.Guilds.Clear();
        if (Directory.Exists(Settings.GuildPath)) Directory.Delete(Settings.GuildPath, true);
        world.Scripts.Clear();
        map.NPCs.Clear();
        File.Delete(Envir.AccountPath);
        if (Directory.Exists(Settings.GoodsPath)) Directory.Delete(Settings.GoodsPath, true);
        Directory.CreateDirectory(Settings.GoodsPath);
        var save = new LocalSave(root, database, true);
        try
        {
            Check(save.Restore(), "Missing save");
            world.LoadAccounts();
            world.LoadGuilds();
            return save;
        }
        catch { save.Dispose(); throw; }
    }

    var first = Merchant(288, 608);
    var second = Merchant(291, 610);
    var potion = world.ItemInfoList.First(i => i.Type == ItemType.Potion && i.StackSize >= 3 && i.Price > 0);
    var candle = world.ItemInfoList.Single(i => i.Name == "Candle");
    var account = new AccountInfo
    {
        AccountID = "ShopTest", Index = ++world.NextAccountID, Gold = 100000, CreationDate = DateTime.Now
    };
    var spawn = map.Info.SafeZones.First(s => s.StartPoint).Location;
    account.Characters.Add(new CharacterInfo
    {
        Index = ++world.NextCharacterID, Name = "商店测试", AccountInfo = account, Heroes = new HeroInfo[1],
        CreationIP = "127.0.0.1", CreationDate = DateTime.Now, LastLoginDate = DateTime.Now,
        LastLogoutDate = DateTime.Now, Level = 1, CurrentMapIndex = map.Info.Index, CurrentLocation = spawn,
        BindMapIndex = map.Info.Index, BindLocation = spawn
    });
    world.AccountList.Add(account);
    var stack = new UserItem(potion) { UniqueID = ++world.NextUserItemID, Count = 3 };
    var other = world.CreateFreshItem(candle);
    var pending = new UserItem(potion) { UniqueID = ++world.NextUserItemID, BuybackExpiryDate = DateTime.Now };

    void Settle(NPCObject npc, UserItem item)
    {
        npc.BuyBack["商店测试"] = [item];
        npc.ProcessGoods(true);
        Check(npc.UsedGoods.Single() == item && npc.BuyBack.Count == 0, "NPC did not settle stock");
    }

    void Verify(NPCObject npc, UserItem item, int quantity)
    {
        Check(npc.UsedGoods.Count == 1, $"Expected one settled stack after restart, got {npc.UsedGoods.Count}");
        var restored = npc.UsedGoods.Single();
        Check(npc.BuyBack.Count == 0 && restored.UniqueID == item.UniqueID &&
              restored.Info == item.Info && restored.Count == quantity, $"Wrong stock at NPC {npc.Info.Index}");
    }

    void Buy(NPCObject npc, ushort quantity)
    {
        // CheckItem requires a connection's item cache. No socket or server is started.
        var connection = (MirConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirConnection));
        connection.Observers = [];
        var stock = npc.UsedGoods.Single();
        connection.SentItemInfo = [stock.Info];
        var buyer = new PlayerObject
        {
            Account = world.AccountList.Single(), Info = world.AccountList.Single().Characters.Single(),
            NPCPage = new NPCPage(NPCScript.BuyUsedKey), NPCObjectID = npc.ObjectID, Connection = connection
        };
        uint gold = buyer.Account.Gold;
        NPCScript.Get(npc.ScriptID).Buy(buyer, stock.UniqueID, quantity);
        Check(buyer.Account.Gold < gold && npc.NeedSave, "Actual second-hand purchase failed");
    }

    int Owned() => world.AccountList.Single().Characters.Single().Inventory
        .Where(i => i?.Info == potion).Sum(i => i.Count);

    using (var save = new LocalSave(root, database, true))
    {
        Check(!save.Restore(), "Expected empty save");
        save.Commit(world.SerializeAccounts());
        account.Gold--;
        save.Commit(world.SerializeAccounts());
    }
    var oldAccount = File.ReadAllBytes(adb);
    var legacy = JsonNode.Parse(File.ReadAllBytes(meta))!.AsObject();
    Check(legacy["Format"]!.GetValue<int>() == 1, "Empty shop should preserve legacy format");
    legacy.Remove("Goods");
    legacy.Remove("PreviousGoods");
    File.WriteAllText(meta, legacy.ToJsonString());
    using (var save = Restart())
    {
        byte[] before = File.ReadAllBytes(adb);
        var npc = Open(first);
        Settle(npc, stack);
        Settle(Open(second), other);
        npc.BuyBack["商店测试"] = [pending];
        save.Commit(world.SerializeAccounts());
        Check(npc.BuyBack.Single().Value.Single() == pending, "Checkpoint modified private buyback");
        Check(before.SequenceEqual(File.ReadAllBytes(adb)), "Goods-only save changed account bytes");
    }
    // A v1 save can already have a previous generation when the first merchant settles.
    byte[] upgraded = File.ReadAllBytes(adb);
    File.Copy(adb + ".bak", adb, overwrite: true);
    using (Restart())
        Check(Open(first).UsedGoods.Count == 0 && Open(second).UsedGoods.Count == 0,
            "Older roster inherited newer stock during migration");
    File.WriteAllBytes(adb, upgraded);
    using (var save = Restart())
    {
        var npc = Open(first);
        Verify(npc, stack, 3);
        Check(JsonNode.Parse(File.ReadAllBytes(meta))!["Format"]!.GetValue<int>() == 3, "Expected goods format");
        Console.WriteLine("PASS v1 save, settled stack and unexpired private buyback isolation");
        Buy(npc, 1);
        Check(Owned() == 1 && npc.UsedGoods.Single().Count == 2, "Partial purchase changed the wrong quantity");
        save.Commit(world.SerializeAccounts());
    }
    using (var save = Restart())
    {
        var npc = Open(first);
        Verify(npc, stack, 2);
        Check(Owned() == 1, "Partial purchase lost after restart");
        Buy(npc, 2);
        Check(Owned() == 3 && npc.UsedGoods.Count == 0, "Second purchase did not clear the stack");
        save.Commit(world.SerializeAccounts());
    }
    using (Restart())
    {
        Check(Open(first).UsedGoods.Count == 0 && Owned() == 3, "Sold-out stack reappeared");
        Verify(Open(second), other, 1);
    }
    Console.WriteLine("PASS partial sale, sell-out and unopened merchant retained");

    byte[] good = File.ReadAllBytes(meta);
    byte[] current = File.ReadAllBytes(adb);
    void Reject(Action<JsonNode> damage)
    {
        var manifest = JsonNode.Parse(good)!;
        damage(manifest);
        string broken = manifest.ToJsonString();
        File.WriteAllText(meta, broken);
        try
        {
            using var save = Restart();
            throw new InvalidOperationException("Accepted damaged goods snapshot");
        }
        catch (InvalidDataException)
        {
            Check(!File.Exists(Envir.AccountPath) && !Directory.EnumerateFiles(Settings.GoodsPath).Any() &&
                  File.ReadAllText(meta) == broken && current.SequenceEqual(File.ReadAllBytes(adb)),
                  "Damaged goods snapshot partially restored or overwritten");
        }
        File.WriteAllBytes(meta, good);
    }
    Reject(m => m["Goods"]!["Files"]![second.Index.ToString()] = "AA==");
    Reject(m => m["Goods"]!["Hash"] = "invalid");
    Reject(m => m["Goods"] = m["PreviousGoods"]!.DeepClone());
    Reject(m => m["Goods"] = null);
    Reject(m => m["PreviousGoods"] = null);
    Console.WriteLine("PASS damaged and mismatched goods rejected before restore");

    File.Copy(adb + ".bak", adb, overwrite: true);
    using (Restart())
    {
        Verify(Open(first), stack, 2);
        Verify(Open(second), other, 1);
        Check(Owned() == 1, "Backup inventory and shop stock do not match");
    }
    Console.WriteLine("PASS paired backup restores one purchased and two unsold items");
    File.WriteAllBytes(adb, current);
    using (var save = Restart())
    {
        var npc = Open(second);
        Verify(npc, other, 1);
        Buy(npc, 1);
        Check(npc.UsedGoods.Count == 0, "Last merchant not emptied");
        save.Commit(world.SerializeAccounts());
    }
    using (Restart())
    {
        var empty = JsonNode.Parse(File.ReadAllBytes(meta))!;
        Check(empty["Format"]!.GetValue<int>() == 3 && empty["Goods"]!["Files"]!.AsObject().Count == 0,
            "Expected explicit empty goods snapshot");
        Check(Open(first).UsedGoods.Count == 0 && Open(second).UsedGoods.Count == 0 &&
            world.AccountList.Single().Characters.Single().Inventory.Any(i => i?.UniqueID == other.UniqueID),
            "The last purchased item did not remain exclusively in inventory");
    }
    Console.WriteLine("PASS all shops sold out and explicit empty snapshot preserved");

    // Upgrade a guild save without rotating MirADB when only the shop changes.
    File.WriteAllBytes(adb, oldAccount);
    File.WriteAllText(meta, legacy.ToJsonString());
    using (var save = Restart())
    {
        var member = world.AccountList.Single().Characters.Single();
        var guild = new GuildInfo(new PlayerObject { Info = member }, "山海") { GuildIndex = ++world.NextGuildID };
        member.GuildIndex = guild.GuildIndex;
        guild.Notice.Add("原公告");
        world.GuildList.Add(guild);
        save.Commit(world.SerializeAccounts());
    }
    var v2 = JsonNode.Parse(File.ReadAllBytes(meta))!.AsObject();
    Check(v2["Format"]!.GetValue<int>() == 2, "Expected guild-only save");
    v2.Remove("Goods");
    v2.Remove("PreviousGoods");
    File.WriteAllText(meta, v2.ToJsonString());
    using (var save = Restart())
    {
        Settle(Open(first), stack);
        save.Commit(world.SerializeAccounts());
    }
    using (var save = Restart())
    {
        Check(world.Guilds.Single().Info.Notice.Single() == "原公告", "Guild lost in upgrade");
        Verify(Open(first), stack, 3);
        world.Guilds.Single().Info.Notice[0] = "新公告";
        save.Commit(world.SerializeAccounts());
    }
    using (Restart())
    {
        Check(world.Guilds.Single().Info.Notice.Single() == "新公告", "Lost guild-only edit");
        Verify(Open(first), stack, 3);
    }
    Console.WriteLine("PASS v2 guild migration and guild-only edit with unchanged stock");
}
finally
{
    Environment.CurrentDirectory = original;
    temp.Delete(recursive: true);
}

static void Check(bool success, string message)
{
    if (!success) throw new InvalidDataException(message);
}
