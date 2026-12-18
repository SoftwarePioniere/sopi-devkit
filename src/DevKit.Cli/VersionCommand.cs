namespace DevKit.Cli;

/// <summary><c>devkit version</c> — Stand von CLI und gefundenem Host (Release enthält beide, ADR 0001).</summary>
public static class VersionCommand
{
    public static void Run()
    {
        Console.WriteLine($"devkit {UpdateCommand.LocalVersion}");

        var host = Path.Combine(AppContext.BaseDirectory,
            OperatingSystem.IsWindows() ? "DevKit.Host.exe" : "DevKit.Host");

        if (!File.Exists(host) && !File.Exists(Path.ChangeExtension(host, ".dll")))
        {
            Console.WriteLine("DevKit.Host: nicht neben devkit gefunden (Releases enthalten ihn; Quellbaum: dotnet run --project src/DevKit.Host).");
            return;
        }

        Console.WriteLine("DevKit.Host: gefunden");
    }
}
