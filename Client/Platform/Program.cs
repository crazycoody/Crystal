using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Styling;
using Avalonia.Headless;
using Avalonia;
using System.Net;

namespace Client;

internal sealed class Program : Avalonia.Application
{
    internal static CMain Form;
    internal static string LastError;
    internal static string Database;
    internal static string Verify;
    internal static bool VerificationPassed;
    internal static bool MetricsOnly, CheckRestrictedJobs;
    private static ClientAssets assets;
    private static bool manageAssets;
    internal static WorldDirectory Worlds { get; private set; }
    private static string[] pendingLaunch;
    private static string databasePrompt;
    private static string missingAssets;
    // Only the automated fixtures opt in. Never silently substitute world art in a game.
    internal static bool TestArtwork;
    internal static string AssetRoot
    {
        get => assets?.Root;
        set => assets = value == null ? null : new ClientAssets(value);
    }
    internal static string AssetPath(string path) => assets?.Resolve(path) ?? path;
    internal static bool Local, Training;
    // Only old five-character saves and explicit training/test fixtures skip account entry.
    internal static bool QuickPlay;
    internal static MirClass? RequestedClass;
    internal static MirClass LocalClass;
    internal static string SaveDirectory;
    internal static string VerifySession, VerifyRoot;
    internal static bool VerifySmoke => VerifySession == "smoke";
    internal static bool VerifyWarehouse => VerifySession is "store" or "withdraw" or "return-withdraw";
    internal static string GuildRaceSuffix { get; private set; }
    internal static bool VerifyGuildRace => VerifySession == "guild-race";
    internal static bool VerifyGuild => VerifyGuildRace || VerifySession is "guild" or "return-guild";
    internal static bool VerifyAccounts => VerifyGuild || VerifyWarehouse || VerifySession is "create" or "rejoin" or "chat" or "bag" or "return-bag" or "equip" or "return-equip";
    private static string startupFailure;
    private static LocalWorld world;
    internal static LocalProfile Profile(MirClass job) => world?.Profile(job);
    internal static void UpdateProfile(LocalProfile profile) => world?.UpdateProfile(profile);
    internal static bool OwnsWorld => world != null;
    internal static void StopWorld() => world?.Dispose();

    [STAThread]
    public static int Main(string[] args)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        string Option(string flag)
        {
            int i = Array.IndexOf(args, flag);
            return i >= 0 && i + 1 < args.Length ? Path.GetFullPath(args[i+1]) : null;
        }

        if (args.Contains("--asset-store"))
        {
            var store = Option("--asset-store");
            if (store == null) return 2;
            AssetManager.SetStore(Path.TrimEndingDirectorySeparator(store));
        }
        int check = Array.IndexOf(args, "--check-patch");
        if (check >= 0)
        {
            string source = check + 1 < args.Length && !args[check + 1].StartsWith("--")
                ? args[check + 1] : AssetSource.CrystalHost;
            return AssetManager.UpdateFromConsole(source, preview: true, listFiles: args.Contains("--list-files"));
        }
        int update = Array.IndexOf(args, "--update-assets");
        if (update >= 0)
        {
            if (update + 1 == args.Length || args[update + 1].StartsWith("--") || args.Contains("--assets"))
            {
                Console.Error.WriteLine("Use --update-assets <patch folder, HTTPS URL or launcher INI> [--asset-store <cache>]");
                return 2;
            }
            return AssetManager.UpdateFromConsole(args[update + 1]);
        }

