using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace DevKit.Cli;

/// <summary>Release-Kanal (ADR 0004): stiller Check mit Cache, Update nur auf Zuruf.</summary>
public static class UpdateCommand
{
    private const string RepoApi = "https://api.github.com/repos/SoftwarePioniere/sopi-devkit";
    private const string CacheFile = "update-check.json";

    public static string LocalVersion =>
        typeof(UpdateCommand).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "0.0.0-dev";

    public static async Task<int> RunAsync(string[] rest)
    {
        var checkOnly = rest.Contains("--check");
        var release = await FetchLatestAsync();

        if (release is null)
        {
            Console.WriteLine("Keine Release-Information erreichbar (Netzwerk? GitHub-API?).");
            return checkOnly ? 0 : 2;
        }

        var (tag, assets) = release.Value;
        var current = LocalVersion;

        Console.WriteLine($"aktuell: {current} · neuestes Release: {tag}");

        if (checkOnly || IsCurrent(current, tag))
            return 0;

        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            Console.Error.WriteLine("Plattform nicht unterstützt.");
            return 2;
        }

        var rid = CurrentRid();
        var asset = assets.FirstOrDefault(a => a.name.Contains(rid, StringComparison.OrdinalIgnoreCase)
            && (a.name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || a.name.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)));

        if (string.IsNullOrWhiteSpace(asset.url))
        {
            Console.Error.WriteLine($"Kein Asset für {rid} im Release {tag} — Download manuell über die Release-Seite.");
            return 2;
        }

        Console.WriteLine($"Update verfügbar: {current} → {tag} ({rid}). Herunterladen? [j/N]");
        var answer = Console.ReadLine()?.Trim().ToLowerInvariant();

        if (answer is not ("j" or "ja" or "y" or "yes"))
        {
            Console.WriteLine("kein Update");
            return 0;
        }

        return await DownloadAsync(asset, tag);
    }

    private static async Task<int> DownloadAsync((string name, string url, string digest) asset, string tag)
    {
        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("sopi-devkit-update");

        var target = Path.Combine(Path.GetTempPath(), "devkit-update-" + Guid.NewGuid().ToString("n")[..8]);
        Directory.CreateDirectory(target);
        var archive = Path.Combine(target, asset.name);

        Console.WriteLine($"lade {asset.name} …");
        await using (var file = File.Create(archive))
            await (await http.GetStreamAsync(asset.url)).CopyToAsync(file);

        if (!string.IsNullOrWhiteSpace(asset.digest))
        {
            using var sha = SHA256.Create();
            await using var stream = File.OpenRead(archive);
            var hash = Convert.ToHexString(await sha.ComputeHashAsync(stream)).ToLowerInvariant();

            if (!hash.Equals(asset.digest, StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine($"SHA-256 weicht ab — Update abgebrochen ({hash[..12]}…).");
                return 1;
            }

            Console.WriteLine("SHA-256 ok");
        }

        Console.WriteLine(
            $"Download: {archive}{Environment.NewLine}" +
            $"Entpacke und ersetze die Binaries im Anwendungsordner (devkit + DevKit.Host) …");

        try
        {
            System.IO.Compression.ZipFile.ExtractToDirectory(archive, target, overwriteFiles: true);
            var baseDir = AppContext.BaseDirectory;
            var copied = 0;

            foreach (var source in Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories))
            {
                var name = Path.GetFileName(source);
                if (name is not ("devkit" or "devkit.exe" or "DevKit.Host" or "DevKit.Host.exe"))
                    continue;

                var dest = Path.Combine(baseDir, name);
                File.Copy(source, dest, overwrite: true);
                copied++;
            }

            Console.WriteLine(copied > 0
                ? $"update ok → {tag}. devkit --version zum Prüfen."
                : "kein Binary im Archiv gefunden — manuell entpacken.");
            return copied > 0 ? 0 : 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Console.Error.WriteLine($"Selbst-Tausch fehlgeschlagen: {ex.Message}. Manuell ersetzen aus: {archive}");
            return 1;
        }
        finally
        {
            try { Directory.Delete(target, true); } catch (IOException) { }
        }
    }

    private static bool IsCurrent(string current, string tag)
    {
        var c = CoreVersion(current);
        var t = CoreVersion(tag);

        // sha-<7> Pinning (ADR 0001): gleich heißt gleich.
        if (c.StartsWith("sha-", StringComparison.OrdinalIgnoreCase) || t.StartsWith("sha-", StringComparison.OrdinalIgnoreCase))
            return c.Equals(t, StringComparison.OrdinalIgnoreCase);

        return Version.TryParse(c, out var cv)
               && Version.TryParse(t, out var tv)
               && cv >= tv;
    }

    /// <summary>
    /// „v0.1.0-beta+abc123" → „0.1.0“; „sha-9e28018+meta" → „sha-9e28018" —
    /// Build-Metadaten sind für den Vergleich irrelevant, die sha-Pin-Kennung bleibt ganz.
    /// </summary>
    internal static string CoreVersion(string version)
    {
        var v = (version ?? "").Trim().TrimStart('v');

        if (v.StartsWith("sha-", StringComparison.OrdinalIgnoreCase))
            return v.Split('+')[0];

        var cut = v.IndexOfAny(['+', '-']);
        return cut > 0 ? v[..cut] : v;
    }

    /// <summary>
    /// Parst die SHA-256-Liste aus dem Release-Body (`sha256sum`-Format, Dateien oft mit
    /// "./"-Präfix). Liefert Name → Hash; ungültige Zeilen werden ignoriert.
    /// </summary>
    internal static Dictionary<string, string> ParseDigestBody(string body)
    {
        var digests = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in (body ?? "").Split('\n'))
        {
            var parts = line.Trim().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || parts[0].Length != 64)
                continue;

            var name = parts[1].Replace('\\', '/').TrimStart('.', '/');
            if (name.Length > 0)
                digests[name] = parts[0];
        }

        return digests;
    }

    internal static void WriteCache(string tag)
    {
        try
        {
            var path = CachePath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(new { tag, checkedAt = DateTimeOffset.UtcNow }));
        }
        catch (IOException)
        {
            // Cache ist Convenience, nie Pflicht.
        }
    }

    internal static bool TryReadCache(out string tag, out DateTimeOffset at)
    {
        tag = "";
        at = DateTimeOffset.MinValue;

        try
        {
            if (!File.Exists(CachePath()))
                return false;

            using var doc = JsonDocument.Parse(File.ReadAllText(CachePath()));
            tag = doc.RootElement.GetProperty("tag").GetString() ?? "";
            at = doc.RootElement.GetProperty("checkedAt").GetDateTimeOffset();
            return !string.IsNullOrWhiteSpace(tag);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string CachePath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "devkit", CacheFile);

    internal static async Task<(string tag, List<(string name, string url, string digest)>)?> FetchLatestAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("sopi-devkit-update");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

            var json = await http.GetStringAsync($"{RepoApi}/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var tag = root.GetProperty("tag_name").GetString() ?? "";
            var body = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";

            var digests = ParseDigestBody(body);

            var assets = new List<(string, string, string)>();

            foreach (var asset in root.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? "";
                var url = asset.GetProperty("browser_download_url").GetString() ?? "";
                digests.TryGetValue(name, out var digest);
                assets.Add((name, url, digest ?? ""));
            }

            return (tag, assets);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string CurrentRid() =>
        (OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux")
        + "-"
        + (RuntimeInformation.OSArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            _ => "x64",
        });
}

/// <summary>Asynchroner, gecachter Start-Check (≥ 24 h) — Hinweis, niemals Hürde (ADR 0004).</summary>
internal static class UpdateProbe
{
    public static async Task StartQuietlyAsync()
    {
        if (Environment.GetEnvironmentVariable("DEVKIT_NO_UPDATE_CHECK") is "1" or "true")
            return;

        try
        {
            if (UpdateCommand.TryReadCache(out var cachedTag, out var at) && DateTimeOffset.UtcNow - at < TimeSpan.FromHours(24))
            {
                Announce(cachedTag);
                return;
            }

            var release = await UpdateCommand.FetchLatestAsync();

            if (release is null)
                return;

            UpdateCommand.WriteCache(release.Value.tag);
            Announce(release.Value.tag);
        }
        catch (Exception)
        {
            // still: ein Update-Hinweis darf keinen Befehl stören
        }
    }

    private static void Announce(string tag)
    {
        // Hinweis nur, wenn der lokale Stand tatsächlich älter ist (SHA-Metadaten ignorieren).
        if (!UpdateProbe.IsOlder(UpdateCommand.LocalVersion, tag))
            return;

        lock (Console.Out)
            Console.WriteLine($"hinweis: devkit {tag} verfügbar — devkit update");
    }

    private static bool IsOlder(string current, string tag)
    {
        var c = UpdateCommand.CoreVersion(current);
        var t = UpdateCommand.CoreVersion(tag);

        if (!Version.TryParse(t, out var tv))
            return false;
        if (!Version.TryParse(c, out var cv))
            return false;

        return tv > cv;
    }
}
