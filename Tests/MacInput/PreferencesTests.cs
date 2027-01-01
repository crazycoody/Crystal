// SPDX-License-Identifier: MIT
using Client;

internal static class PreferencesTests
{
    // Called at the end of MacInput in a disposable working directory.
    public static void Run(Action<bool, string> check)
    {
        const string normal = "./Mir2Config.ini", alternate = "./Mir2Test.ini";
        Settings.UseTestConfig = false;
        Settings.AccountID = "runtime-id";
        Settings.Password = "runtime-password";
        Settings.P_Login = "runtime-login";
        Settings.P_Password = "runtime-patcher";
        Settings.IPAddress = "192.0.2.80";
        Settings.Load();
        check(!File.Exists(normal) && Settings.EnhancedEffects && Settings.MaxFPS == 100 &&
              Settings.PreferredResolution == 1024 && Settings.Resolution == 1024,
            "Reading defaults did not create a config or write runtime values.");
        Settings.SavePreferences();
        var fresh = File.ReadAllText(normal);
        check(!fresh.Contains("[Launcher]") && !fresh.Contains("[Network]") &&
              !fresh.Contains("AccountID=") && !fresh.Contains("Password=") && !fresh.Contains("runtime-"),
            "Fresh preferences must exclude login, network and launcher fields.");

        // Existing unrelated sections and a newly edited key must survive a save.
        const string manual = "[Graphics]\nResolution=1920\nMaxFPS=90\n[Sound]\n[Game]\n" +
            "AccountID=original\nPassword=keep=together\nEffect=False\nExpandedBuffWindow=False\n" +
            "ExpandedHeroBuffWindow=True\n[Network]\nUseConfig=True\nIPAddress=192.0.2.1\nPort=7001\n" +
            "[Launcher]\nLogin=original-launcher\nHost=https://example.invalid/\n[Chat]\n";
        File.WriteAllText(normal, manual);
        Settings.LevelEffect = true;
        Settings.EnhancedEffects = false;
        Settings.Load();
        check(File.ReadAllText(normal) == manual && Settings.MaxFPS == 90 && Settings.Resolution == 1920 &&
              Settings.PreferredResolution == 1920, "Read legacy Graphics settings without rewriting the file.");
        check(!Settings.Effect && Settings.LevelEffect && !Settings.ExpandedBuffWindow && Settings.ExpandedHeroBuffWindow,
            "The level and hero buff options are independent.");
        check(Settings.EnhancedEffects && !Settings.ShowEnhancedEffects,
            "Old profiles retain the default enhancements but respect the master switch.");
        Settings.Effect = true;
        Settings.EnhancedEffects = false;
        File.AppendAllText(normal, "[Other]\nWindow=未修改\n");
        Settings.AccountID = "runtime-id";
        Settings.Password = "runtime-password";
        Settings.IPAddress = "192.0.2.80";
        Settings.Port = 8123;
        Settings.P_Login = "runtime-login";
        Settings.P_Host = "https://runtime-host.invalid/";
        Settings.Resolution = 1024;
        Settings.MaxFPS = 60;
        Settings.Volume = 47;
        Settings.MusicVolume = 26;
        Settings.ShowGroupChat = false;
        Settings.FilterNormalChat = true;
        Settings.SkillbarLocation[1, 0] = 315;
        Settings.LogChat = false;
        Settings.SavePreferences();
        string kept = File.ReadAllText(normal);
        check(!kept.Contains("runtime-") && kept.Contains("AccountID=original") &&
              kept.Contains("Password=keep=together") && kept.Contains("Login=original-launcher") &&
              kept.Contains("IPAddress=192.0.2.1") && kept.Contains("Port=7001") && kept.Contains("Window=未修改"),
            "Saving did not overwrite existing private or unrelated values.");
        Settings.LevelEffect = Settings.ExpandedHeroBuffWindow = false;
        Settings.Effect = false;
        Settings.EnhancedEffects = true;
        Settings.Volume = Settings.MusicVolume = 0;
        Settings.FilterNormalChat = false;
        Settings.ShowGroupChat = Settings.LogChat = true;
        Settings.SkillbarLocation[1, 0] = 0;
        Settings.Load();
        check(Settings.Resolution == 1920 && Settings.PreferredResolution == 1920 && Settings.MaxFPS == 60,
            "Server resolution cap did not overwrite the user's preference.");
        check(Settings.Effect && !Settings.EnhancedEffects && !Settings.ShowEnhancedEffects,
            "Original effects without enhancements survive a settings reload.");
        check(Settings.Volume == 47 && Settings.MusicVolume == 26 && Settings.FilterNormalChat &&
              !Settings.ShowGroupChat && !Settings.LogChat && Settings.SkillbarLocation[1, 0] == 315 &&
              Settings.LevelEffect && Settings.ExpandedHeroBuffWindow, "Local options survive a reload.");

        Settings.UseTestConfig = true;
        foreach (var (fps, width) in new[] { (30, 1024), (60, 1280), (90, 1366), (100, 1920), (120, 1920) })
        {
            Settings.MaxFPS = fps;
            Settings.PreferredResolution = width;
            Settings.SavePreferences();
            Settings.MaxFPS = Settings.Resolution = Settings.PreferredResolution = -1;
            Settings.Load();
            check(Settings.MaxFPS == fps && Settings.PreferredResolution == width && Settings.Resolution == width,
                $"Supported settings {fps} FPS, width {width}.");
        }
        File.WriteAllText(alternate, "[Graphics]\nResolution=800\nMaxFPS=75\n");
        Settings.Load();
        check(Settings.PreferredResolution == 1024 && Settings.Resolution == 1024 && Settings.MaxFPS == 100,
            "Unsupported display settings fall back to defaults.");
        Settings.UseTestConfig = false;
        Settings.Load();
        check(File.ReadAllText(normal) == kept && Settings.Resolution == 1920 && Settings.MaxFPS == 60,
            "Switching test configuration did not change the normal profile.");

        const string batchFile = "./batch.ini";
        var buffered = new InIReader(batchFile, buffered: true);
        buffered.Write("Test", "Key", 1);
        buffered.Write("Test", "Key", 2);
        check(!File.Exists(batchFile), "No on-disk writes before buffered Save.");
        buffered.Save();
        var legacy = new InIReader(batchFile);
        check(legacy.ReadInt32("Test", "Key", 0) == 2, "Buffered commit contains the latest edit.");
        legacy.Write("Test", "Key", 3);
        check(File.ReadAllText(batchFile).Contains("Key=3"), "Original constructor still writes immediately.");

        Settings.UseTestConfig = true;
        File.Delete(alternate);
        Directory.CreateDirectory(alternate);
        var before = Directory.GetFiles(".");
        bool failed = false;
        try { Settings.SavePreferences(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed = true; }
        check(failed && Directory.Exists(alternate) && before.Order().SequenceEqual(Directory.GetFiles(".").Order()),
            "A failed commit must report the error without leaving temporary files.");
        Settings.UseTestConfig = false;
    }
}
