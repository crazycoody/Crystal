// SPDX-License-Identifier: MIT
using Client.MirScenes;

namespace Client;

public partial class CMain
{
    // Only called by VerifyNewPlayer on the isolated MacGuildSave account.
    private void VerifyGuild()
    {
        var me = GameScene.User;
        var guild = GameScene.Scene.GuildDialog;
        bool restoring = Program.VerifySession == "return-guild";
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
                if (!restoring)
                {
                    CheckItem(111);
                    AccountClick(guild.StorageGrid[111]);
                    AccountAdvance(15);
                    break;
                }
                goto case 16;
            case 15:
                if (GameScene.SelectedCell != guild.StorageGrid[111])
                    throw new InvalidOperationException("Last guild slot not selected.");
                AccountClick(guild.StorageGrid[110]);
                AccountAdvance(16);
                break;
            case 16:
                if (guild.StorageGrid[110].Locked || guild.StorageGrid[111].Locked) return;
                CheckItem(110);
                Console.WriteLine($"GUILD_PASS {Program.VerifySession} members=1 slot=110 id=1 count=3");
                Passed(me);
                break;
        }

        void CheckItem(int slot)
        {
            var cell = guild.StorageGrid[slot];
            if (!cell.Visible || cell.Item is not { UniqueID: 1, Count: 3, Info.Type: ItemType.Potion } ||
                GameScene.GuildStorage.Count(item => item != null) != 1)
                throw new InvalidOperationException($"Incorrect guild inventory at {slot}.");
        }
    }
}
