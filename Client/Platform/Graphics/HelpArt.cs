// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes.Dialogs;
using K = Client.KeybindOptions;
using static Client.Platform.Graphics.DialogArt;

namespace Client.Platform.Graphics;

// Preserve the help book's original page IDs, translated lookup titles and
// controls. A valid Help.Lib page always takes precedence over a text guide.
internal static class HelpArt
{
    private const int Width = 716, Height = 536, Left = 184;
    private static string L(string zh,string en) => Settings.Language == "Chinese" ? zh : en;
    internal static string FormatKey(string raw)
    {
        string key = (raw ?? "").Replace(" + ","+");
        int start = key.LastIndexOf('+') + 1;
        if (key.Length == start + 2 && key[start] == 'D' && char.IsDigit(key[start+1]))
            return key.Remove(start,1);
        return key;
    }

    private static string Key(K option) => FormatKey(CMain.InputKeys.GetKey(option));

    internal static string Binding(K option)
    {
        var alternate = option switch
        {
            K.Inventory => K.Inventory2, K.Equipment => K.Equipment2, K.Skills => K.Skills2,
            K.Options => K.Options2, K.Belt1 => K.Belt1Alt, K.Belt2 => K.Belt2Alt, _ => option
        };
        var value = Key(option);
        if (alternate != option && Key(alternate) is { Length: > 0 } extra && extra != value)
            value = value.Length == 0 ? extra : value+" / "+extra;
        return value.Length == 0 ? L("未绑定","Unbound") : value;
    }

    internal static void Attach(HelpDialog d, MirImageControl heading)
    {
        Setup(d,Width,Height);
        heading.Visible = d.PageLabel.Visible = false;
        foreach (var page in d.Pages)
        {
            page.Location = new Point(Left,38);
            page.PageTitleLabel.Visible = false;
            if (page.Page == null) continue;
            page.Page.NotControl = true;
            foreach (var label in page.Page.Controls) label.Visible = false;
        }

        Size screen = Size.Empty;
        void Position()
        {
            var size = new Size(Settings.ScreenWidth,Settings.ScreenHeight);
            if (screen == size) return;
            screen = size;
            d.Location = new Point((screen.Width-Width)/2,(screen.Height-Height)/2);
        }
        Position();
        d.OnMoving += (_,_) => d.Location = new Point(
            Math.Clamp(d.Location.X,0,Math.Max(0,Settings.ScreenWidth-Width)),
            Math.Clamp(d.Location.Y,0,Math.Max(0,Settings.ScreenHeight-Height)));
        Button(d.CloseButton,672,12,28,26,"×");
        Button(d.PreviousButton,Left,488,102,32,L("上一页","Previous"));
        Button(d.NextButton,590,488,102,32,L("下一页","Next"));
        void Wheel(object sender,MouseEventArgs e)
        {
            if (e.Delta != 0) (e.Delta > 0 ? d.PreviousButton : d.NextButton).InvokeMouseClick(e);
        }
        d.MouseWheel += Wheel;
        d.NextButton.MouseWheel += Wheel;
        d.PreviousButton.MouseWheel += Wheel;
        (int start,string title)[] chapters =
        [
            (0,L("快捷键","Shortcuts")), (3,L("移动和战斗","Movement")),
            (7,L("技能和法力","Skills")), (10,L("聊天和组队","Social")),
            (12,L("商店和交易","Trade")), (18,L("角色属性","Attributes")),
            (24,L("任务","Quests")), (28,L("坐骑和生活","Mounts & tools")),
            (32,L("英雄","Heroes")), (37,L("行会增益","Guild buffs")),
            (40,L("装备觉醒","Awakening"))
        ];
        for (int i=0;i<chapters.Length;i++)
        {
            var (start,title) = chapters[i];
            int end = i+1 < chapters.Length ? chapters[i+1].start : d.Pages.Count;
            var link = new MirButton { Parent = d };
            Button(link,16,64+i*37,137,32,title,() => d.CurrentPageNumber >= start && d.CurrentPageNumber < end);
            link.Click += (_,_) => d.DisplayPage(start);
            link.MouseWheel += Wheel;
        }

        MirLabel Body(int y) => new()
        {
            Parent = d, NotControl = true, AutoSize = false, OutLine = false,
            Location = new Point(Left+52,y), Size = new Size(438,96),
            Font = new Font(Settings.FontName,11f),
            DrawFormat = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding,
            ForeColour = Color.FromArgb(unchecked((int)Text))
        };
        var first = Body(112);
        var second = Body(244);
        var related = new MirButton { Parent = d };
        Button(related,Left,380,508,50,"");
        related.MouseWheel += Wheel;
        related.Click += (_,_) =>
        {
            if (d.CurrentPage.ImageID >= 0) d.DisplayPage(Guide(d.CurrentPage.ImageID).Related+3);
        };
        related.AfterDraw += (_,_) =>
        {
            var p = related.DisplayLocation;
            Label(L("相关主题","Related"),p.X+16,p.Y+31,13,Muted);
            Label(Guide(Guide(d.CurrentPage.ImageID).Related).Title,p.X+118,p.Y+31,15,Ice);
            Label(">",p.X+483,p.Y+31,16,Ice,true);
        };
        d.BeforeDraw += (_,_) =>
        {
            Position();
            Panel(d);
            var p = d.DisplayLocation;
            Label(L("游戏帮助","Game help"),p.X+18,p.Y+33,18,Gold);
            Box(p.X+167,p.Y+14,1,Height-28,Edge,0);
            Box(p.X+Left,p.Y+51,508,1,Edge,0);
            Box(p.X+Left,p.Y+472,508,1,Edge,0);
            Label(Binding(K.Help)+"   "+L("打开或关闭","Toggle help"),p.X+19,p.Y+509,12,Muted);
            Label(d.PageLabel.Text,p.X+438,p.Y+509,14,Gold,true);
            var page = d.CurrentPage;
            int id = page.ImageID;
            bool guide = id >= 0 && Libraries.Help.GetSize(id).IsEmpty;
            first.Visible = second.Visible = related.Visible = guide;
            if (page.Page is ShortcutInfoPage keys)
            {
                DrawKeys(p,keys);
                return;
            }
            if (!guide)
            {
                Label(page.Title,p.X+Left,p.Y+33,17,Ice);
                return;
            }
            var topic = Guide(id);
            Label(topic.Title,p.X+Left,p.Y+33,17,Ice);
            for (int i=0;i<2;i++)
            {
                int y = p.Y+92+i*132;
                Box(p.X+Left,y,508,118,Well,7);
                Label($"0{i+1}",p.X+Left+15,y+34,14,Gold);
            }
            first.Text = topic.First;
            second.Text = topic.Second;
        };
    }

