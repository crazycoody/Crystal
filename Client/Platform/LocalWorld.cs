// SPDX-License-Identifier: MIT
using System.Diagnostics;
using System.Net;
using System.Text;
using Avalonia.Controls;
using Avalonia.Media;

namespace Client;

// Read-only preview from the local server. Character state still comes from
// the normal login, selection and start-game packets.
internal sealed record LocalProfile(MirClass Job, string Name, ushort Level, uint Gold,
    string Map, int X, int Y, byte SkillKey)
{
    internal static LocalProfile Parse(string line)
    {
        string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length != 9 || fields[0] != "PROFILE" ||
            !Enum.TryParse<MirClass>(fields[1], out var job) || !Enum.IsDefined(job) ||
            !ushort.TryParse(fields[3], out var level) || level == 0 ||
            !uint.TryParse(fields[4], out var gold) ||
            !int.TryParse(fields[6], out var x) || x < 0 ||
            !int.TryParse(fields[7], out var y) || y < 0 ||
            !byte.TryParse(fields[8], out var key) || key > 16)
            throw new InvalidDataException("本机服返回的角色信息不完整。");
        return new(job, fields[2], level, gold, fields[5], x, y, key);
    }
}

// The local server binds to the loopback interface and stops on stdin EOF.
// Keep the pipe open throughout play and wait for the account save on close.
internal sealed class LocalWorld : IDisposable
{
    private Process child;
    private Task<string> remaining;
    private readonly Dictionary<MirClass, LocalProfile> profiles = new();
    internal LocalProfile Profile(MirClass job) => profiles.GetValueOrDefault(job);

    // Refresh only the roster preview. The live server owns the save and
    // supplies authoritative inventory, attributes and position on re-entry.
    internal void UpdateProfile(LocalProfile current)
    {
        if (profiles.TryGetValue(current.Job, out var previous) && previous.Name == current.Name)
            profiles[current.Job] = current;
    }

    public async Task<int> Start(string database, string saveDirectory)
    {
        string executable = OperatingSystem.IsWindows() ? "../Helpers/MacWorld/MacWorld.exe" : "../Helpers/MacWorld";
        string helper = Environment.GetEnvironmentVariable("CRYSTAL_LOCAL_SERVER")
            ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, executable));
        if (!File.Exists(helper)) throw new FileNotFoundException("未找到本机服，请检查应用包里的 Helpers 目录。");
        var start = new ProcessStartInfo(helper)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
            RedirectStandardInput = true,
            ArgumentList = { Environment.ProcessPath, "0", "--stdio" }
        };
        if (!Program.VerifySmoke)
        {
            start.ArgumentList.Add("--database");
            start.ArgumentList.Add(database);
        }
        if (saveDirectory != null)
        {
            start.ArgumentList.Add("--save-dir");
            start.ArgumentList.Add(saveDirectory);
        }
        bool accounts = Program.Local && !Program.QuickPlay;
        if (!accounts)
        {
            string mode = Program.VerifySession switch
            {
                "hunt" => "--verify-hunt",
                "revive" => "--verify-revive",
                "return-hunt" or "return-revive" => "--legacy",
                _ when Program.Verify != null => "--verify-fixture",
                _ when Program.Training => "--training",
                _ => "--legacy"
            };
            start.ArgumentList.Add(mode);
        }
        child = Process.Start(start) ?? throw new IOException("无法启动本机服。");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        bool accountServer = false;
        while (await child.StandardOutput.ReadLineAsync(deadline.Token) is string line)
        {
            if (line.StartsWith("ERROR ")) throw new IOException(line[6..]);
            if (line == "ACCOUNTS") accountServer = true;
            if (Program.VerifySmoke && line.StartsWith("FIXTURE_ROOT ", StringComparison.Ordinal))
            {
                string root = line["FIXTURE_ROOT ".Length..];
                if (!Path.IsPathFullyQualified(root) || !File.Exists(Path.Combine(root, "Maps", "MacWorld.map")))
                    throw new InvalidDataException("Missing generated test map.");
                Program.Database = root;
            }
            if (line.StartsWith("PROFILE "))
            {
                var profile = LocalProfile.Parse(line);
                if (!profiles.TryAdd(profile.Job,profile)) throw new InvalidDataException("本机服返回了重复的角色。");
            }
            if (line.StartsWith("READY ") && IPEndPoint.TryParse(line[6..],out var endpoint)
                && IPAddress.IsLoopback(endpoint.Address))
            {
                if (Program.VerifySmoke && Program.Database == null)
                    throw new InvalidDataException("The local server did not provide the test map.");
                if (accountServer != accounts || (accounts && profiles.Count != 0))
                    throw new InvalidDataException("本机服账号模式不匹配，请检查应用包版本。");
                if (!accounts && profiles.Count != Enum.GetValues<MirClass>().Length)
                    throw new InvalidDataException("本机服未能读取全部角色，已取消登录。");
                remaining = child.StandardOutput.ReadToEndAsync();
                return endpoint.Port;
            }
        }
        throw new IOException("本机服未能启动，请检查数据库版本和地图。");
    }

    internal void WatchExit(Action close)
    {
        // Keep failures visible even when the server stops mid-session. Normal
        // shutdown clears the handle before EOF, so it never re-enters Closing.
        var running = child;
        running.Exited += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (child == running) close();
        });
        running.EnableRaisingEvents = true;
    }

    public void Dispose()
    {
        if (child == null) return;
        using var process = child;
        child = null;
        process.StandardInput.Close();
        if (!process.WaitForExit(15000))
            throw new IOException("未能在 15 秒内确认保存。请等待本机服退出后再启动游戏。");
        if (remaining != null && process.ExitCode != 0)
        {
            string details = remaining.GetAwaiter().GetResult().Split('\n').LastOrDefault(s => s.StartsWith("ERROR "));
            throw new IOException(details?[6..].Trim() ?? "未能确认本机服已保存进度，请检查存档目录。");
        }
    }

    internal static void ShowFailure(Window window, string message)
    {
        window.Title = "Crystal · 本机世界";
        window.Background = new SolidColorBrush(Avalonia.Media.Color.Parse("#0C1E27"));
        var close = new Button { Content = "关闭", MinWidth = 100 };
        close.Click += (_, _) => window.Close();
        window.Content = new StackPanel
        {
            MaxWidth = 530, Margin = new Avalonia.Thickness(26), Spacing = 16,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = "本机世界遇到问题", FontSize = 21, Foreground = Avalonia.Media.Brushes.Wheat },
                new TextBlock { Text = message, FontSize = 15, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = Program.SaveDirectory ?? Program.Database ?? "", TextWrapping = TextWrapping.Wrap,
                                Foreground = Avalonia.Media.Brushes.LightGray },
                close
            }
        };
    }
}
