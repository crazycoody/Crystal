// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

Console.OutputEncoding = new System.Text.UTF8Encoding(false);
try { return MainProgram(args); }
catch (Exception e)
{
    Console.Error.WriteLine(e);
    string message = e switch
    {
        InvalidDataException or ArgumentException => e.Message,
        UnauthorizedAccessException => "无法访问数据库或存档目录，请检查权限。",
        IOException when e.InnerException != null => e.Message,
        IOException => "本机服读写失败，请检查存档和数据库目录。",
        _ => "本机服启动或运行失败，请查看日志。"
    };
    Console.WriteLine("ERROR " + message.Replace('\n', ' ').Replace('\r', ' '));
    return 1;
}

static int MainProgram(string[] args)
{
    if (args.Length == 0 || !File.Exists(args[0]))
        throw new ArgumentException("请指定有效的客户端程序。");
    string binary = Path.GetFullPath(args[0]);
    string? database = null, saveDir = null;
    bool watchInput = false, training = false, verifyFixture = false, verifyHunt = false, verifyRevive = false, legacy = false;
    var options = new Queue<string>(args.Skip(1));
    ushort port = 17000;
    if (options.TryPeek(out var first) && !first.StartsWith("--") &&
        (!ushort.TryParse(options.Dequeue(), out port) || port is > 0 and < 1024))
        throw new ArgumentException("请使用端口 0 或 1024 至 65535。");

    while (options.TryDequeue(out string? option))
    {
        if (option == "--stdio") watchInput = true;
        else if (option == "--legacy") legacy = true;
        else if (option == "--training") training = true;
        else if (option == "--verify-fixture") verifyFixture = true;
        else if (option == "--verify-hunt") verifyHunt = true;
        else if (option == "--verify-revive") verifyRevive = true;
        else if (option == "--save-dir" && options.TryDequeue(out string? target))
        {
            if (!Path.IsPathFullyQualified(target))
                throw new ArgumentException("请使用存档目录的绝对路径。");
            saveDir = Path.GetFullPath(target);
        }
        else if (option == "--database" && options.TryDequeue(out string? root))
        {
            database = Path.GetFullPath(root);
            if (Directory.Exists(Path.Combine(database, "Jev")))
                database = Path.Combine(database, "Jev");
            if (!File.Exists(Path.Combine(database, "Server.MirDB")) || !File.Exists(Path.Combine(database, "Maps", "0.map")))
                throw new ArgumentException("Jev 数据库缺少 Server.MirDB 或 Maps/0.map。");
        }
        else throw new ArgumentException("本机服启动参数无效或不完整。");
    }
    if (saveDir != null && database == null) throw new ArgumentException("存档模式需要指定 Jev 数据库。");
    if (legacy && (database == null || saveDir == null || training || verifyFixture || verifyHunt || verifyRevive))
        throw new ArgumentException("--legacy 只允许使用 Jev 数据库和已有的五角色存档。");
    if (legacy && !File.Exists(Path.Combine(saveDir!, "save.json")))
        throw new InvalidDataException("未找到已有的五角色存档。");

    if (verifyHunt && (database == null || !watchInput || training))
        throw new ArgumentException("狩猎验收需要 Jev 数据库、--stdio 和独立验收环境。");
    if (verifyRevive && (database == null || !watchInput || saveDir == null || training || verifyHunt || verifyFixture))
        throw new ArgumentException("复活验收需要 Jev 数据库、--stdio 和新的独立 --save-dir。");
    var mode = legacy ? WorldMode.Legacy : verifyRevive ? WorldMode.Revive : verifyHunt ? WorldMode.Hunt : verifyFixture ? WorldMode.Verify :
        training || database == null ? WorldMode.Training : WorldMode.Normal;

    using var save = saveDir == null ? null : new LocalSave(saveDir, database!, mode == WorldMode.Normal);
    string original = Environment.CurrentDirectory;
    var directory = Directory.CreateTempSubdirectory("crystal-macworld-");
    try
    {
        Environment.CurrentDirectory = directory.FullName;
        if (mode == WorldMode.Normal)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            JevDefaults.Prepare(database!);
        }
        return Run(binary, port, watchInput, database, mode, save);
    }
    finally
    {
        Environment.CurrentDirectory = original;
        directory.Delete(true);
    }
}