    internal static string Shortcut(K option)
    {
        if (option != K.Bar1Skill1) return Binding(option);
        string[] keys = Enumerable.Range(0,8).Select(j => Binding(K.Bar1Skill1+j)).ToArray();
        return keys.SequenceEqual(Enumerable.Range(1,8).Select(j => "F"+j)) ? "F1 – F8" : string.Join(" ",keys);
    }

    private static void DrawKeys(Point p,ShortcutInfoPage page)
    {
        string title = page switch
        {
            ShortcutPage1 => L("常用按键","General shortcuts"),
            ShortcutPage2 => L("战斗与地图按键","Combat and map shortcuts"),
            _ => L("聊天指令","Chat commands")
        };
        int x = p.X+Left;
        Label(title,x,p.Y+33,17,Ice);
        foreach (var (entry,i) in page.Entries.Select((entry,i) => (entry,i)))
        {
            int y = p.Y+64+i*22;
            if (i%2 == 0) Box(x,y,508,22,Well);
            string shortcut = entry.Binding is K option ? Shortcut(option) : entry.Shortcut;
            string description = entry.Information;
            if (Settings.Language == "Chinese")
            {
                if (entry.Binding is K binding) description = ChineseBinding(binding);
                else if (page is ShortcutPage2) (shortcut,description) = ("Ctrl + 右键","查看其他玩家的装备");
                else (shortcut,description) = i switch
                {
                    0 => ("/名字 消息","私聊，名字和消息之间留一个空格"),
                    1 => ("!消息","喊话，受等级与冷却时间限制"),
                    _ => ("!~消息","向行会成员发言")
                };
            }
            Fit(shortcut,x+8,y+15,159,Gold);
            Fit(description,x+179,y+15,323,Text);
        }
        if (page is ShortcutPage3)
        {
            Label("!!",x+8,p.Y+145,13,Gold);
            Label(L("向队伍成员发言","Send a message to your group"),x+179,p.Y+145,13,Text);
            Label("!#",x+8,p.Y+167,13,Gold);
            Label(L("联系师父或徒弟","Message your mentor or apprentice"),x+179,p.Y+167,13,Text);
        }
    }

