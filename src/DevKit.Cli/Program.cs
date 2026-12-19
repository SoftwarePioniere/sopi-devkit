using DevKit.Cli;
using DevKit.Core.Configuration;

// Update-Hinweis asynchron und still (ADR 0004): nie blockierend, nie ohne Netzwerk.
_ = UpdateProbe.StartQuietlyAsync();

if (Tui.IsTuiStart(args))
{
    var tuiArgs = args.Length > 0 && args[0].Equals("tui", StringComparison.OrdinalIgnoreCase)
        ? args[1..]
        : args;
    return await Tui.RunAsync(tuiArgs);
}

var command = args[0].ToLowerInvariant();
var rest = args[1..];

try
{
    switch (command)
    {
        case "config":   return await ConfigCommands.RunAsync(rest);
        case "up":       return await ComposeCommands.RunAsync("up", rest);
        case "down":     return await ComposeCommands.RunAsync("down", rest);
        case "nuke":     return await ComposeCommands.RunAsync("nuke", rest);
        case "start":    return await ComposeCommands.RunRoleAsync(rest);
        case "doctor":   return await DoctorCommand.RunAsync(rest);
        case "serve":    return await HostCommand.RunServeAsync(rest);
        case "open":     return await HostCommand.RunOpenAsync(rest);
        case "scenarios": return await ScenarioCommands.RunAsync(rest);
        case "update":   return await UpdateCommand.RunAsync(rest);
        case "version":  VersionCommand.Run(); return 0;
        case "--help" or "-h" or "help": return Help();
        default: return Unknown(command);
    }
}
catch (DevKit.Cli.CliAbortException)
{
    return 2; // Meldung schon ausgegeben
}
catch (Exception ex) when (ex is FileNotFoundException or InvalidDataException or InvalidOperationException)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}

static int Help()
{
    Console.WriteLine(
        """
        devkit — generische Entwicklungsumgebung (sopi-devkit)

        Verwendung: devkit <befehl> [optionen]  (ohne Befehl: TUI-Menü)

          tui                      TUI-Menü starten (auch: devkit -c <pfad>)
          config validate|show     devkit.yaml prüfen/anzeigen   (-c <pfad>, --json)
          up|down <command>...     Compose-Umgebungen starten/stoppen (kombinierbar)
          start <rolle>            Rollen-Vorbelegung starten (ADR 0006)
          nuke [--yes]             eigenes Compose-Projekt entfernen (Container+Volumes+.data)
          doctor                   Stack prüfen (API, Docs, Mailpit, Links, Host)
          serve|open               Workbench starten / im Browser öffnen
          scenarios list|run <id>  Szenarien (run über den laufenden Host)
          update [--check]         Release-Prüfung und Selbst-Update
          version                  Standsanzeige

        Common: -c|--config <pfad>  devkit.yaml oder Verzeichnis damit
        """);
    return 0;
}

static int Unknown(string command)
{
    Console.Error.WriteLine($"Unbekannter Befehl '{command}'. Hilfe: devkit help");
    return 2;
}