static int Run(string binary, ushort port, bool watchInput, string? database, WorldMode mode, LocalSave? save)
{
    Packet.IsServer = true;
    Settings.Load();
    Settings.IPAddress = "127.0.0.1";
    Settings.Port = port;
    // Only the local, pipe-owned helper reconnects immediately after character
    // selection. Keep the standalone and public server cooldowns unchanged.
    if (watchInput && port == 0)
    {
        Settings.IPBlockSeconds = 1;
        if (mode != WorldMode.Normal) Settings.AllowedResolution = 1920;
    }
    Settings.StartHTTPService = false;
    Settings.CheckVersion = true;
    Settings.LoadVersion(new[] { binary });
    if (Settings.VersionHashes.Count != 1) throw new InvalidOperationException("Missing client build");
    Settings.Multithreaded = false; // Required by ConfigureOnDemandMaps.
    if (mode != WorldMode.Normal)
    {
        Settings.AllowStartGame = true;
        Settings.AllowNewAccount = false;
        Settings.AllowNewCharacter = false;
        Settings.AllowDeleteCharacter = false;
        Settings.AllowChangePassword = false;
        Settings.EnforceDBChecks = false; // Also supports an empty training database.
        Settings.MonsterRarityEnabled = false;
        if (save != null) Settings.ArchiveInactiveCharacterAfterMonths = 1200;
    }
    else JevDefaults.Report();

    var world = Envir.Main;
    Seed(world, database, mode, save);
    using var shutdown = new ManualResetEventSlim();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; shutdown.Set(); };
    using var term = OperatingSystem.IsWindows() ? null : PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
    {
        context.Cancel = true;
        shutdown.Set();
    });
    if (watchInput)
    {
        // Redirected stdin closes even if the client crashes. No orphan server.
        new Thread(() =>
        {
            try
            {
                while (Console.Read() != -1) { }
            }
            catch (IOException) { }
            try { shutdown.Set(); }
            catch (ObjectDisposedException) { }
        }) { IsBackground = true }.Start();
    }
    bool ready = false;
    Exception? saveError = null;
    if (save != null)
    {
        world.AccountCheckpoint = () =>
        {
            if (!Volatile.Read(ref ready) || saveError != null) return;
            try { save.Commit(world.SerializeAccounts()); }
            catch (Exception e)
            {
                saveError = e;
                shutdown.Set();
            }
        };
    }
    world.Start(statusPortEnabled: false, yieldBetweenTicks: true);
    try
    {
        long lastTick = -1;
        int stalls = 0;
        while (!shutdown.Wait(100))
        {
            while (MessageQueue.Instance.MessageLog.TryDequeue(out string? message))
                Console.Error.Write(message);
            if (!ready && world.GameEndPoint is { } endpoint)
            {
                string[] profiles = mode == WorldMode.Normal ? ["ACCOUNTS"] : DescribeProfiles(world).ToArray();
                save?.Commit(File.ReadAllBytes(Envir.AccountPath));
                if (watchInput && database == null && mode == WorldMode.Verify)
                    Console.WriteLine("FIXTURE_ROOT " + Environment.CurrentDirectory);
                foreach (string line in profiles) Console.WriteLine(line);
                Console.WriteLine($"READY {endpoint}");
                Volatile.Write(ref ready, true);
            }
            if (!world.Running || (ready && world.GameEndPoint == null) || (lastTick == world.Time && ++stalls >= 100))
                throw new InvalidDataException("本机服停止响应，请检查存档及服务端日志。");
            if (lastTick != world.Time) stalls = 0;
            lastTick = world.Time;
        }
    }
    finally
    {
        world.Stop();
    }
    if (saveError != null) throw new IOException("自动存档失败，本机服已停止。", saveError);
    if (save != null && ready)
    {
        try { save.Commit(world.SerializeAccounts()); }
        catch (Exception e) { throw new IOException("退出存档失败，请检查磁盘空间及存档。", e); }
    }
    return 0;
}

