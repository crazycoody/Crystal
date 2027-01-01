// SPDX-License-Identifier: MIT
using Client.MirScenes;

namespace Client.Platform.Graphics;

internal static class JevText
{
    internal static string ItemName(UserItem item) => item.Count > 1 ?
        $"{Translate(item.Info.FriendlyName)} ({item.Count})" : Translate(item.Info.FriendlyName);

    // Localize only the label. Combat and quest matching use the original server name.
    internal static string MonsterName(string name) => !ChineseJev ? name : name switch
    {
        "Hen" => "鸡", "Deer" => "鹿", "Sheep" => "羊", "Wolf" => "狼",
        "Scarecrow" => "稻草人", "RakingCat" => "钉耙猫", "HookingCat" => "多钩猫",
        "Oma" => "半兽人", "OmaFighter" => "半兽战士", "OmaWarrior" => "半兽勇士",
        "CannibalPlant" => "食人花", "ForestYeti" => "森林雪人", "SpittingSpider" => "毒蜘蛛",
        "RedSnake" => "红蛇", "TigerSnake" => "虎蛇", "BugBat" => "蝙蝠虫",
        "CaveBat" => "洞穴蝙蝠", "Scorpion" => "蝎子", "SandWorm" => "沙虫",
        "Guard" => "卫兵", "ArcherGuard" => "弓箭守卫", "Royal_Guard" => "皇家卫兵",
        "ChestnutTree" => "栗树", "EbonyTree" => "乌木", "CherryTree" => "樱树",
        "LargeMushroom" => "大蘑菇", "Quartz" => "练习木桩",
        _ => name
    };

    internal static string NpcName(string raw)
    {
        string display = raw.Replace("_", "  ·  ");
        return Translate(display);
    }

