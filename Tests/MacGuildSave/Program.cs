// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Drawing;
using System.Text.Json.Nodes;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

if (args.Length is not (1 or 3 or 4 or 5) || args.Length == 5 && args[4] != "--offscreen")
    throw new ArgumentException("MacGuildSave <Jev> [<MacWorld> <Client> [<assets> [--offscreen]]]");
string[] paths = args.Take(4).Select(Path.GetFullPath).ToArray();
string database = paths[0];
string original = Environment.CurrentDirectory;
var temp = Directory.CreateTempSubdirectory("crystal-guild-test-");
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
    var bind = world.MapInfoList.Single(m => m.FileName == "0");
    var spawn = bind.SafeZones.First(s => s.StartPoint).Location;

    // These one-HP test members need a real safe zone away from monster spawns.
    // Keep the original Bichon bind and use the ordinary Mongchon map for login.
    var map = world.MapInfoList.Single(m => m.FileName == "3");
    var room = new Map(map);
    Check(!map.NoReconnect && room.Load(), "Cannot load the guild test map");
    var first = new Point(848, 674);
    var second = new Point(849, 674);
    foreach (var position in new[] { first, second })
    {
        Check(room.ValidPoint(position) && room.GetSafeZone(position) != null &&
            !map.Respawns.Any(r => Functions.InRange(r.Location, position, r.Spread + Globals.DataRange)) &&
            !world.NPCInfoList.Any(n => n.MapIndex == map.Index && n.Location == position) &&
            !map.Movements.Any(m => m.Source == position) &&
            !world.MapInfoList.SelectMany(m => m.Movements).Any(m => m.MapIndex == map.Index && m.Destination == position),
            $"Unsafe guild test position: {map.FileName} {position}");
    }
    Console.WriteLine($"GUILD_ZONE_PASS map={map.FileName} warrior={first} wizard={second} bind={spawn}");
    var account = new AccountInfo
    {
        AccountID = "TestWarrior", Password = "Example12", Index = ++world.NextAccountID, CreationIP = "127.0.0.1", CreationDate = DateTime.Now
    };
    var owner = new CharacterInfo
    {
        Index = ++world.NextCharacterID, Name = "初行者0", HP = 1, AccountInfo = account, Heroes = new HeroInfo[1],
        CreationIP = "127.0.0.1", CreationDate = DateTime.Now, LastLoginDate = DateTime.Now, LastLogoutDate = DateTime.Now,
        Level = 1, CurrentMapIndex = map.Index, CurrentLocation = first, BindMapIndex = bind.Index, BindLocation = spawn
    };
    account.Characters.Add(owner);
    world.AccountList.Add(account);
    var potion = world.ItemInfoList.First(i => i.Type == ItemType.Potion && i.StackSize >= 3 &&
        i.Weight > 0 && !i.Bind.HasFlag(BindMode.DontStore));
    var item = new UserItem(potion) { UniqueID = ++world.NextUserItemID, Count = 3 };
    using (var save = new LocalSave(root, database, true))
    {
        Check(!save.Restore(), "Expected empty save");
        save.Commit(world.SerializeAccounts());
        var guild = new GuildInfo(new PlayerObject { Info = owner }, "山海") { GuildIndex = ++world.NextGuildID, Gold = 123 };
        owner.GuildIndex = guild.GuildIndex;
        guild.Notice.Add("第一份公告");
        guild.StoredItems[111] = new GuildStorageItem { Item = item, UserId = owner.Index };
        world.GuildList.Add(guild);
        save.Commit(world.SerializeAccounts());
    }

    LocalSave Restart()
    {
        // The Mac helper always starts with a fresh working directory.
        world.GuildList.Clear();
        world.Guilds.Clear();
        if (Directory.Exists(Settings.GuildPath)) Directory.Delete(Settings.GuildPath, recursive: true);
        File.Delete(Envir.AccountPath);
        var save = new LocalSave(root, database, true);
        try
        {
            Check(save.Restore(), "Save not found");
            world.LoadAccounts();
            int count = world.GuildCount;
            world.LoadGuilds();
            Check(world.GuildList.Count == count && world.Guilds.Count == count, "Missing guild after LoadGuilds");
            return save;
        }
        catch { save.Dispose(); throw; }
    }

    void Verify(string notice, uint gold)
    {
        var guild = world.Guilds.Single().Info;
        var member = guild.Ranks.Single().Members.Single();
        var stored = guild.StoredItems[111];
        Check(guild.Name == "山海" && guild.GuildIndex == world.AccountList.Single().Characters.Single().GuildIndex &&
            member.Name == owner.Name && member.Id == owner.Index && !member.Online, "Guild membership");
        Check(stored?.Item.Info == potion && stored.Item.UniqueID == item.UniqueID &&
            stored.Item.Count == 3 && stored.UserId == owner.Index, "Guild storage");
        var expected = notice == "备份恢复" ? FullNotice() : new List<string> { notice };
        Check(guild.Notice.SequenceEqual(expected) && guild.Gold == gold, "Guild notice or gold");
    }

    using (var save = Restart())
    {
        Verify("第一份公告", 123);
        var guild = world.Guilds.Single().Info;
        guild.Notice[0] = "第二份公告";
        guild.Gold = 456;
        byte[] before = File.ReadAllBytes(adb);
        save.Commit(world.SerializeAccounts());
        Check(before.SequenceEqual(File.ReadAllBytes(adb)), "Guild-only update changed account bytes");
    }
    using (var save = Restart())
    {
        Verify("第二份公告", 456);
        world.AccountList.Single().Gold++;
        world.Guilds.Single().Info.Gold++;
        save.Commit(world.SerializeAccounts());
    }
    using (Restart()) Verify("第二份公告", 457);

    byte[] good = File.ReadAllBytes(meta);
    void Reject(Action<JsonNode> damage)
    {
        var manifest = JsonNode.Parse(good)!;
        damage(manifest);
        string broken = manifest.ToJsonString();
        File.WriteAllText(meta, broken);
        try
        {
            using var save = Restart();
            throw new InvalidOperationException("Accepted damaged guild snapshot");
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("行会"))
        {
            Check(!File.Exists(Envir.AccountPath) && File.ReadAllText(meta) == broken,
                "Damaged guild save was partially restored or overwritten");
        }
        File.WriteAllBytes(meta, good);
    }
    Reject(m => m["Guilds"]!["Files"]![0] = "AA==");
    Reject(m => m["Guilds"] = m["PreviousGuilds"]!.DeepClone());
    Reject(m => { m["Format"] = 1; m["Guilds"] = null; });
    Console.WriteLine("PASS damaged, mismatched and missing guild snapshots rejected");

    File.Copy(adb + ".bak", adb, overwrite: true);
    using (var save = Restart())
    {
        Verify("第二份公告", 456);
        world.Guilds.Single().Info.Notice = FullNotice();
        save.Commit(world.SerializeAccounts());
    }
    using (Restart()) Verify("备份恢复", 456);
    Console.WriteLine("PASS guild member, storage, guild-only changes and paired backup");
    if (paths.Length >= 3)
    {
        await RestartHelper(paths[1], paths[2], database, root);
        using (Restart()) Verify("备份恢复", 456);
        Console.WriteLine("PASS MacWorld account server restarted and retained the guild");
        if (paths.Length == 4)
        {
            // Copy only this generated account to the isolated client profile.
            string test = Path.Combine(temp.FullName, "client");
            string target = Path.Combine(test, "profile", "Saves", "Jev-Accounts");
            Directory.CreateDirectory(target);
            foreach (string file in new[] { adb, meta }) File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
            foreach (string phase in new[] { "guild", "return-guild" })
                await VerifyWindow(paths, test, phase, args.Length == 5);
            if (Directory.EnumerateFiles(test, "*.png", SearchOption.AllDirectories).Any())
                throw new InvalidDataException("Unexpected screenshot");
            Console.WriteLine("PASS original client verified guild item weight in belt and bag across restart");
        }
    }

    using (var save = Restart())
    {
        world.GuildList.Clear();
        world.Guilds.Clear();
        world.AccountList.Single().Characters.Single().GuildIndex = -1;
        save.Commit(world.SerializeAccounts());
    }
    using (Restart())
        Check(world.Guilds.Count == 0 && world.AccountList.Single().Characters.Single().GuildIndex == -1,
            "Disbanded guild reappeared");
    File.Copy(adb + ".bak", adb, overwrite: true);
    using (Restart()) Verify("备份恢复", 456);
    Console.WriteLine("PASS disband and restore pre-disband backup");

    if (paths.Length == 4)
    {
        string suffix = Guid.NewGuid().ToString("N")[..6];
        // Reuse only this run's disposable save. Each client gets a fresh profile.
        using (var save = Restart())
        {
            var guild = world.Guilds.Single().Info;
            world.AccountList.Single().AccountID = "G1" + suffix;
            var peer = new AccountInfo
            {
                AccountID = "G2" + suffix, Password = "Example12", Index = ++world.NextAccountID,
                CreationIP = "127.0.0.1", CreationDate = DateTime.Now
            };
            var wizard = new CharacterInfo
            {
                Index = ++world.NextCharacterID, Name = "初行者1", Class = MirClass.Wizard, Gender = MirGender.Female,
                HP = 1, Level = 1, AccountInfo = peer, Heroes = new HeroInfo[1], GuildIndex = guild.GuildIndex,
                CreationIP = "127.0.0.1", CreationDate = DateTime.Now, LastLoginDate = DateTime.Now, LastLogoutDate = DateTime.Now,
                CurrentMapIndex = map.Index, CurrentLocation = second, BindMapIndex = bind.Index, BindLocation = spawn
            };
            peer.Characters.Add(wizard);
            world.AccountList.Add(peer);
            guild.Ranks.Add(new GuildRank
            {
                Index = 1, Name = "Members", Options = GuildRankOptions.CanRetrieveItem | GuildRankOptions.CanStoreItem,
                Members = [new GuildMember { Name = wizard.Name, Id = wizard.Index, LastLogin = DateTime.Now }]
            });
            guild.Membercount++;
            save.Commit(world.SerializeAccounts());
        }
        int winner = await GuildRace.Run(paths, Path.Combine(temp.FullName, "pair"), root, suffix);
        // After the first winner returns the stack, the other member retries.
        // Read the real persisted records after a separate clean server restart.
        await RestartHelper(paths[1], paths[2], database, root);
        using (Restart())
        {
            var guild = world.Guilds.Single().Info;
            var members = world.AccountList.SelectMany(a => a.Characters).OrderBy(c => c.Index).ToArray();
            Check(members.Length == 2 && members.All(c => c.GuildIndex == guild.GuildIndex) &&
                guild.Membercount == 2 && guild.StoredItems.All(s => s == null), "Guild state changed after competing withdrawals");
            var ownerAfterRetry = members.Single(c => c.Index != winner);
            var held = ownerAfterRetry.Inventory[ownerAfterRetry.Index];
            Check(members.SelectMany(c => c.Inventory).Count(i => i != null) == 1 &&
                held?.UniqueID == item.UniqueID && held.ItemIndex == item.ItemIndex && held.Count == item.Count,
                "Expected exactly one original stack in the retrying member's belt");
            Console.WriteLine($"GUILD_RACE_RESTORE_PASS winner={winner} finalOwner={ownerAfterRetry.Index} id={held!.UniqueID} count={held.Count}");
        }
    }
}
finally
{
    Environment.CurrentDirectory = original;
    temp.Delete(recursive: true);
}

