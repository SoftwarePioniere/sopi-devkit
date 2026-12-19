using DevKit.Core.Configuration;
using Spectre.Console;

namespace DevKit.Cli;

/// <summary>
/// Das TUI ist der Orchestrator (ADR 0003): Rollen starten, frei kombinieren,
/// Workbench, Diagnose, Aufräumen — ein Menü, keine zweite Workbench.
/// </summary>
public static class Tui
{
    /// <summary>Startet die TUI bei leerer Argumentliste, <c>-c|--config</c> oder <c>tui</c>.</summary>
    internal static bool IsTuiStart(string[] args) =>
        args.Length == 0
        || args[0] is "-c" or "--config"
        || args[0].Equals("tui", StringComparison.OrdinalIgnoreCase);

    public static async Task<int> RunAsync(string[] args)
    {
        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine("interaktives Menü braucht ein Terminal — Befehle: devkit help");
            return 2;
        }

        DevKitConfig? config;

        try
        {
            config = CliCommon.LoadConfig(ref args);
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidDataException or CliAbortException)
        {
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine("Wechsle in ein Config-Repo (devkit.yaml) oder setze -c <pfad>.");
            return 2;
        }

        AnsiConsole.MarkupLine($"[bold]devkit[/] · {config!.Project.Name} · {config.ConfigPath}");

        while (true)
        {
            var choice = AnsiConsole.Prompt(BuildMenu(config));
            if (choice == Exit)
                return 0;

            var code = choice switch
            {
                Validate => await ConfigCommands.RunAsync(WithConfig(config, "validate")),
                Doctor => await DoctorCommand.RunAsync(WithConfig(config)),
                Serve => await HostCommand.RunServeAsync(WithConfig(config)),
                Open => await HostCommand.OpenAsync(config),
                Scenarios => await ScenarioCommands.RunAsync(WithConfig(config, "list")),
                Down => await RunPick("down", config),
                Nuke => await ComposeCommands.RunAsync("nuke", WithConfig(config)),
                _ when choice.StartsWith("start ", StringComparison.Ordinal) =>
                    await ComposeCommands.RunRoleAsync(WithConfig(config, choice["start ".Length..])),
                _ when choice.StartsWith("up ", StringComparison.Ordinal) =>
                    await ComposeCommands.RunAsync("up", WithConfig(config, choice["up ".Length..])),
                _ when choice == Combine => await CombineAsync(config),
                _ => 0,
            };

            if (code != 0)
                AnsiConsole.MarkupLine($"[yellow]exit {code}[/]");
        }
    }

    private const string Exit = "beenden";
    private const string Validate = "devkit.yaml prüfen";
    private const string Doctor = "doctor — Stack prüfen";
    private const string Serve = "serve — Workbench starten";
    private const string Open = "open — Workbench im Browser";
    private const string Scenarios = "scenarios list — Szenarien zeigen";
    private const string Down = "down — Umgebung stoppen";
    private const string Nuke = "nuke — alles des Projekts entfernen";
    private const string Combine = "frei kombinieren — eigene Umgebung zusammenstellen";

    private static SelectionPrompt<string> BuildMenu(DevKitConfig config)
    {
        var items = new List<string> { Combine };

        foreach (var role in config.Roles)
            items.Add($"start {role.Name} — Rolle: {string.Join(" + ", role.Compose)}");

        items.Add("— Umgebung —");
        items.AddRange(config.Compose.Commands.Keys.Order().Select(c => $"up {c}"));
        items.AddRange(["— Workbench —", Serve, Open, Scenarios, Doctor, Validate,
                        "— Aufräumen —", Down, Nuke, Exit]);

        return new SelectionPrompt<string>()
            .Title("devkit · was tun?")
            .PageSize(18)
            .AddChoices(items);
    }

    /// <summary>Hängt den Config-Pfad an delegierte Argumente, damit Unterbefehle nicht neu suchen müssen.</summary>
    internal static string[] WithConfig(DevKitConfig config, params string[] args) =>
        [.. args, "-c", config.ConfigPath];

    private static async Task<int> RunPick(string action, DevKitConfig config)
    {
        var picked = PickCommands(config, $"Was {action}?");
        return picked.Count == 0 ? 0 : await ComposeCommands.RunAsync(action, WithConfig(config, [.. picked]));
    }

    private static async Task<int> CombineAsync(DevKitConfig config)
    {
        var picked = PickCommands(config, "Befehle kombinieren (ADR 0006 — Reihenfolge plant der needs-Graph):");
        if (picked.Count == 0)
            return 0;

        AnsiConsole.MarkupLine($"[grey]Plan:[/] {string.Join(" → ", ComposePlanner.Expand(config, picked))}");
        return await ComposeCommands.RunAsync("up", WithConfig(config, [.. picked]));
    }

    private static List<string> PickCommands(DevKitConfig config, string question)
    {
        if (config.Compose.Commands.Count == 0)
        {
            Console.Error.WriteLine("devkit.yaml definiert keine compose.commands.");
            return [];
        }

        return AnsiConsole.Prompt(
            new MultiSelectionPrompt<string>()
                .Title(question)
                .NotRequired()
                .PageSize(12)
                .AddChoices(config.Compose.Commands.Keys.Order()));
    }
}
