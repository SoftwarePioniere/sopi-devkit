using System.Diagnostics;
using System.Runtime.InteropServices;
using DevKit.Core.Configuration;

namespace DevKit.Cli;

/// <summary><c>devkit serve|open</c> — Workbench starten und im Browser öffnen (ADR 0003).</summary>
public static class HostCommand
{
    public static async Task<int> RunServeAsync(string[] rest)
    {
        var config = CliCommon.LoadConfig(ref rest);
        var hostPath = FindHostBinary();

        if (hostPath is null)
        {
            Console.Error.WriteLine(
                "DevKit.Host nicht gefunden. Release-Pack enthält devkit und DevKit.Host im selben Ordner; " +
                "im Quellbaum hilft: dotnet run --project src/DevKit.Host (DEVKIT_CONFIG setzen).");
            return 2;
        }

        var env = Environment.GetEnvironmentVariable("DEVKIT_CONFIG");
        if (string.IsNullOrWhiteSpace(env))
            Environment.SetEnvironmentVariable("DEVKIT_CONFIG", config.ConfigPath);

        Console.WriteLine($"Workbench: http://localhost:{config.Ports.Host}  (Strg+C zum Stoppen)");

        var startInfo = new ProcessStartInfo();
        List<string> args;

        if (hostPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            startInfo.FileName = "dotnet";
            args = [hostPath, $"--config={config.ConfigPath}"];
        }
        else
        {
            startInfo.FileName = hostPath;
            args = [$"--config={config.ConfigPath}"];
        }

        foreach (var argument in args)
            startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Prozess nicht startbar: {hostPath}");

        await process.WaitForExitAsync();
        return process.ExitCode;
    }

    public static Task<int> RunOpenAsync(string[] rest)
    {
        var config = CliCommon.LoadConfig(ref rest);
        return OpenAsync(config);
    }

    /// <summary>Öffnet die Workbench-URL für eine bereits geladene Config (z. B. aus <c>start &lt;rolle&gt;</c>).</summary>
    public static Task<int> OpenAsync(DevKitConfig config)
    {
        var url = $"http://localhost:{config.Ports.Host}";
        Console.WriteLine(url);

        try
        {
            var psi = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? new ProcessStartInfo("cmd", $"/c start \"\" {url}") { CreateNoWindow = true }
                : RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
                    ? new ProcessStartInfo("open", url)
                    : new ProcessStartInfo("xdg-open", url);

            Process.Start(psi);
        }
        catch (Exception)
        {
            Console.WriteLine("(kein Browser geöffnet — URL manuell kopieren)");
        }

        return Task.FromResult(0);
    }

    /// <summary>Sucht DevKit.Host neben dem CLI-Binary (Release-Pack) oder im Quellbaum.</summary>
    private static string? FindHostBinary()
    {
        var exe = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "DevKit.Host.exe" : "DevKit.Host";
        var dir = AppContext.BaseDirectory;

        foreach (var candidate in new[]
        {
            Path.Combine(dir, exe),
            Path.Combine(dir, "host", exe),
            Path.Combine(dir, "DevKit.Host.dll"),
            Path.Combine(dir, "host", "DevKit.Host.dll"),
        })
        {
            if (File.Exists(candidate))
                return candidate;
        }

        // Quellbaum-Fallback: neben ../DevKit.Host/bin/<Config>/net11.0/ liegt er nach einem build.
        var source = Path.GetFullPath(Path.Combine(dir, "..", "..", "..", "..", "DevKit.Host", "bin"));
        if (Directory.Exists(source))
        {
            var hit = Directory
                .EnumerateFiles(source, RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "DevKit.Host.exe" : "DevKit.Host", SearchOption.AllDirectories)
                .FirstOrDefault(f => f.Contains("/net11.0/") || f.Contains("\\net11.0\\"));

            if (hit is not null)
                return hit;
        }

        return null;
    }
}
