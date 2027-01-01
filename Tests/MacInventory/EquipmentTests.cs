// SPDX-License-Identifier: GPL-3.0-only
using Client;
using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using S = ServerPackets;

internal static class EquipmentTests
{
    public static void Run(Action<bool, string> check)
    {
        var user = GameScene.User = new UserObject(1) { Name = "Player", Level = 1 };
        using var scene = new GameScene();
        MirScene.ActiveScene = scene;
        var hero = GameScene.Hero = new UserHeroObject(2) { Name = "Hero", Level = 1 };
        try
        {
            scene.CharacterDialog = new CharacterDialog(MirGridType.Equipment, user) { Parent = scene };
            scene.HeroDialog = new CharacterDialog(MirGridType.HeroEquipment, hero) { Parent = scene };
            scene.HeroInventoryDialog = new HeroInventoryDialog { Parent = scene };
            scene.HeroBuffsDialog = new BuffDialog { Parent = scene, GetExpandedParameter = () => false, SetExpandedParameter = _ => { } };
            scene.HeroBeltDialog = new HeroBeltDialog { Parent = scene };
            TestRemoval(user, scene.CharacterDialog, MirGridType.Inventory, user.BeltIdx, 40);
            TestRemoval(user, scene.CharacterDialog, MirGridType.Inventory, user.BeltIdx, scene.InventoryDialog.Grid.Length);
            TestRemoval(hero, scene.HeroDialog, MirGridType.HeroInventory, user.HeroBeltIdx, scene.HeroInventoryDialog.Grid.Length);

            var info = new ItemInfo { Name = "Vial", Type = ItemType.Potion, StackSize = 10 };
            var own = user.Inventory[7] = new UserItem(info) { UniqueID = 700, Count = 3 };
            var ally = hero.Inventory[7] = new UserItem(info) { UniqueID = 701, Count = 3 };
            scene.ProcessPacket(new S.DeleteItem { UniqueID = 700, Count = 0 });
            check(user.Inventory[7] == own && own.Count == 3, "Rejected deletion changed the stack.");
            scene.ProcessPacket(new S.DeleteItem { UniqueID = 701, Count = 1 });
            check(ally.Count == 2 && own.Count == 3, "Partial deletion changed the wrong stack.");
            scene.ProcessPacket(new S.DeleteItem { UniqueID = 701, Count = 2 });
            check(hero.Inventory[7] == null && user.Inventory[7] == own, "Hero deletion affected player inventory.");
            var sword = new ItemInfo { Name = "Blade", Type = ItemType.Weapon };
            int index = (int)EquipmentSlot.Weapon;
            var blade = user.Equipment[index] = new UserItem(sword) { UniqueID = 702, Count = 1 };
            hero.Equipment[index] = new UserItem(sword) { UniqueID = 703, Count = 1 };
            scene.ProcessPacket(new S.DeleteItem { UniqueID = 703, Count = 1 });
            check(hero.Equipment[index] == null && user.Equipment[index] == blade, "Hero deletion affected player equipment.");
        }
        finally { GameScene.Hero = null; }
        CheckCharacterSwitch(scene, check);

        void TestRemoval(UserObject actor, CharacterDialog equipment, MirGridType grid, int beltSlots, int bagSlots)
        {
            var cell = equipment.Grid[(int)EquipmentSlot.Weapon];
            var weapon = cell.Item = new UserItem(new ItemInfo { Index = 5, Type = ItemType.Weapon, Name = "Blade" })
                { UniqueID = actor.ObjectID };
            var filler = new ItemInfo { Index = 6, Type = ItemType.Potion, Name = "Vial" };
            actor.Inventory = Enumerable.Range(0, beltSlots + bagSlots)
                .Select(i => new UserItem(filler) { UniqueID = (ulong)(100 + i) }).ToArray();
            cell.UseItem();
            check(!cell.Locked && cell.Item == weapon, "Full inventory must not submit a removal.");
            foreach (int free in new[] { 0, beltSlots - 1 })
            {
                var occupied = actor.Inventory[free];
                actor.Inventory[free] = null;
                cell.UseItem();
                check(cell.Locked && cell.Item == weapon && actor.Inventory[free] == null,
                    "Removing into a belt vacancy must wait for the server.");
                scene.ProcessPacket(new S.RemoveItem { Grid = grid, To = free, UniqueID = weapon.UniqueID, Success = false });
                check(!cell.Locked && cell.Item == weapon && actor.Inventory[free] == null,
                    "Rejected removal must release the item without moving it.");
                actor.Inventory[free] = occupied;
            }
            cell.Item = null;
        }
    }