static (string ID, string Name, MirClass Job, Spell Skill)[] Profiles() =>
[
    ("crystal01", "Aster", MirClass.Warrior, Spell.HalfMoon),
    ("crystal02", "Ember", MirClass.Wizard, Spell.FireBall),
    ("crystal03", "Sage", MirClass.Taoist, Spell.Healing),
    ("crystal04", "Shade", MirClass.Assassin, Spell.DoubleSlash),
    ("crystal05", "Rowan", MirClass.Archer, Spell.StraightShot)
];

static IEnumerable<string> DescribeProfiles(Envir world)
{
    var profiles = Profiles();
    if (world.AccountList.Count != profiles.Length)
        throw new InvalidDataException("本机存档账号数量异常。");
    foreach (var (id, name, job, spell) in profiles)
    {
        var account = world.AccountList.FirstOrDefault(a => a.AccountID == id);
        if (account == null || account.Characters.Count != 1)
            throw new InvalidDataException("本机存档缺少角色。");
        var player = account.Characters[0];
        var map = world.GetMap(player.CurrentMapIndex);
        var point = player.CurrentLocation;
        if (player.Name != name || player.Class != job || player.Level < 1 ||
            map == null || !map.ValidPoint(point) || player.Deleted)
            throw new InvalidDataException("本机存档角色或地图位置无效。");
        var key = player.Magics.FirstOrDefault(m => m.Spell == spell)?.Key ?? 0;
        yield return $"PROFILE {job} {name} {player.Level} {account.Gold} {map.Info.FileName} {point.X} {point.Y} {key}";
    }
}

static MapInfo CreateMap(Envir world)
{
    // Loading a fresh database populates the original server's default spells.
    if (!world.LoadDB()) throw new InvalidDataException("Could not initialize the temporary world.");
    // Crystal map v100, all cells walkable. No proprietary map or library data.
    const short size = 64;
    var map = new MapInfo { Index = ++world.MapIndex, FileName = "MacWorld", Title = "MacWorld" };
    Directory.CreateDirectory(Settings.MapPath);
    using (var writer = new BinaryWriter(File.Create(Path.Combine(Settings.MapPath, map.FileName + ".map"))))
    {
        writer.Write(new byte[] { 1, 0, 0x43, 0x23 });
        writer.Write(size);
        writer.Write(size);
        writer.Write(new byte[size * size * 26]);
    }
    var bind = new Point(28, 28);
    map.SafeZones.Add(new SafeZoneInfo { Location = bind, Size = 1, StartPoint = true, Info = map });
    world.MapInfoList.Add(map);
    return map;
}

static void RepairJevCopies()
{
    // QuestInfo reads its script during LoadDB. On Unix the backslash stored in
    // Jev v111 is a literal part of the directory name, so supply a local alias.
    string quest = Path.Combine(Settings.QuestPath, "PrajnaIsland", "PIVillage", "2.txt");
    string alias = Path.Combine(Settings.QuestPath, @"PrajnaIsland\PIVillage", "2.txt");
    if (File.Exists(quest) && !File.Exists(alias))
    {
        Directory.CreateDirectory(Path.GetDirectoryName(alias)!);
        File.Copy(quest, alias);
        Console.Error.WriteLine($"Jev fixture: copied {quest} to {alias} for the Save Prajna quest.");
    }

    foreach (string name in new[] { "HiGreatGhoul.txt", "HiGreatGhoul0.txt" })
    {
        string file = Path.Combine(Settings.DropPath, name);
        if (!File.Exists(file)) continue;
        var lines = File.ReadAllLines(file);
        int line = Array.IndexOf(lines, "1/1RedDagger Q");
        if (line < 0) continue;
        lines[line] = "1/1 RedDagger Q";
        File.WriteAllLines(file, lines);
        Console.Error.WriteLine($"Jev fixture: {name} line {line + 1}: '1/1RedDagger Q' -> '{lines[line]}'.");
    }
}

