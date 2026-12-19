# T-0008 — TUI: delegierte Befehle verlieren `-c`/Config-Pfad

- Status: done
- Größe: S
- ADR: `docs/adr/0003-tui-orchestrator-webui-workbench.md`, `docs/adr/0006-rollen-als-vorbelegung-freie-kombinationen.md`
- Abhängig von: T-0003, T-0007
- Betrifft: `src/DevKit.Cli/Tui.cs`

## Ziel

Das TUI-Menü funktioniert auch außerhalb des Config-Verzeichnisses und mit `devkit -c <pfad>`
durchgehend: jede delegierte Aktion nutzt dieselbe geladene `devkit.yaml`.

## Kontext

`Tui.RunAsync` lädt die Config einmal mit `-c` (`Tui.cs:24`), ruft die Unterbefehle danach
aber ohne Config-Pfad auf: `ConfigCommands.RunAsync(["validate"])`, `DoctorCommand.RunAsync([])`,
`HostCommand.RunServeAsync([])`, `HostCommand.RunOpenAsync([])`,
`ScenarioCommands.RunAsync(["list"])` sowie `ComposeCommands.RunAsync`/`RunRoleAsync`
(`Tui.cs:43-54`, `RunPick`, `CombineAsync`). Jeder Aufruf sucht `devkit.yaml` erneut im
aktuellen Verzeichnis und bricht außerhalb des Config-Repos mit „Kein devkit.yaml gefunden"
ab (gleiche Ursache wie T-0007, anderer Aufrufpfad).

## Scope

### In

- Helfer `Tui.WithConfig(config, args...)`, der `-c <ConfigPath>` an delegierte Argumente hängt.
- Alle Delegationen im TUI-Menü (`validate`, `doctor`, `serve`, `open`, `scenarios`,
  `down`, `nuke`, `up`, `start`, `frei kombinieren`) nutzen ihn.

### Out

- Verhalten der Unterbefehle selbst (unverändert).
- Neue Menüpunkte oder Layout-Änderungen.

## Umsetzung

1. `Tui.WithConfig` als `internal static` (Tests via vorhandenes `InternalsVisibleTo`).
2. Delegationsaufrufe auf `WithConfig(config, …)` umstellen.

## Akzeptanzkriterien

- [x] Jede TUI-Delegation enthält `-c <ConfigPath>` der geladenen Config (Unit-Test).
- [x] `dotnet test` bleibt grün.

## Verifikation

```bash
dotnet test test/DevKit.Tests   # inkl. TuiTests.WithConfig_haengt_ConfigPfad_an
```

Erwartetes Ergebnis: Tests grün; `WithConfig` liefert `["validate", "-c", "<abs>"]`.

## Notizen

- T-0007 hat denselben Fehler für `start <rolle>` → `open` behoben; dieses Ticket schließt
  die übrigen TUI-Aufrufpfade.