        Packet.IsServer = false;
        Verify = VerifyRoot = Option("--verify");
        MetricsOnly = Verify != null && args.Contains("--metrics-only");
        int session = Array.IndexOf(args, "--verify-session");
        if (session >= 0)
        {
            if (Verify == null || session + 1 == args.Length || args[session + 1] is not ("smoke" or "buy-used" or "return-used" or "guild-race" or "guild" or "return-guild" or "store" or "withdraw" or "return-withdraw" or "play" or "resume" or "reward" or "enter" or "leave" or "cave" or "hunt" or "return-hunt" or "revive" or "return-revive" or "switch" or "account" or "create" or "rejoin" or "chat" or "bag" or "return-bag" or "equip" or "return-equip"))
                throw new ArgumentException("--verify-session requires --verify <test directory> and play | resume | reward | enter | leave | cave | hunt | return-hunt | revive | return-revive | switch | account | create | rejoin | chat | bag | return-bag | equip | return-equip | buy-used | return-used | guild-race | guild | return-guild | store | withdraw | return-withdraw | smoke.");
            VerifySession = args[session + 1];
            CheckRestrictedJobs = VerifySession == "create" && args.Contains("--verify-restricted-jobs");
        }
        if (Verify != null)
        {
            Environment.ExitCode = 1; // Incomplete runs, including early window closure, fail.
            Directory.CreateDirectory(Verify);
            AssetManager.SetStore(Path.Combine(VerifyRoot, "profile", "AssetStore"));
        }
        if (VerifySmoke && args.Any(arg => arg is "--database" or "--choose-database" or "--assets"
            or "--asset-store" or "--manage-assets"))
            throw new ArgumentException("Smoke tests use only the generated test environment.");
        Database = Option("--database") ?? Environment.GetEnvironmentVariable("CRYSTAL_DATABASE");
        var home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Crystal");
        var data = VerifySmoke ? null : Option("--assets") ?? Environment.GetEnvironmentVariable("CRYSTAL_ASSETS");
        if (args.LastOrDefault() == "--assets" || (!string.IsNullOrWhiteSpace(data) && !Directory.Exists(data)))
        {
            Console.Error.WriteLine($"--assets requires an existing client folder or Data directory. {data}");
            return 2;
        }
        if (!string.IsNullOrWhiteSpace(data)) AssetRoot = data;
        else if (Verify == null)
        {
            var saved = AssetManager.Saved;
            if (saved != null && Directory.Exists(saved)) AssetRoot = saved;
            else if (!args.Contains("--asset-store")) assets = ClientAssets.Discover(AppContext.BaseDirectory, home);
        }
        if (args.Contains("--manage-assets"))
        {
            if (!MacDisplay.Ready()) return MacDisplay.Unavailable();
            manageAssets = true;
            Directory.CreateDirectory(home);
            Environment.CurrentDirectory = home;
            Settings.Language = "Chinese";
            return StartDesktop(AppBuilder.Configure<Program>().UsePlatformDetect(), args);
        }
        if (args.Contains("--check-assets"))
        {
            if (assets == null)
            {
                Console.Error.WriteLine("No Crystal libraries found. Use --assets <client folder or Data>.");
                return 2;
            }
            return assets.Check(Console.Out) ? 0 : 2;
        }
        TestArtwork = Verify != null && !args.Contains("--check-world-assets") && (assets == null || args.Contains("--test-art"));
        if (!TestArtwork)
        {
            missingAssets = ClientAssets.WorldStatus(assets);
            if (args.Contains("--check-world-assets") || (Verify != null && missingAssets != null))
            {
                if (missingAssets != null) Console.Error.WriteLine($"WORLD_ASSETS_MISSING {missingAssets}");
                else Console.WriteLine($"WORLD_ASSETS_READY {AssetRoot}");
                return missingAssets == null ? 0 : 2;
            }
            if (missingAssets != null) pendingLaunch = args;
        }
        if (assets != null) Console.WriteLine($"ASSETS {AssetRoot}");
        bool explicitServer = args.Contains("--server");
        bool chooseDatabase = args.Contains("--choose-database");
        int classOption = Array.IndexOf(args, "--class");
        if (classOption >= 0)
        {
            if (classOption + 1 >= args.Length ||
                !Enum.GetNames<MirClass>().Contains(args[classOption+1], StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("--class Warrior | Wizard | Taoist | Assassin | Archer");
            RequestedClass = Enum.Parse<MirClass>(args[classOption+1], true);
        }
        if (VerifySession == "account" && (args.Contains("--local") || RequestedClass.HasValue || chooseDatabase))
            throw new ArgumentException("Account verification uses an isolated account server.");
        Training = args.Contains("--training");
        if (Training && Verify != null) throw new ArgumentException("Use --training outside verification.");
        bool temporary = Training || args.Contains("--temporary");
        bool legacy = args.Contains("--legacy") || (Verify == null && !Training && RequestedClass.HasValue);
        if (legacy && (temporary || Verify != null || explicitServer))
            throw new ArgumentException("--legacy requires an existing local save and cannot be combined with training, temporary, verification or external play.");
        if (temporary && VerifySession != null) throw new ArgumentException("--temporary cannot be combined with --verify-session.");
        if (explicitServer && (Verify != null || RequestedClass.HasValue || args.Contains("--local") || temporary || chooseDatabase))
            throw new ArgumentException("--server cannot be combined with local play options.");
        bool offscreen = Verify != null && args.Contains("--offscreen");
        if (VerifyGuildRace && (!offscreen || !MetricsOnly || !Console.IsInputRedirected ||
            RequestedClass is not (MirClass.Warrior or MirClass.Wizard) || chooseDatabase || AssetRoot == null || Database == null))
            throw new ArgumentException("guild-race requires the isolated MacGuildSave runner.");
        if (!offscreen && !MacDisplay.Ready()) return MacDisplay.Unavailable();
        string working = explicitServer ? Path.Combine(home,"Servers") : home;
        Local = legacy || temporary || RequestedClass.HasValue || Verify != null || args.Contains("--local") || chooseDatabase ||
            (!explicitServer && !File.Exists(Path.Combine(working, args.Contains("-tc") ? "Mir2Test.ini" : "Mir2Config.ini")));
        if (Local) working = Path.Combine(home, temporary ? "Temporary" : "Local");
        if (Verify != null)
        {
            working = Path.Combine(VerifyRoot, "profile");
            if (VerifySession != null)
            {
                Verify = Path.Combine(VerifyRoot, VerifySession, (RequestedClass ?? MirClass.Warrior).ToString());
                Directory.CreateDirectory(Verify);
            }
        }
        if (Local)
        {
            Worlds = new WorldDirectory(working);
            if (!VerifySmoke && Database == null && Worlds.Saved is { } saved)
            {
                Database = saved;
                if (Verify != null) Console.WriteLine("DATABASE_PROFILE " + saved);
            }
        }
        Database = VerifySmoke ? null : WorldDirectory.Normalize(Database) ??
            WorldDirectory.Discover(Environment.CurrentDirectory, AppContext.BaseDirectory);
        if (Local && (Verify == null || chooseDatabase))
        {
            if (chooseDatabase) databasePrompt = "请选择本机世界使用的数据库。";
            else
            {
                try { Database = WorldDirectory.Require(Database); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    databasePrompt = ex.Message;
                }
            }
            if (databasePrompt != null) pendingLaunch = args;
        }
        // The account test owns its own loopback helper but uses the normal
        // external login UI. It cannot be combined with --server.
        if (VerifySession == "account") Local = false;
        QuickPlay = Local && (legacy || Training || (Verify != null && !VerifyAccounts));
        if (Local && !temporary && !VerifySmoke && !VerifyGuildRace && (Verify == null || VerifySession != null))
            SaveDirectory = Path.Combine(working, "Saves", QuickPlay ? "Jev" : "Jev-Accounts");
        Directory.CreateDirectory(working);
        Environment.CurrentDirectory = Path.GetFullPath(working);
        try
        {
            Settings.Language = "Chinese";
            if (pendingLaunch == null)
            {
                PrepareGame(args).GetAwaiter().GetResult();
                if (startupFailure != null)
                {
                    if (Verify != null) return 1;
                    databasePrompt = startupFailure;
                    pendingLaunch = args;
                }
            }
            var app = AppBuilder.Configure<Program>();
            if (offscreen)
            {
                Console.WriteLine("VERIFY_MODE offscreen");
                app.UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
            }
            else app.UsePlatformDetect();
            var code = offscreen ? app.StartWithClassicDesktopLifetime(args) : StartDesktop(app, args);
            // The desktop lifetime can reset Environment.ExitCode on window close.
            if (Verify != null && !VerificationPassed) return 1;
            return Environment.ExitCode == 0 ? code : Environment.ExitCode;
        }
        finally
        {
            world?.Dispose();
        }
    }

    private static int StartDesktop(AppBuilder app, string[] args)
    {
        try { return app.StartWithClassicDesktopLifetime(args); }
        catch (InvalidOperationException ex) when (OperatingSystem.IsMacOS() &&
            ex.Message.Contains("Avalonia.Native was not able to start the RenderTimer", StringComparison.Ordinal))
        {
            // A display can sleep after the initial probe, while the local server starts.
            return MacDisplay.Unavailable(ex.Message);
        }
    }

    private static async Task PrepareGame(string[] args)
    {
        Settings.UseTestConfig = args.Contains("-tc");
        Settings.FullScreen = false;
        Settings.Language = "Chinese";
        Settings.Load();
        if (Local || VerifySession == "account")
        {
            try
            {
                startupFailure = null;
                if (!VerifySmoke) Database = WorldDirectory.Require(Database);
                if (VerifyGuildRace)
                {
                    // Only the isolated runner supplies the local port and temporary account suffix.
                    var line = await Task.Run(Console.ReadLine).WaitAsync(TimeSpan.FromSeconds(10));
                    if (line?.Split(' ') is not ["GUILD_PORT", var portText, var suffix] ||
                        !ushort.TryParse(portText, out ushort port) || port < 1024 ||
                        suffix.Length != 6 || !suffix.All(char.IsAsciiHexDigit))
                        throw new InvalidDataException("Invalid MacGuildSave handshake.");
                    GuildRaceSuffix = suffix;
                    Settings.Port = port;
                }
                else
                {
                    world = new LocalWorld();
                    Settings.Port = await world.Start(Database, SaveDirectory);
                }
                Settings.IPAddress = "127.0.0.1";
                Settings.AccountID = Settings.Password = "";
            }
            catch (Exception ex)
            {
                startupFailure = ex.Message;
                Console.Error.WriteLine($"LOCAL_WORLD_FAIL {ex.Message}");
                try { world?.Dispose(); }
                catch (Exception cleanup) { Console.Error.WriteLine($"LOCAL_STOP_FAIL {cleanup.Message}"); }
                world = null;
            }
        }
        else if (Array.IndexOf(args,"--server") is int index && index >= 0)
        {
            if (index+1 >= args.Length || !IPEndPoint.TryParse(args[index+1], out var target) || target.Port == 0)
                throw new ArgumentException("--server requires IP:port");
            Settings.IPAddress = target.Address.ToString();
            Settings.Port = target.Port;
            Settings.AccountID = Settings.Password = "";
        }
    }

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime life)
        {
            if (manageAssets) life.MainWindow = new AssetWindow();
            else if (missingAssets != null)
            {
                life.MainWindow = new AssetWindow(async root =>
                {
                    AssetRoot = root;
                    if (databasePrompt == null) await PrepareGame(pendingLaunch);
                    if (databasePrompt != null || startupFailure != null)
                        life.MainWindow = ChooseDatabase(life);
                    else ShowGame(life);
                    life.MainWindow.Show();
                }, missingAssets);
            }
            else if (databasePrompt != null) life.MainWindow = ChooseDatabase(life);
            else ShowGame(life);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static DatabaseWindow ChooseDatabase(IClassicDesktopStyleApplicationLifetime life)
    {
        var dialog = new DatabaseWindow(Database, startupFailure ?? databasePrompt, async folder =>
        {
            Database = WorldDirectory.Require(folder);
            await PrepareGame(pendingLaunch);
            if (startupFailure != null) throw new InvalidDataException(startupFailure);
            try { Worlds.Remember(Database); }
            catch
            {
                StopWorld();
                world = null;
                throw;
            }
            ShowGame(life);
            life.MainWindow.Show();
        });
        if (Verify != null) VerifyDatabaseChoice.Attach(dialog);
        return dialog;
    }

    private static void ShowGame(IClassicDesktopStyleApplicationLifetime life)
    {
        Form = new CMain();
        life.MainWindow = Form.Window;
        world?.WatchExit(Form.Close);
    }
}
