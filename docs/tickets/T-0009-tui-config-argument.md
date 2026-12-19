# T-0009 — TUI mit `-c <pfad>` bzw. `devkit tui` startbar machen

- Status: done
- Größe: S
- ADR: `docs/adr/0003-tui-orchestrator-webui-workbench.md`
- Abhängig von: T-0008
- Betrifft: `src/DevKit.Cli/Program.cs`, `src/DevKit.Cli/Tui.cs`

## Ziel

Die TUI lässt sich aus jedem Verzeichnis mit `devkit -c <pfad>` (bzw. `--config <pfad>`)
oder explizit mit `devkit tui [-c <pfad>]` starten; `devkit` ohne Argumente bleibt wie bisher.

## Kontext

`Program.cs` startete die TUI nur bei `args.Length == 0`; `devkit -c <pfad>` landete im
`default`-Zweig („Unbekannter Befehl '-c'"). `Tui.RunAsync` konnte `-c` zwar über
`CliCommon.LoadConfig` auswerten, bekam die Argumente aber nie. Seit T-0008 reichen die
TUI-Delegationen den Config-Pfad weiter — der Einstieg fehlte.

## Scope

### In

- `Program`: TUI-Route für keine Argumente, `-c`/`--config <pfad>` und `tui`
  (`tui` wird vor `Tui.RunAsync` abgestreift, Rest inkl. `-c` bleibt).
- `Tui.IsTuiStart(args)` als testbare Erkennung.
- Hilfe nennt `tui` und den `-c`-Start.

### Out

- `--config=<pfad>`-Schreibweise (bestehende CLI-Konvention ist `-c|--config <pfad>`).
- Änderungen am Menü oder an Unterbefehlen.

## Umsetzung

1. `Tui.IsTuiStart` ergänzen; `Program` routet vor dem Kommando-Switch.
2. `tui`-Zweig in `Program` entfernen (vom Helper abgedeckt), Hilfe aktualisieren.
3. Tests in `TuiTests` für die Erkennung.

## Akzeptanzkriterien

- [x] `devkit -c <pfad>` / `devkit --config <pfad>` / `devkit tui -c <pfad>` starten die TUI.
- [x] `devkit` ohne Argumente verhält sich unverändert.
- [x] `dotnet test` bleibt grün.

## Verifikation

```bash
dotnet test test/DevKit.Tests
S=test/DevKit.Tests/Fixtures/sample
dotnet run --project src/DevKit.Cli -- tui -c $S   # interaktives Menü mit Config
```

Erwartetes Ergebnis: Tests grün (inkl. `IsTuiStart`-Fälle); TUI zeigt Projekt/Config-Pfad
aus dem übergebenen `-c`-Ziel.

## Notizen

- `Tui.RunAsync` bekommt die Argumente direkt aus `Program` statt über
  `Environment.GetCommandLineArgs()`.