    private static readonly Font MeasureFont = new(Settings.FontName,10f);
    private static void Fit(string text,int x,int baseline,int width,uint color)
    {
        int measured = TextRenderer.MeasureText(CMain.Graphics,text,MeasureFont).Width;
        Label(text,x,baseline,13*Math.Min(1,width/(float)Math.Max(1,measured)),color);
    }

    private static string ChineseBinding(K key) => key switch
    {
        K.Exit => "退出游戏", K.Logout => "注销角色", K.Bar1Skill1 => "第一栏技能（按栏位顺序）",
        K.Inventory => "背包", K.Equipment => "角色和装备", K.Skills => "技能和快捷键分配",
        K.Group => "组队", K.Trade => "发起交易", K.Friends => "好友", K.Minimap => "小地图",
        K.Guilds => "行会", K.GameShop => "商城", K.Relationship => "婚姻关系", K.Belt => "快捷栏",
        K.Options => "设置", K.Help => "帮助", K.Mount => "骑乘或下马", K.TargetSpellLockOn => "锁定施法目标",
        K.ChangePetmode => "切换宠物模式", K.ChangeAttackmode => "切换攻击模式",
        K.AttackmodePeace => "和平模式", K.AttackmodeGroup => "组队模式", K.AttackmodeGuild => "行会模式",
        K.AttackmodeRedbrown => "善恶模式", K.AttackmodeAll => "全体模式", K.Bigmap => "大地图",
        K.Skillbar => "技能栏", K.Autorun => "自动跑步", K.Cameramode => "显示或隐藏界面",
        K.Pickup => "拾取脚下物品", K.Screenshot => "截图", K.Fishing => "钓鱼",
        K.Mentor => "师徒", K.CreaturePickup => "宠物拾取", K.CreatureAutoPickup => "宠物自动拾取",
        _ => key.ToString()
    };