static void ResolveJevDrops(Envir world, EnumerationOptions files)
{
    // DropInfo.Load creates an empty template for an unknown file. Match the
    // actual local copy before loading, including Jev's Windows separators.
    var paths = Directory.EnumerateFiles(Settings.DropPath, "*.txt", files)
        .Select(path => Path.GetRelativePath(Settings.DropPath, path))
        .ToDictionary(path => path.Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
    int resolved = 0;
    foreach (var monster in world.MonsterInfoList)
    {
        if (string.IsNullOrEmpty(monster.DropPath)) continue;
        string key = monster.DropPath.Replace('\\', '/') + ".txt";
        if (!paths.TryGetValue(key, out var file))
            throw new InvalidDataException($"Jev 缺少怪物 {monster.Name} 的掉落表 {key}。");
        monster.DropPath = Path.ChangeExtension(file, null);
        resolved++;
    }
    Console.Error.WriteLine($"Jev: resolved {resolved} monster drop paths in the temporary copy.");
}

static MapInfo LoadJev(Envir world, string database, WorldMode mode)
{
    // Import Jev into a temporary server. Keep the original account
    // store, setup, global scripts and save files entirely out of the process.
    var files = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
    foreach (var folder in new[] { "Quests", "Routes", "Drops", "Recipe", Path.Combine("SystemScripts", "SharedNPCS") })
    {
        var source = Path.Combine(database, "Envir", folder);
        if (!Directory.Exists(source)) continue;
        foreach (string file in Directory.EnumerateFiles(source, "*.txt", files))
        {
            string copy = Path.Combine(Settings.EnvirPath, folder, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            JevMaps.CopyToWorld(file, copy);
        }
    }
    RepairJevCopies();
    JevMaps.CopyToWorld(Path.Combine(database, "Server.MirDB"), Envir.DatabasePath);
    if (!world.LoadDB()) throw new InvalidDataException("Unsupported Crystal database");
    // Jev v111's stored high-water marks can be lower than live record IDs.
    world.MonsterIndex = Math.Max(world.MonsterIndex, world.MonsterInfoList.Max(m => m.Index));
    world.RespawnIndex = Math.Max(world.RespawnIndex, world.MapInfoList.SelectMany(m => m.Respawns).Max(r => r.RespawnIndex));

    ResolveJevDrops(world, files);
    JevMaps.Configure(world, database, files);
    if (mode == WorldMode.Normal) JevDefaults.ResolveScripts();
    var map = world.MapInfoList.Single(m => m.FileName == "0");
    var village = map.SafeZones.First(z => z.StartPoint).Location;
    if (mode is WorldMode.Training or WorldMode.Verify)
    {
        // Nearby guards kill non-pet monsters in one hit, including Quartz.
        int removed = map.Respawns.RemoveAll(r => Functions.InRange(r.Location, village, 24 + r.Spread) &&
            world.GetMonsterInfo(r.MonsterIndex)?.AI is 6 or 57 or 113);
        Console.Error.WriteLine($"Training: skipped {removed} guard groups near {village}.");
    }
    if (mode == WorldMode.Verify)
        ClearTestArea(map, village, 6);

    if (mode != WorldMode.Normal)
    {
        world.ConquestInfoList.Clear();
        world.DragonInfo.Enabled = false;
    }
    return map;
}

static void ClearTestArea(MapInfo map, Point center, int radius)
{
    // Include the whole spawn square and room for wandering monsters.
    const int wanderingBuffer = 24;
    int removed = map.Respawns.RemoveAll(r =>
        Functions.InRange(r.Location, center, r.Spread + radius + wanderingBuffer));
    Console.Error.WriteLine($"Verification only: skipped {removed} Bichon spawn groups near {center}.");
}

static Point PrepareHunt(Envir world, MapInfo map)
{
    // The real Jev BugBat fights, dies, grants XP and drops its own loot.
    // Only this run's respawn and one probability in the temporary file change.
    var player = new Point(296, 632);
    var target = new Point(304, 632);
    var bat = world.MonsterInfoList.Single(m => m.Name == "BugBat");
    string path = Path.Combine(Settings.DropPath, bat.DropPath + ".txt");
    string[] lines = File.ReadAllLines(path);
    int line = Array.FindIndex(lines, text => text.Trim() == "1/30 BugShell");
    if (line < 0 || DropInfo.FromLine(lines[line])?.Item?.Name != "BugShell")
        throw new InvalidDataException("狩猎验收需要 Jev 的 BugBat 掉落表与 BugShell 物品。");
    lines[line] = "1/1 BugShell";
    File.WriteAllLines(path, lines);
    ClearTestArea(map, player, 8);
    map.Respawns.Add(new RespawnInfo
    {
        MonsterIndex = bat.Index, Location = target,
        RespawnIndex = ++world.RespawnIndex, Count = 1, Delay = 1
    });
    Console.Error.WriteLine($"Hunt verification only: {bat.Name} at {target}, player at {player}, BugShell 1/30 -> 1/1.");
    return player;
}

static Point PrepareRevive(Envir world, MapInfo map)
{
    // Both cells are outside Bichon's safe zone. Leave the village binding
    // intact so the normal TownRevive request returns the player to safety.
    var player = new Point(296, 632);
    var attacker = world.MonsterInfoList.Single(m => m.Name == "EvilSnake");
    var location = new Point(297, 632);
    ClearTestArea(map, player, 8);
    map.Respawns.Add(new RespawnInfo
    {
        MonsterIndex = attacker.Index, Location = location,
        RespawnIndex = ++world.RespawnIndex, Count = 1, Delay = 1
    });
    Console.Error.WriteLine($"Revive verification only: {attacker.Name} at {location}, player at {player}, initial HP 1.");
    return player;
}

static void AddTrainingTargets(Envir world, MapInfo map, Point spawn)
{
    // Stationary server targets make repeatable melee checks possible even at
    // the Jev village spawn. Retain the original surrounding NPCs and monsters.
    var monster = new MonsterInfo
    {
        Index = ++world.MonsterIndex, Name = "Quartz", Image = Monster.Scarecrow,
        AI = 13, ViewRange = 0, Level = 1, Experience = 10
    };
    monster.Stats[Stat.HP] = 1500;
    world.MonsterInfoList.Add(monster);
    foreach (var delta in new[] { new Size(1, 0), new Size(-3, 2), new Size(4, -2) })
        map.Respawns.Add(new RespawnInfo
        {
            MonsterIndex = monster.Index, Location = spawn + delta,
            RespawnIndex = ++world.RespawnIndex, Count = 1, Delay = 1
        });
}

static void Seed(Envir world, string? database, WorldMode mode, LocalSave? save)
{
    MapInfo map = database == null ? CreateMap(world) : LoadJev(world, database, mode);
    // Fix lighting only in the generated verification room so frame checks
    // are independent of local time. Jev and normal training keep their lighting.
    if (database == null && mode == WorldMode.Verify) map.Light = LightSetting.Day;
    bool restored = save?.Restore() ?? false;
    if (mode == WorldMode.Legacy && !restored)
        throw new InvalidDataException("未找到已有的五角色存档。");
    if (mode == WorldMode.Hunt && restored)
        throw new InvalidDataException("狩猎验收必须使用新的独立存档。");
    if (mode == WorldMode.Revive && restored)
        throw new InvalidDataException("复活验收必须使用新的独立存档。");

    Point bind = map.SafeZones.First(zone => zone.StartPoint).Location;
    Point spawn = database == null ? new Point(32, 32) : bind;
    if (mode is WorldMode.Training or WorldMode.Verify)
        AddTrainingTargets(world, map, spawn);
    else if (mode == WorldMode.Hunt)
        spawn = PrepareHunt(world, map);
    else if (mode == WorldMode.Revive)
        spawn = PrepareRevive(world, map);

    if (database == null)
    {
        // The empty map has no item database. The original client's weapon
        // families still require an assassin blade or a bow for those classes.
        foreach (var (name, job, family) in new[]
        {
            ("TrainingBlade", RequiredClass.Assassin, 1),
            ("TrainingBow", RequiredClass.Archer, 2)
        })
        {
            world.ItemInfoList.Add(new ItemInfo
            {
                Index = ++world.ItemIndex, Name = name, Type = ItemType.Weapon,
                RequiredClass = job, Shape = (short)(family * Globals.ClassWeaponCount),
                Durability = 10000, StartItem = true
            });
        }
    }
    world.SaveDB();
    // LoadAccounts creates an empty native MirADB on the first normal start.
    // The server alone assigns a new character's level, equipment and bind.
    if (restored || mode == WorldMode.Normal) return;

    foreach (var (id, name, job, spell) in Profiles())
    {
        var account = new AccountInfo
        {
            AccountID = id, Password = "Mirror2027", Index = ++world.NextAccountID, Gold = 100_000,
            CreationIP = Settings.IPAddress, CreationDate = world.Now
        };
        var skill = new UserMagic(spell) { Key = 1 };
        // RequiredClass uses one bit per MirClass. All fixture characters are male.
        var classFlag = (RequiredClass)(1 << (int)job);
        bool Applicable(ItemInfo item) => item.RequiredClass.HasFlag(classFlag) &&
            item.RequiredGender.HasFlag(RequiredGender.Male) && item.RequiredType == RequiredType.Level;

        ushort level = skill.Info.Level1;
        if (database != null)
        {
            var book = world.ItemInfoList.FirstOrDefault(i =>
                i.Type == ItemType.Book && i.Shape == (short)spell && Applicable(i))
                ?? throw new InvalidDataException($"Missing Jev skill book for {job} / {spell}.");
            level = Math.Max(level, book.RequiredAmount);
        }

        var player = new CharacterInfo
        {
            Index = ++world.NextCharacterID, Name = name, Level = level, Class = job, Gender = MirGender.Male,
            AccountInfo = account, Heroes = new HeroInfo[1], Direction = MirDirection.Right,
            CreationIP = Settings.IPAddress, CreationDate = world.Now,
            CurrentMapIndex = map.Index, CurrentLocation = spawn,
            BindMapIndex = map.Index, BindLocation = bind,
            // Leave Sage injured so the delayed self-heal is observable.
            HP = mode == WorldMode.Revive ? 1 : job == MirClass.Taoist ? 15 : 200,
            MP = 40, HalfMoon = false, DoubleSlash = false
        };
        foreach (var item in world.ItemInfoList.Where(i => i.StartItem && Applicable(i) && i.RequiredAmount <= level))
        {
            switch (item.Type)
            {
                case ItemType.Weapon:
                    player.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(item);
                    break;
                case ItemType.Armour:
                    player.Equipment[(int)EquipmentSlot.Armour] = world.CreateFreshItem(item);
                    break;
                case ItemType.Potion:
                    player.Inventory[0] = world.CreateFreshItem(item);
                    break;
                case ItemType.Torch:
                    player.Inventory[1] = world.CreateFreshItem(item);
                    break;
            }
        }
        player.Magics.Add(skill);
        account.Characters.Add(player);
        world.AccountList.Add(account);
    }
    File.WriteAllBytes(Envir.AccountPath, world.SerializeAccounts());
}

enum WorldMode { Normal, Legacy, Training, Verify, Hunt, Revive }
