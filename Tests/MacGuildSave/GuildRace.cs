// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Threading.Channels;

internal static class GuildRace
{
    public static async Task<int> Run(string[] paths, string root, string save, string suffix)
    {
        if (suffix.Length != 6 || !suffix.All(char.IsAsciiHexDigit))
            throw new ArgumentException("Invalid temporary account suffix.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var token = timeout.Token;
        await using var server = new Child("MacWorld", paths[1], suffix,
            paths[2], "0", "--stdio", "--database", paths[0], "--save-dir", save);
        await server.Expect("ACCOUNTS", token);
        var ready = await server.Expect("READY", token);
        if (!ready.StartsWith("READY 127.0.0.1:", StringComparison.Ordinal) ||
            !IPEndPoint.TryParse(ready["READY ".Length..], out var endpoint) ||
            !IPAddress.Loopback.Equals(endpoint.Address) || endpoint.Port < 1024)
            throw new InvalidDataException("Invalid MacWorld loopback endpoint.");

        Child Client(string job) => new(job, paths[2], suffix,
            "--verify", Path.Combine(root, job), "--verify-session", "guild-race", "--class", job,
            "--assets", paths[3], "--database", paths[0], "--offscreen", "--metrics-only");

        // Let the first member log in and open the vault before the second connects.
        string greeting = $"GUILD_PORT {endpoint.Port} {suffix}";
        await using var warrior = Client("Warrior");
        await warrior.Send(greeting, token);
        await warrior.Expect("GUILD_RACE_READY", token);
        await using var wizard = Client("Wizard");
        await wizard.Send(greeting, token);
        await wizard.Expect("GUILD_RACE_READY", token);

        await Task.WhenAll(warrior.Send("ARM", token), wizard.Send("ARM", token));
        await Task.WhenAll(warrior.Expect("GUILD_RACE_ARMED", token), wizard.Expect("GUILD_RACE_ARMED", token));
        await Task.WhenAll(warrior.Send("TAKE", token), wizard.Send("TAKE", token));

        async Task<int> Finish(Child client, int own)
        {
            var result = await client.Expect("GUILD_RACE_RESULT", token);
            var fields = result.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 3 || fields[1] is not ("winner=1" or "winner=2") || fields[2] != $"own={own}")
                throw new InvalidDataException($"Invalid {client.Name} withdrawal result.");
            await client.Expect("ORIGINAL_CLIENT_PASS", token);
            await client.Stop(token);
            var path = Path.Combine(root, client.Name, "guild-race", client.Name, "progress.json");
            using var progress = JsonDocument.Parse(await File.ReadAllBytesAsync(path, token));
            if (progress.RootElement.GetProperty("job").GetString() != client.Name)
                throw new InvalidDataException($"Incorrect profile for {client.Name}.");
            return fields[1] == "winner=1" ? 1 : 2;
        }

        int[] winners = await Task.WhenAll(Finish(warrior, 1), Finish(wizard, 2));
        if (winners[0] != winners[1]) throw new InvalidDataException("The clients disagree on the first withdrawal.");
        if (Directory.EnumerateFiles(root, "*.png", SearchOption.AllDirectories).Any())
            throw new InvalidDataException("Unexpected screenshot during guild race.");
        await server.Stop(token);
        return winners[0];
    }

    private sealed class Child : IAsyncDisposable
    {
        public string Name { get; }
        private readonly Process process;
        private readonly Channel<string> lines = Channel.CreateUnbounded<string>();
        private readonly Task drain;

        public Child(string name, string executable, string suffix, params string[] args)
        {
            Name = name;
            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (string arg in args) start.ArgumentList.Add(arg);
            foreach (string key in new[] { "CRYSTAL_LOCAL_SERVER", "CRYSTAL_DATABASE", "CRYSTAL_ASSETS" })
                start.Environment.Remove(key);
            process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {name}.");
            // Drain all pipes continuously, including while one client waits for the other.
            drain = Task.WhenAll(Pump(process.StandardOutput, true), Pump(process.StandardError, false));

            async Task Pump(StreamReader stream, bool stdout)
            {
                try
                {
                    while (await stream.ReadLineAsync() is { } raw)
                    {
                        string line = raw.Replace(suffix, "[redacted]", StringComparison.OrdinalIgnoreCase);
                        if (stdout && raw.StartsWith("ERROR ", StringComparison.Ordinal))
                            lines.Writer.TryComplete(new InvalidDataException($"{name}: {line}"));
                        if (stdout && (raw == "ACCOUNTS" || raw.StartsWith("READY ", StringComparison.Ordinal) ||
                            raw.StartsWith("GUILD_RACE_", StringComparison.Ordinal) ||
                            raw.StartsWith("ORIGINAL_CLIENT_PASS ", StringComparison.Ordinal)))
                            lines.Writer.TryWrite(raw);
                        if (stdout || name != "MacWorld" || line.Contains("Error", StringComparison.OrdinalIgnoreCase))
                            Console.WriteLine($"[{name}] {line}");
                    }
                }
                finally
                {
                    if (stdout) lines.Writer.TryComplete();
                }
            }
        }

        public Task Send(string command, CancellationToken token) =>
            process.StandardInput.WriteLineAsync(command.AsMemory(), token);

        public async Task<string> Expect(string marker, CancellationToken token)
        {
            await foreach (string line in lines.Reader.ReadAllAsync(token))
                if (line == marker || line.StartsWith(marker + " ", StringComparison.Ordinal)) return line;
            throw new InvalidDataException($"{Name} closed stdout before {marker}.");
        }

        public async Task Stop(CancellationToken token)
        {
            process.StandardInput.Close();
            await process.WaitForExitAsync(token);
            await drain.WaitAsync(token);
            if (process.ExitCode != 0) throw new InvalidOperationException($"{Name} exit {process.ExitCode}.");
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
                await drain;
            }
            finally { process.Dispose(); }
        }
    }
}