    private static bool ChineseJev => Program.Local && Settings.Language == "Chinese" &&
        Program.Database != null &&
        string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(Program.Database)), "Jev", StringComparison.OrdinalIgnoreCase);

    // Translate the display copy only. A different script, price, item or action
    // must pass through unchanged, even when it resembles a known sentence.
    internal static string Translate(string line)
    {
        if (!ChineseJev) return line;
        if (line != null && line.StartsWith("Hello ",StringComparison.Ordinal) &&
            GameScene.User is { } user && line == $"Hello {user.Name}, Are you a beginner in this game?")
            return $"你好，{user.Name}。第一次来边界村吗？";
        return line switch
        {
            "BugShell" => "虫壳",
            "Merchant  ·  Clara" => "杂货商  ·  克拉拉",
            "Merchant  ·  Betty" => "杂货商  ·  贝蒂",
            "Merchant  ·  Alice" => "杂货商  ·  爱丽丝",
            "Merchant  ·  Ruben" => "杂货商  ·  鲁本",
            "Merchant  ·  Scott" => "杂货商  ·  斯科特",
            "  ·  Shinsu(Jude)" => "神兽  ·  裘德",
            "Examiner  ·  Tony" => "考官  ·  托尼",
            "WiseFisherman  ·  Albert" => "渔翁  ·  艾伯特",
            "CraftsLady  ·  Alice" => "工匠  ·  艾丽丝",
            "StableGirl  ·  Mary" => "马厩  ·  玛丽",
            "BichonWall  ·  Board" => "比奇城  ·  公告板",
            "Sailor  ·  Rupert" => "水手  ·  鲁珀特",
            "Teleport  ·  Harrison" => "传送员  ·  哈里森",
            "Teleport  ·  Kyle" => "传送员  ·  凯尔",
            "Merchant  ·  Sarah" => "杂货商  ·  莎拉",
            "Solider  ·  Richard" => "士兵  ·  理查德",
            "Master  ·  Joffrey" => "大师  ·  乔弗里",
            "Assistant  ·  Julie" => "助手  ·  朱莉",
            "Premium  ·  Elijah" => "贵宾服务  ·  伊莱贾",
            "Commander  ·  Luke" => "指挥官  ·  卢克",
            "Merchant  ·  John" => "杂货商  ·  约翰",
            "MaterialDealer  ·  Reece" => "材料商  ·  里斯",
            "MaterialDealer  ·  Jeffery" => "材料商  ·  杰弗里",
            "Merchant  ·  Bull" => "杂货商  ·  布尔",
            "Merchant  ·  Whitney" => "杂货商  ·  惠特尼",
            "Alchemist  ·  Samuel" => "炼金师  ·  塞缪尔",
            "Blacksmith  ·  Bill" => "铁匠  ·  比尔",
            "InnKeeper  ·  Anthony" => "仓库管理员  ·  安东尼",
            "Hello traveller. How can i help you?" => "旅人，想存取物品还是收发包裹？",
            "<Access/@Storage> Storage" => "<打开仓库/@Storage>",
            "<Exchange/@mbind> Stuff" => "<兑换金条/@mbind>",
            "<Purchase/@Buy>" => "<购买/@Buy>",
            "<Send/@SendParcel> Parcel" => "<寄送包裹/@SendParcel>",
            "<Collect/@CollectParcel> Parcels" => "<领取包裹/@CollectParcel>",
            "What item do you want to store or withdraw?" => "你想存入或取出哪件物品？",
            "InnKeeper  ·  Brittney" => "客栈老板  ·  布兰妮",
            "MirGuide  ·  Peter" => "向导  ·  彼得",
            "Lottery  ·  Eddie" => "彩票商  ·  埃迪",
            "TrustMerchant  ·  James" => "寄售商  ·  詹姆斯",
            "Master  ·  Wa" => "大师  ·  瓦",
            "HighPriest  ·  Jude" => "大祭司  ·  裘德",
            "HighAssassin  ·  Cloud" => "刺客导师  ·  克劳德",
            "Captain  ·  Jerald" => "队长  ·  杰拉德",
            "GTMerchant  ·  Jamie" => "行会商人  ·  杰米",
            "Transport  ·  Edwin" => "传送员  ·  埃德温",
            "Teleport  ·  Sigmund" => "传送员  ·  西格蒙德",
            "Teleport  ·  Denzel" => "传送员  ·  丹泽尔",
            "Teleport  ·  Jason" => "传送员  ·  杰森",
            "Teleport  ·  Gilbert" => "传送员  ·  吉尔伯特",
            "Transport  ·  Chandler" => "传送员  ·  钱德勒",
            "Hello traveller, How may I help you?" => "旅人，欢迎光临！需要点什么？",
            "I see you're holding: {No Torch/CORAL}" => "火把  {未装备/CORAL}",
            "I see you're holding: {No Amulet/CORAL}" => "护身符  {未装备/CORAL}",
            "<View/@BuySell> Store." or "<View/@BuySell> Store. " => "<查看商店/@BuySell>",
            "<Ask/@Ask> about Item." => "<打听物品/@Ask>",
            "What Item would you like to buy or sell?" => "你想买卖哪件物品？",
            "Which item would you like to Buy or Sell?" => "你想买卖哪件物品？",
            "These are the items still available to purchase back." => "这些物品还可以回购。",
            "<BuyBack/@BuyBack>" or "<Buy Back/@BuyBack>" => "<回购物品/@BuyBack>",
            "<Back/@Main>" => "<返回/@Main>",
            "<Back/@main>" => "<返回/@main>",
            "<Close/@exit>" => "<关闭/@exit>",
            "<Exit/@Exit>" => "<离开/@Exit>",
            "Hello i'm Gilbert, the wandering warrior." => "你好，我是游侠吉尔伯特。",
            "Hello I'm Edwin, the wandering warrior." => "你好，我是游侠埃德温。",
            "Hello i'm Sigmund, the wandering warrior." => "你好，我是游侠西格蒙德。",
            "Hello I'm Denzel, the wandering warrior." => "你好，我是游侠丹泽尔。",
            "Hello I'm Jason, the wandering warrior." => "你好，我是游侠杰森。",
            "Hello I'm Chandler, the wandering warrior." => "你好，我是游侠钱德勒。",
            "I transport men and goods to other places fast and safe." or
            "I transport men and goods to other places fast and safe. " => "我护送旅客和货物，走得快，也走得稳。",
            "Just pay the fee then ill escort you to anywhere." or
            "Just pay the fee then I'll escort you to anywhere." => "付了路费，我就能送你去别处。",
            "So what do you say?" => "要出发吗？",
            "I'll use this <Service/@tele>" => "<选择目的地/@tele>",
            "Maybe next <Time/@exit>" or "Maybe next <Time/@exit> " => "<下次再说/@exit>",
            "Which place would you like to go?" => "你想去哪里？",
            "My service fee is 2000 gold." => "每次传送收取 2000 金币。",
            "Sorry you do not have enough gold." => "你的金币不够支付路费。",
            "<<BorderVillage/@Border>>" => "<<边界村/@Border>>",
            "<<BichonWall/@BichonWall>>" => "<<比奇城/@BichonWall>>",
            "<<SerpentValley/@Serpent>>" => "<<毒蛇山谷/@Serpent>>",
            "<<MudWall/@MudWall>>" => "<<土城/@MudWall>>",
            "<<TaoistSchool/@TaoVillage>>" => "<<道馆/@TaoVillage>>",
            "<<CastleGi-Ryoong/@CastleGi>>" => "<<基龙城/@CastleGi>>",
            "<<WoomyonCamp/@Camp>>" => "<<沃玛营地/@Camp>>",
            "Assistant  ·  Jane" => "助手  ·  简",
            "CraftsLady  ·  Jude" => "工匠  ·  朱迪",
            "Blacksmith  ·  Smith" => "铁匠  ·  史密斯",
            "BorderVillage  ·  Board" => "边界村  ·  公告板",
            "Please press ('H') to bring up the help menu." => "按 H 可以查看帮助。",
            "I am craft lady, specialized in the creation of new items." => "我是工匠，擅长制作各种物品。",
            "I have been sent here to check the living conditions of people." => "我受人之托，来这里看看大家过得怎样。",
            "Unfortunately, it seems that many people are still suffering from" => "可惜，村里还有不少人日子艰难。",
            "poverty. So, I would like to help them with my making skills." => "我想靠自己的手艺帮他们一把。",
            "If you also want anything to be made, you may as well ask me." => "你有什么需要制作的，也可以来找我。",
            "<Crafting/@Craft>" => "<制作物品/@Craft>",
            "MeatStore" => "肉铺", "MedicineRoom" => "药房", "Library" => "藏书阁",
            "BeautySaloon" => "美容坊", "Inn" => "客栈", "2FofInn" => "客栈二楼",
            "WeaponStore" => "武器铺", "AccessoryStore" => "首饰铺", "DrapersStore" => "布庄",
            "Tavern" => "酒馆", "Kitchen" => "厨房", "PrivateHouse" => "民居",
            "Academy" => "学堂", "ContestGround" => "比武场", "B1ContestGround" => "比武场地下一层",
            "Prison" => "牢房", "BorderRestaurant" => "边界饭馆", "B1Residence" => "地下居所",
            "Warehouse" => "仓库", "MageHouse" => "法师小屋", "S_ValleyTavern" => "蛇谷酒馆",
            "Blacksmith" => "铁匠铺", "DraperyStore" => "布庄", "Mill" => "磨坊",
            "InnerWall" => "内城墙", "WaitingRoom" => "等候室", "ArchersHideout" => "弓手隐居处",
            "GroceryStore" => "杂货铺",
            "ReagentStore" => "药材铺",
            "AngledStoneTombEntrance" => "石墓入口",
            "BichonProvince" => "比奇省",
            "WoomyonWoods(S)" => "沃玛森林南部",
            "SerpentValley" => "毒蛇山谷",
            "MongchonProvince" => "盟重省",
            "CastleGi-Ryoong" => "基龙城",
            "WoomyonWoods(N)" => "沃玛森林北部 · 道馆",
            "Assistant's Request" => "助手的委托",
            "Meet the Taoist Instructor" => "拜访道士导师",
            "Welcome to {Border Village/Yellow} Young traveller." => "年轻的旅人，欢迎来到{边界村/Yellow}。",
            "Before you get started with your journey" => "在你启程之前，",
            "would you please do me a quick favour?" or "would you please do me a quick favour? " => "能帮我一个忙吗？",
            "Transport {CannibalLeaves/LightSteelBlue} to {CraftLady/LimeGreen}" => "把{食人花叶/LightSteelBlue}送给{工匠朱迪/LimeGreen}。",
            "Deliver Leaves to CraftsLady" => "将花叶交给工匠朱迪",
            "(HP)DrugSmall" => "小瓶金创药",
            "(MP)DrugSmall" => "小瓶魔法药",
            "(HP)DrugMedium" => "中瓶金创药",
            "(MP)DrugMedium" => "中瓶魔法药",
            "Candle" => "蜡烛",
            "Torch" => "火把",
            "RandomTeleport" => "随机传送卷",
            "DungeonEscape" => "地牢逃脱卷",
            "TownTeleport" => "回城卷",
            "Amulet" => "护身符",
            "CannibalLeaves" => "食人花叶",
            _ => line
        };
    }
}
