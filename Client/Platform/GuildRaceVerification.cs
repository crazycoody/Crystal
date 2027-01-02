// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirNetwork;
using Client.MirScenes;
using AI = Avalonia.Input;
using S = ServerPackets;

namespace Client;

public partial class CMain
{
    private const int RaceSlot = 111;
    private const string RaceMessage = "请放回药品";
    private Task<string> raceArm;
    private int raceWinner;
    private bool raceRejected, raceWhisper, raceReturned, raceRetried;
    private static string RacePeer => GameScene.User.Id == 1 ? "初行者1" : "初行者0";

    // Runs after GameScene has processed each individual packet, even when a
    // success broadcast and the local rejection arrive in the same TCP read.
    private void ObserveGuildRace(Packet packet)
    {
        int own = (int)GameScene.User.Id;
        switch (packet)
        {
            case S.GuildStorageItemChange p:
                switch (p.Type)
                {
                    case 1 when raceWinner == 0 && step == 15 && p.From == RaceSlot &&
                        p.User is 1 or 2 && p.To == p.User:
                        raceWinner = p.User;
                        CheckRaceCells(false, own == raceWinner, own != raceWinner);
                        break;
                    case 4 when raceWinner != 0 && own != raceWinner && !raceRejected &&
                        p.From == RaceSlot && p.To == own:
                        CheckRaceCells(false, false, false);
                        raceRejected = true;
                        break;
                    case 0 when raceWhisper && !raceReturned && p.User == raceWinner &&
                        p.From == raceWinner && p.To == RaceSlot:
                        CheckRaceCells(true, false, false);
                        raceReturned = true;
                        break;
                    case 1 when raceReturned && !raceRetried && p.User == 3 - raceWinner &&
                        p.From == RaceSlot && p.To == p.User:
                        CheckRaceCells(false, own == p.User, false);
                        raceRetried = true;
                        break;
                    default:
                        throw new InvalidOperationException($"Unexpected guild reply {p.Type} from {p.User} at {step}.");
                }
                Console.WriteLine($"GUILD_TRANSFER actor={p.User} type={p.Type} pending={own != raceWinner && !raceRejected}");
                break;
            case S.Chat chat when chat.Type is ChatType.WhisperIn or ChatType.WhisperOut:
                bool valid = own == raceWinner
                    ? chat.Type == ChatType.WhisperIn && chat.Message == $"{RacePeer}=> {RaceMessage}"
                    : raceRejected && chat.Type == ChatType.WhisperOut && chat.Message == $"/{RacePeer} {RaceMessage}";
                if (!valid || raceWhisper) throw new InvalidOperationException("Incorrect guild race whisper.");
                raceWhisper = true;
                break;
        }
    }

    private static void CheckRaceCells(bool stored, bool held, bool pending)
    {
        var me = GameScene.User;
        var scene = GameScene.Scene;
        var vault = scene.GuildDialog.StorageGrid[RaceSlot];
        var belt = scene.BeltDialog.Grid[(int)me.Id];
        static bool Matches(MirItemCell cell, bool occupied) => occupied
            ? cell.Item is { UniqueID: 1, Count: 3, Info.Type: ItemType.Potion, Weight: > 0 }
            : cell.Item == null;
        if (vault.Locked != pending || belt.Locked != pending || !Matches(vault, stored) || !Matches(belt, held) ||
            GameScene.GuildStorage.Count(i => i != null) != (stored ? 1 : 0) ||
            me.Inventory.Count(i => i != null) != (held ? 1 : 0) || me.CurrentBagWeight != (held ? belt.Item.Weight : 0))
            throw new InvalidOperationException($"Guild race state mismatch for {me.Id}, expected stored={stored} held={held} pending={pending}.");
    }

    private void VerifyGuildRace()
    {
        var me = GameScene.User;
        var scene = GameScene.Scene;
        var guild = scene.GuildDialog;
        if (me.Id != (int)Expected + 1 || me.Class != Expected || me.Name != "初行者" + (int)Expected)
            throw new InvalidOperationException("Incorrect guild race character.");
        var vault = guild.StorageGrid[RaceSlot];
        var belt = scene.BeltDialog.Grid[(int)me.Id];
        switch (step)
        {
            case 11:
                if (me.GuildName != "山海" || guild.MemberCount != 2)
                    throw new InvalidOperationException("Expected two members of the test guild.");
                CMain_KeyDown(this, new KeyEventArgs(Keys.G));
                CMain_KeyUp(this, new KeyEventArgs(Keys.G));
                AccountAdvance(12);
                break;
            case 12:
                if (!guild.Visible) throw new InvalidOperationException("Missing guild dialog.");
                AccountClick(guild.StorageButton);
                AccountAdvance(13);
                break;
            case 13:
                if (vault.Item == null) return;
                if (guild.StorageIndex < 6)
                {
                    AccountClick(guild.StorageDownButton);
                    AccountAdvance(13);
                    return;
                }
                CheckRaceCells(true, false, false);
                AccountClick(vault);
                if (GameScene.SelectedCell != vault) throw new InvalidOperationException("Vault selection failed.");
                Network.Received += ObserveGuildRace;
                Console.WriteLine("GUILD_RACE_READY");
                raceArm = Task.Run(Console.ReadLine);
                AccountAdvance(14);
                break;
            case 14:
                if (!raceArm.IsCompleted) return;
                if (raceArm.Result != "ARM" || GameScene.SelectedCell != vault)
                    throw new InvalidOperationException("Missing arm command or vault selection.");
                // Pause only the two offscreen test frames until both clients
                // have selected the stack. Neither can apply a reply before clicking.
                Console.WriteLine("GUILD_RACE_ARMED");
                if (Task.Run(Console.ReadLine).WaitAsync(TimeSpan.FromSeconds(4)).GetAwaiter().GetResult() != "TAKE")
                    throw new InvalidOperationException("Missing simultaneous withdrawal command.");
                Transfer(true, 15);
                break;
            case 15:
                if (raceRejected)
                {
                    CommitChatText(Window, "/");
                    AccountAdvance(16);
                }
                else if (raceWhisper) Transfer(false, 18);
                break;
            case 16:
                var editor = scene.ChatDialog.ChatTextBox.TextBox;
                if (!editor.Focused || editor.Text != "/") throw new InvalidOperationException("Missing whisper focus.");
                CommitChatText(editor, $"{RacePeer} {RaceMessage}");
                PressChatKey(editor, AI.Key.Enter);
                AccountAdvance(17);
                break;
            case 17:
                if (raceReturned) Transfer(true, 18);
                break;
            case 18:
                if (!raceRetried) return;
                CheckRaceCells(false, me.Id != raceWinner, false);
                Network.Received -= ObserveGuildRace;
                Console.WriteLine($"GUILD_RACE_RESULT winner={raceWinner} own={me.Id} rejected={raceRejected} whisper={raceWhisper} retry={raceRetried}");
                Passed(me);
                break;
        }

        void Transfer(bool take, int target)
        {
            CheckRaceCells(take, !take, false);
            var from = take ? vault : belt;
            if (GameScene.SelectedCell != from) AccountClick(from);
            if (GameScene.SelectedCell != from) throw new InvalidOperationException("Transfer source not selected.");
            AccountClick(take ? belt : vault);
            CheckRaceCells(take, !take, true);
            AccountAdvance(target);
            next = Time + SystemInformation.DoubleClickTime + 1;
        }
    }
}