// Exactly one page exercises the zero-scroll boundary in the original dialog.
static List<string> FullNotice() => ["备份恢复", .. Enumerable.Range(2, 24).Select(i => $"行会公告 {i}")];

static void Check(bool success, string message)
{
    if (!success) throw new InvalidDataException(message);
}

// The client path is read by the helper for version validation. No game window is opened.
static async Task RestartHelper(string helper, string client, string database, string save)
{
    using var server = Process.Start(new ProcessStartInfo(helper)
    {
        UseShellExecute = false,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        ArgumentList = { client, "0", "--stdio", "--database", database, "--save-dir", save }
    }) ?? throw new InvalidOperationException("MacWorld did not start");
    try
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        string? mode = await server.StandardOutput.ReadLineAsync(timeout.Token);
        string? ready = await server.StandardOutput.ReadLineAsync(timeout.Token);
        Check(mode == "ACCOUNTS" && ready?.StartsWith("READY 127.0.0.1:") == true, $"MacWorld: {mode} {ready}");
        server.StandardInput.Close();
        await server.WaitForExitAsync(timeout.Token);
        Check(server.ExitCode == 0, $"MacWorld exit {server.ExitCode}");
    }
    finally
    {
        if (!server.HasExited)
        {
            server.Kill();
            await server.WaitForExitAsync();
        }
    }
}

static async Task VerifyWindow(string[] paths, string root, string phase, bool offscreen)
{
    var start = new ProcessStartInfo(paths[2])
    {
        UseShellExecute = false,
        ArgumentList = { "--verify", root, "--verify-session", phase, "--class", "Warrior",
            "--metrics-only", "--database", paths[0], "--assets", paths[3] }
    };
    start.Environment["CRYSTAL_LOCAL_SERVER"] = paths[1];
    if (offscreen) start.ArgumentList.Add("--offscreen");
    using var client = Process.Start(start) ?? throw new InvalidOperationException("Client did not start");
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(100));
    try
    {
        await client.WaitForExitAsync(timeout.Token);
        Check(client.ExitCode == 0 && File.Exists(Path.Combine(root, phase, "Warrior", "progress.json")),
            $"Guild verification failed at {phase}");
    }
    finally
    {
        if (!client.HasExited)
        {
            client.Kill(entireProcessTree: true);
            await client.WaitForExitAsync();
        }
    }
}