    private static void CheckCharacterSwitch(GameScene scene, Action<bool, string> check)
    {
        var info = new ItemInfo { Index = 19, Name = "Stored" };
        var stored = new UserItem(info) { UniqueID = 99 };
        GameScene.ItemInfoList.Add(info);
        GameScene.Storage[0] = stored;
        GameScene.RankingList[42] = new RankCharacterInfo();
        GameScene.RecipeInfoList.Add(new ClientRecipeInfo());
        GameScene.QuestInfoList.Add(new ClientQuestInfo());
        var hero = new ClientHeroInformation { Index = 77, Name = "Ally", Level = 1 };
        scene.ProcessPacket(new S.ManageHeroes { MaximumCount = 2, Heroes = new[] { hero } });
        check(GameScene.HeroStorage[0] == hero, "Hero not added to the current character.");
        scene.ProcessPacket(new S.ManageHeroes { MaximumCount = 2 });
        check(GameScene.HeroStorage[0] == hero, "A partial update cleared the current roster.");
        scene.ProcessPacket(new S.ManageHeroes { MaximumCount = 2, Heroes = new ClientHeroInformation[1] });
        check(GameScene.HeroStorage[0] == null, "A full update retained an empty slot.");
        GameScene.HeroStorage[0] = hero;
        GameScene.Hero = new UserHeroObject(272);
        GameScene.HeroObject = new HeroObject(272);
        GameScene.SelectedItem = GameScene.Refine[0] = GameScene.GuildStorage[0] = stored;
        GameScene.SpellTime = MapControl.NextAction = CMain.Time + 50;
        MapControl.AutoHit = true;
        GroupDialog.GroupList.Add("Member");
        scene.Enabled = false;
        scene.ProcessPacket(new S.LogOutFailed());
        check(scene.Enabled && GameScene.Hero != null && GameScene.SelectedItem == stored && MapControl.AutoHit,
            "Rejected logout changed character state.");
        scene.ProcessPacket(new S.LogOutSuccess());
        check(MirScene.ActiveScene is SelectScene && scene.IsDisposed && GameScene.Hero == null &&
            GameScene.HeroObject == null && GameScene.MaximumHeroCount == 0 && GameScene.HeroStorage.All(h => h == null),
            "A different character can see a previous hero.");
        check(GameScene.SelectedItem == null && GameScene.Refine[0] == null && GameScene.GuildStorage[0] == null &&
            GroupDialog.GroupList.Count == 0 && !MapControl.AutoHit && MapControl.NextAction == 0 && GameScene.SpellTime == 0,
            "Trade, group or combat state leaked to selection.");
        check(GameScene.Storage[0] == stored && GameScene.ItemInfoList.Contains(info) && GameScene.RankingList.ContainsKey(42)
            && GameScene.RecipeInfoList.Count != 0 && GameScene.QuestInfoList.Count != 0,
            "The live connection still needs its item definitions and shared storage.");
        SessionCleanup.Leave(disconnected: true);
        check(GameScene.Storage[0] == null && GameScene.ItemInfoList.Count == 0 && GameScene.RankingList.Count == 0 &&
            GameScene.RecipeInfoList.Count == 0 && GameScene.QuestInfoList.Count == 0,
            "A new connection inherited the previous account's cache.");
    }
}
