// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirNetwork;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using S = ServerPackets;

namespace Client;

public partial class CMain
{
    private S.UserInformation initialPlayer;
    private bool registered, created, statsReceived;
    private int rejectedJobs;

    private void ObserveCreation(Packet packet)
    {
        switch (packet)
        {
            case S.NewAccount a when a.Result == 8: registered = true; break;
            case S.NewAccount a: throw new InvalidOperationException($"Registration rejected: {a.Result}");
            case S.Login l: throw new InvalidOperationException($"Login rejected: {l.Result}");
            case S.NewCharacter { Result: 3 } when step == 9:
                rejectedJobs++;
                break;
            case S.BaseStatsInfo stats:
                statsReceived = stats.Stats.Job == initialPlayer?.Class;
                break;
            case S.NewCharacter c: throw new InvalidOperationException($"Character rejected: {c.Result}");
            case S.NewCharacterSuccess c:
                if (c.CharInfo.Level != 0) throw new InvalidOperationException("Character initialized before first login.");
                created = true;
                break;
            case S.StartGame s when s.Result != 4: throw new InvalidOperationException($"Start rejected: {s.Result}");
            case S.UserInformation info: initialPlayer = info; break;
        }
    }

    // Exercise unmodified account and character packets on a fresh temporary
    // profile. Only --verify-session account lifecycle checks invoke this driver.
    private void VerifyNewPlayer()
    {
        if (!Program.Local || Program.QuickPlay || (!Program.OwnsWorld && !Program.VerifyGuildRace) || Settings.IPAddress != "127.0.0.1")
            throw new InvalidOperationException("Expected isolated local account server.");
        if (!loginCaptured)
        {
            Network.Received += ObserveCreation;
            if (Program.VerifyWarehouse) Network.Received += ObserveWarehouse;
            if (Program.VerifySession == "equip") Network.Received += ObserveEquipment;
            loginCaptured = true;
        }
        if (Time < next) return;
        bool resume = Program.VerifySession != "create";
        bool inventoryRun = Program.VerifySession is "equip" or "return-equip";
        string id = Program.VerifyGuildRace ? $"G{(int)Expected + 1}{Program.GuildRaceSuffix}" : "Test" + Expected;
        const string password = "Example12";
        string name = "初行者" + (int)Expected;
        var gender = Expected is MirClass.Wizard or MirClass.Assassin ? MirGender.Female : MirGender.Male;

        if (Program.VerifyWarehouse && step >= 8)
        {
            VerifyWarehouse(name);
            return;
        }
        if (Program.VerifyGuild && step >= 11)
        {
            if (Program.VerifyGuildRace) VerifyGuildRace();
            else VerifyGuild();
            return;
        }
        if (Program.VerifySession == "chat" && step >= 11)
        {
            VerifyChat();
            return;
        }
        if (Program.VerifySession == "bag" && step >= 11)
        {
            VerifyBagTabs();
            return;
        }
        if (inventoryRun && step >= 11)
        {
            VerifyEquipment(name);
            return;
        }
        if (MirScene.ActiveScene is LoginScene login)
        {
            var backdrop = login.Controls.OfType<MirAnimatedControl>().First();
            var panel = backdrop.Controls.OfType<LoginScene.LoginDialog>().FirstOrDefault();
            switch (step)
            {
                case 0:
                    if (panel?.Visible != true) return;
                    if (panel.AccountIDTextBox.Text != "" || panel.PasswordTextBox.Text != "")
                        throw new InvalidOperationException("Unexpected automatic credentials.");
                    if (!resume) AccountClick(panel.AccountButton);
                    AccountAdvance(resume ? 3 : 1);
                    break;
                case 1:
                    var form = backdrop.Controls.OfType<LoginScene.NewAccountDialog>().Single();
                    form.AccountIDTextBox.Text = id;
                    form.Password1TextBox.Text = form.Password2TextBox.Text = password;
                    AccountClick(form.OKButton);
                    AccountAdvance(2);
                    break;
                case 2:
                    if (!registered) return;
                    AccountClick(login.Controls.OfType<MirMessageBox>().Single().OKButton);
                    AccountAdvance(3);
                    break;
                case 3:
                    panel.AccountIDTextBox.Text = id;
                    panel.PasswordTextBox.Text = password;
                    AccountClick(panel.OKButton);
                    AccountAdvance(4);
                    break;
            }
            return;
        }
        if (MirScene.ActiveScene is SelectScene select)
        {
            switch (step)
            {
                case 4:
                    if (resume) { AccountAdvance(7); break; }
                    if (select.Characters.Count != 0 || select.StartGameButton.Enabled)
                        throw new InvalidOperationException("New account contains preset characters.");
                    AccountClick(select.NewCharacterButton);
                    AccountAdvance(Expected == MirClass.Warrior && Program.CheckRestrictedJobs ? 10 : 5);
                    break;
                case 10:
                    var attempt = select.Controls.OfType<NewCharacterDialog>().Single();
                    attempt.NameTextBox.Text = name;
                    AccountClick(rejectedJobs == 0 ? attempt.AssassinButton : attempt.ArcherButton);
                    AccountClick(attempt.OKButton);
                    AccountAdvance(9);
                    break;
                case 9:
                    if (created) throw new InvalidOperationException("Restricted class was created.");
                    if (select.Controls.OfType<MirMessageBox>().SingleOrDefault() is not { } warning) return;
                    AccountClick(warning.OKButton);
                    if (rejectedJobs == 2) Console.WriteLine("RESTRICTED_JOBS_PASS Assassin Archer");
                    AccountAdvance(rejectedJobs == 2 ? 5 : 10);
                    break;
                case 5:
                    var dialog = select.Controls.OfType<NewCharacterDialog>().Single();
                    AccountClick(Expected switch
                    {
                        MirClass.Warrior => dialog.WarriorButton,
                        MirClass.Wizard => dialog.WizardButton,
                        MirClass.Taoist => dialog.TaoistButton,
                        MirClass.Assassin => dialog.AssassinButton,
                        MirClass.Archer => dialog.ArcherButton,
                        _ => throw new InvalidOperationException()
                    });
                    AccountClick(gender == MirGender.Male ? dialog.MaleButton : dialog.FemaleButton);
                    dialog.NameTextBox.Text = name;
                    AccountClick(dialog.OKButton);
                    AccountAdvance(6);
                    break;
                case 6:
                    if (!created) return;
                    AccountClick(select.Controls.OfType<MirMessageBox>().Single().OKButton);
                    AccountAdvance(7);
                    break;
                case 7:
                    if (!MirGraphics.Libraries.Loaded) return;
                    if (Program.VerifyWarehouse || Program.VerifySession == "return-equip")
                    {
                        if (select.Characters.Count != 2) throw new InvalidOperationException("Second character missing on restart.");
                        SelectCharacter(select, Program.VerifySession == "store" ? WarehouseDonor : name);
                        AccountAdvance(8);
                        break;
                    }
                    if (select.Characters.Single().Name != name || !select.StartGameButton.Enabled)
                        throw new InvalidOperationException("Selection does not contain the created character.");
                    AccountClick(select.StartGameButton);
                    AccountAdvance(8);
                    break;
            }
            return;
        }
        if (step != 8 || !statsReceived || MirScene.ActiveScene is not GameScene game || GameScene.User is not { } me ||
            game.MapControl?.Width is not > 0 || initialPlayer is not { } p) return;
        if (Program.VerifyGuild)
        {
            Network.Received -= ObserveCreation;
            AccountAdvance(11);
            return;
        }
        if (Program.VerifySession == "return-equip")
        {
            if (Progress(me, game) != File.ReadAllText(Path.Combine(Program.VerifyRoot, "equip", Expected.ToString(), "progress.json")))
                throw new InvalidOperationException("Equipment or inventory changed after server restart.");
            Console.WriteLine("EQUIPMENT_RESTORE_PASS");
            Network.Received -= ObserveCreation;
            Passed(me);
            return;
        }
        if (registered == resume || created == resume || p.Name != name || p.Gender != gender || p.Class != Expected ||
            p.Level != 1 || p.Experience != 0 || p.Gold != 0 || p.Credit != 0 || p.Magics.Count != 0 || p.HP <= 0 ||
            !p.Inventory.Any(i => i != null) || p.Equipment.Any(i => i != null) ||
            me.Name != p.Name || me.Level != p.Level || me.Class != p.Class || me.Gender != p.Gender ||
            me.HP != p.HP || me.MP != p.MP || me.Stats[Stat.HP] != p.HP || me.Stats[Stat.MP] != p.MP ||
            me.CoreStats.Job != Expected || me.MaxExperience != p.MaxExperience || GameScene.Gold != p.Gold || me.Magics.Count != p.Magics.Count)
            throw new InvalidOperationException($"Unexpected start: {p.Name} {p.Class} lv={p.Level} hp={p.HP} mp={p.MP} gold={p.Gold} skills={p.Magics.Count}");
        string previous = Program.VerifySession == "return-bag" ? "bag" : "create";
        if (resume && Progress(me, game) != File.ReadAllText(Path.Combine(Program.VerifyRoot, previous, Expected.ToString(), "progress.json")))
            throw new InvalidOperationException("Character progress changed on restart.");
        if (Program.VerifySession == "chat")
        {
            Network.Received -= ObserveCreation;
            Network.Received += ObserveChat;
            AccountAdvance(11);
            return;
        }
        if (Program.VerifySession == "bag")
        {
            Network.Received -= ObserveCreation;
            Network.Received += ObserveBagMove;
            CMain_KeyDown(this, new KeyEventArgs(Keys.I));
            CMain_KeyUp(this, new KeyEventArgs(Keys.I));
            AccountAdvance(11);
            return;
        }
        if (inventoryRun)
        {
            created = false;
            AccountAdvance(11);
            return;
        }
        Network.Received -= ObserveCreation;
        // Let the integration runner compare received coefficients with the
        // installation's actual INI files independently of the server loader.
        var stats = me.CoreStats.Stats.ToDictionary(s => s.Type.ToString(), s => new
        {
            Formula = s.FormulaType.ToString(), s.Base, s.Gain, s.GainRate, s.Max
        });
        Console.WriteLine("START_STATS " + System.Text.Json.JsonSerializer.Serialize(stats));
        Console.WriteLine($"NEW_PLAYER_PASS {Program.VerifySession} {p.Class} lv={p.Level} hp={p.HP} mp={p.MP} maxXP={p.MaxExperience} gold={p.Gold} skills={p.Magics.Count} bag={string.Join(",", me.Inventory.Where(i => i != null).Select(i => i.Info.Name))}");
        Passed(me);
    }
}
