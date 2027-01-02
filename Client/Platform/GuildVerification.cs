// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirScenes;

namespace Client;

public partial class CMain
{
    // Only called by VerifyNewPlayer on the isolated MacGuildSave account.
    private void VerifyGuild()
    {
        var me = GameScene.User;
        var scene = GameScene.Scene;
        var guild = scene.GuildDialog;
        bool restoring = Program.VerifySession == "return-guild";
        int slot = restoring ? 110 : 111;
        var vault = guild.StorageGrid[slot];
        var personal = restoring ? scene.InventoryDialog.Grid[0] : scene.BeltDialog.Grid[1];
        switch (step)
        {
            case 11:
                if (me.GuildName != "山海" || me.GuildRankName != "Leader" || guild.MemberCount != 1 || guild.Gold != 456)
                    throw new InvalidOperationException("Missing restored guild status.");
                CMain_KeyDown(this, new KeyEventArgs(Keys.G));
                CMain_KeyUp(this, new KeyEventArgs(Keys.G));
                AccountAdvance(12);
                break;
            case 12:
                if (!guild.Visible) throw new InvalidOperationException("Guild dialog did not open.");
                if (guild.NoticeChanged) return;
                var lines = guild.Notice.MultiText;
                if (lines.Length != 25 || lines[0] != "备份恢复" || lines[^1] != "行会公告 25")
                    throw new InvalidOperationException("Guild notice changed.");
                AccountClick(guild.NoticeDownButton);
                if (guild.NoticeScrollIndex != 0) throw new InvalidOperationException("One-page notice scrolled.");
                Console.WriteLine("GUILD_NOTICE_PASS lines=25");
                AccountClick(guild.MembersButton);
                AccountAdvance(13);
                break;
            case 13:
                if (guild.MembersChanged) return;
                if (!guild.MembersPage.Visible || guild.Ranks.Single().Members.Single().Name != me.Name)
                    throw new InvalidOperationException("Guild member list changed.");
                AccountClick(guild.StorageButton);
                AccountAdvance(14);
                break;
            case 14:
                if (!guild.StoragePage.Visible) throw new InvalidOperationException("Guild storage did not open.");
                if (GameScene.GuildStorage.All(item => item == null)) return;
                if (guild.StorageIndex < 6)
                {
                    int previous = guild.StorageIndex;
                    AccountClick(guild.StorageDownButton);
                    if (guild.StorageIndex != previous + 1 || !guild.StorageGrid[(previous + 1) * 8].Visible)
                        throw new InvalidOperationException("Guild storage skipped a row.");
                    AccountAdvance(14);
                    return;
                }
                CheckItem(slot);
                AccountClick(vault);
                if (GameScene.SelectedCell != vault) throw new InvalidOperationException("Guild selection failed.");
                AccountClick(guild.StorageUpButton);
                if (vault.Visible || GameScene.SelectedCell != null)
                    throw new InvalidOperationException("A hidden guild slot remained selected.");
                AccountClick(guild.StorageDownButton);
                CheckItem(slot);
                Console.WriteLine($"GUILD_SELECTION_PASS slot={slot}");
                if (restoring && !scene.InventoryDialog.Visible)
                {
                    CMain_KeyDown(this, new KeyEventArgs(Keys.I));
                    CMain_KeyUp(this, new KeyEventArgs(Keys.I));
                }
                AccountAdvance(15);
                next = Time + SystemInformation.DoubleClickTime + 1;
                break;
            case 15:
                Transfer(vault, personal, 16);
                break;
            case 16:
                if (vault.Locked || personal.Locked) return;
                if (personal.Item is not { UniqueID: 1, Count: 3, Info.Type: ItemType.Potion, Weight: > 0 } taken ||
                    me.Inventory.Count(item => item != null) != 1 || GameScene.GuildStorage.Any(item => item != null))
                    throw new InvalidOperationException("Missing or duplicated guild potion after withdrawal.");
                if (me.CurrentBagWeight != taken.Weight)
                    throw new InvalidOperationException($"Guild withdrawal weight {me.CurrentBagWeight}, expected {taken.Weight}.");
                Transfer(personal, vault, 17);
                break;
            case 17:
                if (vault.Locked || personal.Locked) return;
                CheckItem(slot);
                Console.WriteLine($"GUILD_WEIGHT_PASS {Program.VerifySession} inventory={personal.ItemSlot} id=1 count=3 weight=0->{vault.Item.Weight}->0");
                if (!restoring) Transfer(vault, guild.StorageGrid[110], 18);
                else goto case 18;
                break;
            case 18:
                if (guild.StorageGrid[110].Locked || guild.StorageGrid[111].Locked) return;
                CheckItem(110);
                Console.WriteLine($"GUILD_PASS {Program.VerifySession} members=1 slot=110 id=1 count=3");
                Passed(me);
                break;
        }

        void Transfer(MirItemCell from, MirItemCell to, int target)
        {
            var item = from.Item;
            int weight = me.CurrentBagWeight;
            if (item == null || to.Item != null || from.Locked || to.Locked)
                throw new InvalidOperationException("Unexpected guild transfer cells.");
            AccountClick(from);
            if (GameScene.SelectedCell != from)
                throw new InvalidOperationException($"Guild transfer source {from.ItemSlot} not selected.");
            AccountClick(to);
            if (!from.Locked || !to.Locked || GameScene.SelectedCell != null ||
                from.Item != item || to.Item != null || me.CurrentBagWeight != weight)
                throw new InvalidOperationException("Guild transfer changed items or weight before confirmation.");
            AccountAdvance(target);
            // The destination becomes the next source. Avoid double-clicking the potion.
            next = Time + SystemInformation.DoubleClickTime + 1;
        }

        void CheckItem(int index)
        {
            var cell = guild.StorageGrid[index];
            if (!cell.Visible || cell.Item is not { UniqueID: 1, Count: 3, Info.Type: ItemType.Potion, Weight: > 0 } ||
                GameScene.GuildStorage.Count(item => item != null) != 1 || me.Inventory.Any(item => item != null) ||
                me.CurrentBagWeight != 0)
                throw new InvalidOperationException($"Incorrect guild inventory at {index}, bag weight {me.CurrentBagWeight}.");
        }
    }
}
