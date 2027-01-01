// SPDX-License-Identifier: MIT

namespace Client;

internal sealed class AssetSource : IDisposable
{
    internal const string CrystalHost = "https://mirfiles.com/resources/mir2/crystal/patch/";
    private readonly string directory;
    private readonly Uri remote;
    private readonly HttpClient http;
    internal string Manifest { get; } = "PList.gz";
    internal string Identity => remote?.AbsoluteUri ?? directory;

    internal AssetSource(string source)
    {
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("请选择补丁目录或输入 HTTPS 地址。");
        source = source.Trim();
        if (File.Exists(source))
        {
            if (Path.GetExtension(source).Equals(".ini", StringComparison.OrdinalIgnoreCase))
            {
                var launcher = ReadLauncher(source);
                source = launcher.Host;
                Manifest = launcher.File;
            }
            else if (Path.GetFileName(source).Equals(Manifest, StringComparison.OrdinalIgnoreCase))
            {
                Manifest = Path.GetFileName(source);
                source = Path.GetDirectoryName(Path.GetFullPath(source));
            }
        }
        if (Directory.Exists(source))
        {
            directory = Path.GetFullPath(source);
            return;
        }
        // Only the exact historical defaults in Settings.cs have a known replacement.
        // A custom host must still pass the normal transport and credential checks.
        if (source.TrimEnd('/') is "http://mirfiles.com/mir2/cmir/patch" or
            "https://mirfiles.com/mir2/cmir/patch" or "http://mirfiles.co.uk/mir2/cmir/patch")
            source = CrystalHost;
        if (!Uri.TryCreate(source, UriKind.Absolute, out remote) ||
            !(remote.Scheme == Uri.UriSchemeHttps || (remote.Scheme == Uri.UriSchemeHttp && remote.IsLoopback)) ||
            remote.UserInfo != "" || remote.Query != "" || remote.Fragment != "")
            throw new ArgumentException("请使用本机补丁目录或 HTTPS 目录地址，不能包含登录信息或查询参数。");
        if (remote.AbsolutePath.EndsWith("/PList.gz", StringComparison.OrdinalIgnoreCase))
        {
            Manifest = remote.Segments[^1];
            remote = new Uri(remote, ".");
        }
        remote = new Uri(remote.AbsoluteUri.TrimEnd('/') + "/");
        http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
    }

    // Import only the requested launcher fields. Never load account, network or game preferences.
    private static (string Host, string File) ReadLauncher(string file)
    {
        if (new FileInfo(file).Length > 1024 * 1024) throw new InvalidDataException("启动器配置文件过大。");
        bool section = false, enabled = true, login = false;
        string host = null, manifest = "PList.gz";
        foreach (var line in File.ReadLines(file))
        {
            var text = line.Trim();
            if (text.StartsWith('['))
            {
                section = text.Equals("[Launcher]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            int split = text.IndexOf('=');
            if (!section || split < 1) continue;
            var value = text[(split+1)..].Trim();
            switch (text[..split].Trim().ToLowerInvariant())
            {
                case "host": host = value; break;
                case "enabled": enabled = value is "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                case "patchfile": manifest = value; break;
                case "needlogin": login = value is "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase); break;
            }
        }
        if (!enabled) throw new InvalidDataException("此配置已禁用启动器。");
        if (login) throw new InvalidDataException("此补丁源需要登录，请选择已授权的本地补丁目录。");
        if (string.IsNullOrWhiteSpace(host) || !Uri.TryCreate(host, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("https" or "http") || uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "") throw new InvalidDataException("缺少有效的 Launcher Host。");
        if (!manifest.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) || manifest.Length > 120 ||
            !manifest.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
            throw new InvalidDataException("补丁清单文件名无效。");
        return (host, manifest);
    }

    internal async Task FetchAsync(string name, Stream output, long expected, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        var ct = timeout.Token;
        using var response = remote == null ? null : await http.GetAsync(
            new Uri(remote, string.Join('/', name.Split('/').Select(Uri.EscapeDataString))),
            HttpCompletionOption.ResponseHeadersRead, ct);
        if (response?.StatusCode == System.Net.HttpStatusCode.Forbidden)
            throw new IOException(Settings.Language == "Chinese"
                ? $"{name} 访问被拒绝（HTTP 403）。请检查补丁站访问权限或选择本地补丁目录。"
                : $"{name} access denied (HTTP 403). Check access to the host or select a local patch folder.");
        if (response != null && !response.IsSuccessStatusCode)
            throw new IOException($"{name} 下载失败，HTTP {(int)response.StatusCode}。");
        if (response?.Content.Headers.ContentType?.MediaType == "text/html")
            throw new InvalidDataException($"{name} 返回了网页，无法作为补丁读取。");
        using Stream input = response == null ? File.OpenRead(Path.Combine(directory, name))
            : await response.Content.ReadAsStreamAsync(ct);
        // Size zero is the legacy marker for a gzip transfer of unknown length.
        long limit = expected > 0 ? expected : name == Manifest ? 16L << 20 : int.MaxValue;
        await CopyAsync(input, output, expected, limit, ct);
    }

    internal static async Task CopyAsync(Stream input, Stream output, long expected, long limit, CancellationToken ct)
    {
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            long count = 0;
            int read;
            while ((read = await input.ReadAsync(buffer.AsMemory(), ct)) > 0)
            {
                if ((count += read) > limit) throw new InvalidDataException("补丁数据超出预期长度。");
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
            }
            if (expected > 0 && count != expected) throw new InvalidDataException("补丁数据不完整。");
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
    }

    public void Dispose() => http?.Dispose();
}