    internal readonly record struct Topic(string Title,string First,string Second,int Related);
    internal static Topic Guide(int id) => id switch
    {
        0 => new(L("移动和寻路","Movement"),
            L("左键点击空地朝该方向走。前方有墙或树木挡路时，换个方向再试。","Left-click open ground to walk. Change direction to get around walls and trees."),
            L($"按 {Binding(K.Bigmap)} 打开大地图，在当前地图上点击可通行的位置自动寻路。",$"Open the map with {Binding(K.Bigmap)} and click a reachable destination on your current map."),1),
        1 => new(L("攻击目标","Attacking"),
            L("左键点击怪物选定攻击目标。近战需要靠近，远程攻击则要留意射程。","Left-click a monster to target it. Move closer for melee attacks and check your range for arrows."),
            L($"按 {Binding(K.ChangeAttackmode)} 切换攻击模式。与其他玩家同行时，先检查当前模式。",$"Press {Binding(K.ChangeAttackmode)} to cycle attack modes. Check your mode before fighting near other players."),4),
        2 => new(L("拾取物品","Collecting items"),
            L($"站在掉落物上，按 {Binding(K.Pickup)} 或左键点击脚下。",$"Stand over the drop and press {Binding(K.Pickup)}, or left-click your own tile."),
            L($"按 {Binding(K.Inventory)} 查看背包空位和负重。背包满时，先整理物品或去商店出售。",$"Open your bag with {Binding(K.Inventory)} to check space and weight. Sell unwanted items to free space."),11),
        3 => new(L("生命值和药水","Health"),
            L("生命值显示当前值和上限。战斗前检查剩余生命和恢复药水。","Your health display shows current and maximum HP. Check your HP and supplies before combat."),
            L($"右键使用背包里的生命药水。也可以把药水放进快捷栏，第一格对应 {Binding(K.Belt1)}。",$"Right-click a health potion to use it. You can also move it to your belt. Slot one uses {Binding(K.Belt1)}."),6),
        4 => new(L("分配技能快捷键","Assign a skill"),
            L($"按 {Binding(K.Skills)} 打开技能页，点击已学技能，选择要使用的栏位。",$"Press {Binding(K.Skills)} to open Skills. Click a learned skill and choose a slot."),
            L("点击保存使分配生效。已占用的栏位会替换原技能。要清除快捷键，选择取消绑定后保存。","Save the change. Assigning an occupied slot replaces its previous skill. To clear a slot, choose Unbind and save."),5),
        5 => new(L("使用技能","Using skills"),
            L($"按 {Binding(K.Skillbar)} 切换技能栏。第一栏的首格为 {Binding(K.Bar1Skill1)}，第二栏的首格为 {Binding(K.Bar2Skill1)}。",$"Toggle the skill bars with {Binding(K.Skillbar)}. The first slots use {Binding(K.Bar1Skill1)} and {Binding(K.Bar2Skill1)}."),
            L("有些技能需要先选目标，有些会切换攻击状态。施放失败时，检查距离、冷却时间和剩余法力。","Some skills need a target. Others toggle an attack stance. Check distance, cooldown and MP if a cast fails."),6),
        6 => new(L("法力值","Mana"),
            L("法力值显示当前值和上限。不同技能的消耗不同，把鼠标移到已学技能上可查看说明。","The MP display shows current and maximum mana. Hover a learned skill to see its description."),
            L("右键使用法力药水。购买前确认药水类型、数量和总价，避免买错。","Right-click a mana potion to use it. Check the potion type, quantity and total before buying."),10),
        7 => new(L("发送消息","Chatting"),
            L("按 Enter 输入消息，再按 Enter 发送。私聊时，先输入斜杠和对方名字，再空一格输入内容。","Press Enter to type and Enter again to send. To whisper, type a slash and a player name, then a space and your message."),
            L("在消息开头输入 !! 发送队伍消息，输入 !~ 发送行会消息。","Prefix the message with !! for your group or !~ for your guild."),8),
        8 => new(L("组队","Groups"),
            L($"按 {Binding(K.Group)} 打开组队窗口，检查是否允许组队。邀请队友时输入对方的角色名。",$"Open Groups with {Binding(K.Group)} and check whether invitations are enabled. Enter a character name to invite a player."),
            L("加入队伍后，用 !! 发送队伍消息。大地图可以显示同地图队友的位置。","Use !! to chat with the group. The map can display teammates in your area."),7),
        9 => new(L("查看耐久度","Durability"),
            L($"按 {Binding(K.Equipment)} 打开装备页，把鼠标移到装备图标上，查看物品信息和耐久度。",$"Open Equipment with {Binding(K.Equipment)} and hover an equipped item to check its durability."),
            L("需要修理时，双击装备图标将它放回背包，再寻找提供对应修理服务的商人。","Double-click the item to return it to your bag, then visit a merchant who repairs that equipment type."),12),
        10 => new(L("购买物品","Buying items"),
            L("与商人对话，选择查看商店。单击商品后点击购买，或双击商品。出现多种规格时，再选择需要的一种。","Talk to a merchant and open the store. Select an item and click Buy, or double-click its row. If variants appear, choose one."),
            L("如需填写数量，确认前先核对总价。单件商品可能直接成交。购买后检查背包和余额。","If prompted, enter the quantity and check the total before confirming. Single items may be purchased immediately. Check your bag and balance."),11),
        11 => new(L("出售物品","Selling items"),
            L("在商店打开时，单击背包中的物品，再点击出售区域的空格。核对物品、整组数量和回收价。","With the shop open, select a bag item and click the empty sale slot. Check the item, full stack count and offer."),
            L("手动模式下点击确认完成出售。开启连续确认后，放入物品就会提交整组出售。","Click Confirm to sell. Continuous confirmation submits the entire stack as soon as you place it in the slot."),10),
        12 => new(L("修理装备","Repairing items"),
            L("选择商人的修理服务。选中背包里的装备，放入修理格，检查报价和剩余金币。","Choose the merchant’s repair service. Select equipment in your bag, place it in the repair slot and check the quote."),
            L("普通修理和特殊修理收费不同。确认前检查服务类型，部分装备不能修理。","Normal and special repairs have different prices. Check the service type before confirming. Some items cannot be repaired."),9),
        13 => new(L("玩家交易","Player trades"),
            L($"站到对方面前一格并面向对方，按 {Binding(K.Trade)} 发起交易。",$"Stand one tile from the other player and face them. Press {Binding(K.Trade)} to request a trade."),
            L("双方都要核对物品、数量与金币。确认内容无误再锁定交易。","Both players should check the items, amounts and gold before locking the trade."),14),
        14 => new(L("查看其他玩家","Inspecting players"),
            L("将指针移到另一名玩家身上，按住 Ctrl 并点击右键，向服务器请求查看装备。","Hold Ctrl and right-click another player to request their equipment details."),
            L($"按 {Binding(K.Equipment)} 查看自己的装备和属性。对比时留意物品的职业与等级要求。",$"Use {Binding(K.Equipment)} to view your own gear. Check class and level requirements when comparing items."),15),
        15 => new(L("攻击属性","Attack stats"),
            L($"按 {Binding(K.Equipment)} 进入属性页。物攻、魔攻、道术分别显示最小值和最大值。",$"Open Attributes with {Binding(K.Equipment)}. Physical attack, magic and spirit power each show a minimum and maximum."),
            L("选择装备前先查看技能说明。不同技能使用的属性不同，面板上限并不等于每次命中的伤害。","Check which stat your skill uses. The upper end of a range does not guarantee that damage on every hit."),16),
        16 => new(L("防御属性","Defense stats"),
            L("物防和魔防分别对应物理与魔法防御。属性页的两个数字表示防御范围。","Physical and magic defense apply to different kinds of attacks. Each pair of numbers shows a defense range."),
            L("更换衣甲或头盔后，回到属性页对比防御值，同时检查状态页的装备负重。","After changing armor or a helmet, compare both defenses and check worn weight on the State tab."),19),
        17 => new(L("生命和法力上限","Health and mana limits"),
            L("属性页的生命和魔法以当前值和上限成对显示。药水主要用于补充当前值。","Health and mana are displayed as current and maximum values. Potions replenish current values."),
            L("状态页另列出生命恢复和魔法恢复。比较装备时，将恢复能力和上限分开看。","The State tab lists health and mana recovery separately. Compare recovery bonuses separately from capacity."),3),
        18 => new(L("命中与暴击","Accuracy and critical hits"),
            L("准确和敏捷与攻击命中和躲避有关。命中后，暴击率和暴击伤害是两项不同的属性。","Accuracy and agility relate to hitting and evading. Critical chance and critical damage are separate stats."),
            L("比较两件装备时，分别记录攻速、暴击率和暴伤，留意换装后的变化。","Compare attack speed, critical chance and critical damage before and after changing equipment."),15),
        19 => new(L("负重和腕力","Weight limits"),
            L("状态页分别列出背包负重、装备负重和腕力。每一项都显示当前值和上限。","The State tab lists bag weight, worn weight and hand weight with separate limits."),
            L("背包有空格也可能超重。购买大量药水前检查负重，换武器前检查腕力。","A bag can be overweight even with empty slots. Check bag weight before buying supplies and hand weight before switching weapons."),2),
        20 => new(L("抵抗和恢复","Resistance and recovery"),
            L("状态页将魔法抵抗、中毒抵抗和中毒恢复分开列出，便于对照不同装备的加成。","The State tab separates magic resistance, poison resistance and poison recovery so you can compare equipment bonuses."),
            L("冰冻、毒攻和神圣另列在状态页。更换装备后重新查看当前数值。","Freezing, poison attack and holy bonuses have their own entries. Check them again after changing gear."),16),
        21 => new(L("接取任务","Accepting quests"),
            L("与发布任务的 NPC 对话，打开任务列表，选择一项查看目标和奖励。","Open the quest list at a quest giver. Select a quest to read its objectives and rewards."),
            L($"确认接取后，按 {Binding(K.Quests)} 在任务日志中查看进度。",$"Accept the quest and press {Binding(K.Quests)} to check your progress in the journal."),22),
        22 => new(L("任务日志","Quest journal"),
            L($"按 {Binding(K.Quests)} 打开任务日志。展开分类，左键点击任务名称查看详情。",$"Press {Binding(K.Quests)} to open the journal. Expand a section and left-click a quest to read its details."),
            L("右键点击任务可切换追踪状态。最多同时追踪五项任务。","Right-click a quest to toggle tracking. You can track up to five quests at once."),23),
        23 => new(L("追踪目标","Tracking objectives"),
            L("对照任务目标检查怪物和物品的名称及所需数量。切换追踪不会放弃任务。","Check the names and counts of targets and items. Turning off tracking keeps the quest in your journal."),
            L("达到要求后，查看交付任务的 NPC。部分任务需要向另一位 NPC 报到。","Once the objectives are complete, check who receives the quest. This may be a different NPC."),24),
        24 => new(L("交付任务","Claiming rewards"),
            L("与交付任务的 NPC 对话，在任务列表里选择已达成目标的任务。","Talk to the NPC who finishes the quest. Select the quest with completed objectives."),
            L("如有可选奖励，先选择一件。给背包留出位置，再确认完成任务。","Select one reward if a choice is offered. Leave room in your bag before completing the quest."),19),
        25 => new(L("骑乘和下马","Riding a mount"),
            L($"按 {Binding(K.Equipment)} 查看坐骑栏。装备坐骑后，停下脚步再按 {Binding(K.Mount)} 骑乘或下马。",$"Press {Binding(K.Equipment)} to check the mount slot. With a mount equipped, stand still and press {Binding(K.Mount)} to mount or dismount."),
            L($"按 {Binding(K.MountWindow)} 打开坐骑窗口，查看坐骑装备和忠诚度。",$"Press {Binding(K.MountWindow)} to view your mount's equipment and loyalty."),26),
        26 => new(L("坐骑装备","Mount equipment"),
            L($"装备坐骑后，按 {Binding(K.MountWindow)} 查看可用的装备格。不同坐骑支持的部件可能不同。",$"Equip a mount and press {Binding(K.MountWindow)} to check its slots. Available slots can vary by mount."),
            L("按格子类型配备缰绳、铃铛、鞍具和彩带。部分坐骑还可以装备面具。","Match reins, bells, saddle and ribbon to the corresponding slots. Some mounts also have a mask slot."),25),
        27 => new(L("钓鱼","Fishing"),
            L($"将鱼竿装备在武器栏，按 {Binding(K.Fishing)} 检查鱼钩、浮漂、鱼饵、探测器和卷线器。",$"Equip a rod in the weapon slot. Press {Binding(K.Fishing)} to check your hook, float, bait, finder and reel."),
            L("站在岸边，面向可钓鱼的水域。确认正前方三格是钓点，停下后左键点击水面抛竿。","Stand still on the shore facing a fishing tile three spaces ahead. Left-click the water to cast."),0),
        28 => new(L("宝石和宝珠","Gems and orbs"),
            L($"按 {Binding(K.Inventory)} 打开背包，选中要使用的材料，按住 Ctrl 点击目标装备。",$"Press {Binding(K.Inventory)} to open your bag. Select the material and hold Ctrl while clicking the target gear."),
            L("先阅读材料说明和合成提示。部分宝石强化失败可能损坏装备，确认前请核对目标。","Check the material description and the combination warning. Some gems can destroy the item on failure. Check the target before confirming."),37),
        29 => new(L("英雄装备","Hero equipment"),
            L($"在开放英雄的服务器上，召出英雄后按 {Binding(K.HeroEquipment)} 查看英雄装备。",$"On servers with heroes, summon your hero and press {Binding(K.HeroEquipment)} to inspect the hero's equipment."),
            L("留意英雄的职业和等级，检查物品的穿戴要求，再为英雄更换装备。","Check your hero's class and level against the requirements of an item before changing gear."),30),
        30 => new(L("英雄背包","Hero inventory"),
            L($"召出英雄后按 {Binding(K.HeroInventory)} 打开英雄背包。按 {Binding(K.Inventory)} 打开自己的背包。",$"With your hero summoned, press {Binding(K.HeroInventory)} for the hero's bag and {Binding(K.Inventory)} for your own."),
            L("两个背包各有自己的物品格。给英雄准备药水时，检查英雄背包和英雄快捷栏。","The two bags have separate slots. Check your hero's bag and belt when preparing potions."),32),
        31 => new(L("英雄技能","Hero skills"),
            L($"按 {Binding(K.HeroSkills)} 打开已召出英雄的技能页。选择英雄已学会的技能，检查对应的快捷键。",$"Press {Binding(K.HeroSkills)} to open the summoned hero's skills. Select a learned skill and check its shortcut."),
            L($"英雄有八个技能键位，第一格为 {Binding(K.HeroSkill1)}。角色自己的第一栏第一格为 {Binding(K.Bar1Skill1)}。",$"Heroes have eight skill shortcuts. The first uses {Binding(K.HeroSkill1)}. Your own first slot on bar one uses {Binding(K.Bar1Skill1)}."),4),
        32 => new(L("英雄快捷栏","Hero belt"),
            L($"召出英雄后，按 {Binding(K.Belt7)} 和 {Binding(K.Belt8)} 分别使用英雄快捷栏的第一格和第二格。",$"With your hero summoned, use {Binding(K.Belt7)} and {Binding(K.Belt8)} for the first and second slots on the hero belt."),
            L("使用前查看英雄快捷栏里的图标和剩余数量，及时从英雄背包补充消耗品。","Check the icons and remaining quantities on the hero belt. Refill consumables from your hero's inventory."),30),
        33 => new(L("英雄行动模式","Hero behaviour"),
            L("英雄的行动模式包括攻击、反击、跟随和自定义。先检查当前模式，再观察英雄对目标的反应。","Hero modes include attack, counterattack, follow and custom. Check the active mode and watch how your hero responds to targets."),
            L("需要移动到安全位置时，可选择跟随。准备作战前，检查英雄装备与技能。","Choose follow when moving to safety. Check your hero's equipment and skills before combat."),31),
        34 => new(L("行会增益","Guild buffs"),
            L($"加入行会后，按 {Binding(K.Guilds)} 打开行会窗口，查看本行会可用的增益。",$"Once you join a guild, press {Binding(K.Guilds)} to check the buffs available to your guild."),
            L("将鼠标移到增益图标上，查看所需行会等级和效果。列表中可能还有待解锁的增益。","Hover over a buff to check its guild level requirement and effects. The list can include locked buffs."),35),
        35 => new(L("检查增益条件","Buff requirements"),
            L("对照行会当前等级和增益要求。解锁或启用前先检查自己的行会权限和所需费用。","Compare your guild level with the requirement. Check your permissions and the cost before unlocking or activating a buff."),
            L("操作后重新查看状态。已解锁的增益需要处于生效状态才能提供加成。","Check the status after making changes. An unlocked buff needs to be active to apply its bonus."),36),
        36 => new(L("增益剩余时间","Buff duration"),
            L("查看正在生效的限时增益，留意以分钟显示的剩余时间。出发前确认效果能否持续到战斗结束。","Check the minutes remaining on active timed buffs. Before setting out, see whether they will last through the fight."),
            L($"按 {Binding(K.Equipment)} 查看角色属性。增益到期后，可再次查看相关数值。",$"Press {Binding(K.Equipment)} to check your stats. Compare the relevant values again when the buff expires."),15),
        37 => new(L("装备觉醒","Equipment awakening"),
            L("找到提供觉醒服务的 NPC，将符合条件的装备放入觉醒窗口，查看可选属性。","Find an NPC offering awakening. Place eligible equipment in the awakening window and check the available attributes."),
            L("第一次觉醒需要选择属性。继续觉醒时，先确认已有的觉醒类型是否符合需求。","Choose an attribute for the first awakening. For later attempts, check the existing awakening type."),38),
        38 => new(L("选择觉醒属性","Awakening attributes"),
            L("武器可选择攻击、魔法或道术。头盔可选择防御或魔防。请根据职业和常用技能来选。","Weapons offer DC, MC or SC. Helmets offer AC or MAC. Choose based on your class and skills."),
            L("其他可觉醒装备可提升生命和法力。选择类型后，等待服务器返回所需材料。","Other eligible gear can improve HP and MP. Choose a type and wait for the server to list the materials."),39),
        39 => new(L("准备觉醒材料","Preparing materials"),
            L($"按照觉醒窗口中的清单，按 {Binding(K.Inventory)} 核对材料名称和需要的数量。",$"Check the list in the awakening window. Press {Binding(K.Inventory)} and compare material names and quantities."),
            L("部分觉醒需要第二种材料。逐项检查背包中的总数，并确认金币足够。","Some attempts require a second material. Check the total of each item in your bag and make sure you have enough gold."),40),
        40 => new(L("确认觉醒","Confirming awakening"),
            L("核对装备名称、属性类型、材料和金币费用，确认无误后再提交觉醒。","Review the equipment, attribute, materials and gold cost before submitting an awakening attempt."),
            L("等待服务器返回结果。提交请求后请查看提示，再检查装备当前的觉醒等级和属性。","Wait for the result from the server. Read the message, then check the item's current awakening level and stats."),41),
        41 => new(L("调整觉醒","Changing awakening"),
            L("如果 NPC 提供觉醒降级或重置服务，先检查物品已有的觉醒等级和属性。","If an NPC offers awakening downgrade or reset, check the item's current awakening level and attribute first."),
            L("降级和重置是单独的操作。请核对所选服务、目标装备和费用，再决定是否确认。","Downgrade and reset are separate services. Verify the service, equipment and fee before confirming."),37),
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };
}
