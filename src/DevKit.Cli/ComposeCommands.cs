using System.Diagnostics;
using DevKit.Core.Configuration;

namespace DevKit.Cli;

/// <summary>
/// Compose-Orchestrierung aus devkit.yaml (ADR 0003/0006): Rollen und freie
/// Kombinationen laufen durch denselben needs-Graph. <c>nuke</c> fasst ausschließlich
/// das eigene Compose-Projekt an und lässt gestoppt (orga-ADR 0045 → sopi-Kernregel).
/// </summary>
public static class ComposeCommands
{
    public static async Task<int> RunAsync(string action, string[] rest)
    {
        var config = CliCommon.LoadConfig(ref rest);
        var dryRun = CliCommon.HasFlag(rest, "--dry-run");
        var names = CliCommon.Without(rest, "-c", "--config", "--dry-run");

        // Wert von -c/--config ist kein Command-Name.
        var configValue = CliCommon.ConfigValueOf(rest);
        names = names.Where(n => n != configValue).ToArray();

        if (action == "nuke")
            return await NukeAsync(config, dryRun);

        if (names.Length == 0)
        {
            Console.Error.WriteLine(
                $"{action} braucht mindestens einen Namen. Definiert: {string.Join(", ", config.Compose.Commands.Keys.Order())}");
            return 2;
        }

        IReadOnlyList<string> plan;
        try
        {
            plan = ComposePlanner.Expand(config, names);
        }
        catch (InvalidDataException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }

        if (action == "nuke")
            return await NukeAsync(config, dryRun);

        Console.WriteLine($"{action} → {string.Join(" → ", plan)}  (Projekt {ProjectName(config)})");

        foreach (var name in plan)
        {
            var command = config.Compose.Commands[name];
            var args = ComposeArgs(config, dryRun);

            // Globale Compose-Optionen müssen vor dem Subkommando stehen.
            foreach (var profile in command.Profiles)
            {
                args.Add("--profile");
                args.Add(profile);
            }

            args.Add(action);
            if (action == "up")
                args.Add("-d");

            args.AddRange(command.Services);

            var code = await RunProcessAsync("docker", args, dryRun);
            if (code != 0)
            {
                Console.Error.WriteLine($"{action} {name} fehlgeschlagen (exit {code}) — Rest der Kette nicht gestartet.");
                return code;
            }
        }

        return 0;
    }

    /// <summary><c>devkit start &lt;rolle&gt;</c>: Compose-Kette, optional Szenario, optional Workbench öffnen.</summary>
    public static async Task<int> RunRoleAsync(string[] rest)
    {
        var config = CliCommon.LoadConfig(ref rest);
        var names = CliCommon.Without(rest, "-c", "--config", "--dry-run");
        var configValue = CliCommon.ConfigValueOf(rest);
        names = names.Where(n => n != configValue).ToArray();

        if (names.Length == 0)
        {
            if (config.Roles.Count == 0)
            {
                Console.Error.WriteLine("devkit.yaml definiert keine roles: — freie Kombination mit devkit up <command>...");
                return 2;
            }

            Console.WriteLine("Rollen: " + string.Join(", ", config.Roles.Select(r => r.Name)));
            return 2;
        }

        var role = config.Roles.FirstOrDefault(r => r.Name.Equals(names[0], StringComparison.OrdinalIgnoreCase));

        if (role is null)
        {
            Console.Error.WriteLine($"Unbekannte Rolle '{names[0]}'. Rollen: {string.Join(", ", config.Roles.Select(r => r.Name))}");
            return 2;
        }

        Console.WriteLine($"Rolle '{role.Name}': {string.Join(" → ", role.Compose)}{(role.Scenario is null ? "" : $" + szenario {role.Scenario}")}");

        if (role.Compose.Count > 0)
        {
            var code = await RunChainAsync(config, role.Compose);
            if (code != 0)
                return code;
        }

        if (role.Scenario is { Length: > 0 } scenario)
        {
            var runCode = await ScenarioCommands.RunScenarioAsync(config, scenario);
            if (runCode != 0)
                return runCode;
        }

        if (string.Equals(role.Open, "workbench", StringComparison.OrdinalIgnoreCase))
            await HostCommand.OpenAsync(config);

        return 0;
    }

    private static async Task<int> RunChainAsync(DevKitConfig config, IReadOnlyList<string> names)
    {
        IReadOnlyList<string> plan;
        try
        {
            plan = ComposePlanner.Expand(config, names);
        }
        catch (InvalidDataException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }

        foreach (var name in plan)
        {
            var command = config.Compose.Commands[name];
            var args = ComposeArgs(config, dryRun: false);

            foreach (var profile in command.Profiles)
            {
                args.Add("--profile");
                args.Add(profile);
            }

            args.AddRange(["up", "-d"]);
            args.AddRange(command.Services);

            var code = await RunProcessAsync("docker", args, dryRun: false);
            if (code != 0)
            {
                Console.Error.WriteLine($"up {name} fehlgeschlagen (exit {code}) — Rest der Kette nicht gestartet.");
                return code;
            }
        }

        return 0;
    }

    private static async Task<int> NukeAsync(DevKitConfig config, bool dryRun)
    {
        Console.WriteLine($"nuke: Container + Volumes des Compose-Projekts '{ProjectName(config)}' und Datenverzeichnis {config.Resolve(config.Data.Dir)}");
        Console.WriteLine("Fremde Container bleiben unberührt; danach ist nichts gestartet.");

        var args = ComposeArgs(config, dryRun);
        args.AddRange(["down", "--remove-orphans", "--volumes"]);

        var code = await RunProcessAsync("docker", args, dryRun);
        if (code != 0)
            return code;

        if (!dryRun)
        {
            var data = config.Resolve(config.Data.Dir);
            if (Directory.Exists(data))
                Directory.Delete(data, recursive: true);
        }

        return 0;
    }

    private static string ProjectName(DevKitConfig config) =>
        string.IsNullOrWhiteSpace(config.Project.ComposeProject) ? config.Project.Name : config.Project.ComposeProject;

    private static List<string> ComposeArgs(DevKitConfig config, bool dryRun)
    {
        var args = new List<string> { "compose", "-p", ProjectName(config) };

        foreach (var file in config.Compose.Files)
        {
            args.Add("-f");
            args.Add(dryRun ? file : config.Resolve(file));
        }

        return args;
    }

    private static async Task<int> RunProcessAsync(string fileName, IEnumerable<string> arguments, bool dryRun)
    {
        var display = $"{fileName} {string.Join(' ', arguments)}";

        if (dryRun)
        {
            Console.WriteLine($"[dry-run] {display}");
            return 0;
        }

        Console.WriteLine($"$ {display}");

        var startInfo = new ProcessStartInfo(fileName);
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        var process = Process.Start(startInfo);

        if (process is null)
        {
            Console.Error.WriteLine($"Prozess nicht startbar: {fileName}");
            return 127;
        }

        await process.WaitForExitAsync();
        return process.ExitCode;
    }
}
