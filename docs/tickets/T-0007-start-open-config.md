# T-0007 — `start <rolle>`: Workbench-`open` verliert den Config-Pfad

- Status: done
- Größe: S
- ADR: `docs/adr/0003-tui-orchestrator-webui-workbench.md`, `docs/adr/0006-rollen-als-vorbelegung-freie-kombinationen.md`
- Abhängig von: T-0003
- Betrifft: `src/DevKit.Cli`

## Ziel

`devkit start <rolle> -c <pfad>` öffnet die Workbench mit demselben Port/Config wie
der Rollen-Start statt abzubrechen.

## Kontext

`ComposeCommands.RunRoleAsync` lädt die Config einmal, ruft für `role.open: workbench`
aber `HostCommand.RunOpenAsync([])` mit leerer Argumentliste auf
(`src/DevKit.Cli/ComposeCommands.cs:122-123`). `RunOpenAsync` lädt die Config erneut
ohne `-c` und sucht `devkit.yaml` im aktuellen Verzeichnis; außerhalb des Config-Repos
bricht der Rollen-Start mit „Kein devkit.yaml gefunden" und Exit 2 ab (beobachtet mit
`devkit-v0.1.1 start mit-api --dry-run -c test/…/sample`). Die bereits geladene
`DevKitConfig` ist vorhanden und enthält den Host-Port.

## Scope

### In

- `HostCommand` bekommt einen Einstieg, der die bereits geladene `DevKitConfig` nutzt.
- `RunRoleAsync` verwendet ihn für `open: workbench`.
- Der Aufruf mit `-c` außerhalb des Config-Verzeichnisses liefert Exit 0 und gibt die
  Workbench-URL mit dem konfigurierten `ports.host` aus.

### Out

- TUI-Delegation an `validate`/`doctor`/`serve`/`open`/`scenarios`/`down`/`nuke`
  (eigenes Ticket; gleiche Ursache, aber anderer Aufrufpfad).
- `--dry-run` für `start <rolle>`.

## Umsetzung

1. `HostCommand.OpenAsync(DevKitConfig)` als gemeinsamen Kern herausziehen;
   `RunOpenAsync(rest)` lädt die Config und delegiert.
2. `ComposeCommands.RunRoleAsync` ruft `HostCommand.OpenAsync(config)` auf.

## Akzeptanzkriterien

- [x] `devkit start <rolle> -c <pfad>` mit `open: workbench` gibt die URL aus, öffnet
      den Browser (Fallback bei fehlendem Browser) und endet mit Exit 0.
- [x] `dotnet test` bleibt grün.

## Verifikation

```bash
S=test/DevKit.Tests/Fixtures/sample
dotnet run --project src/DevKit.Cli -- start mit-api -c $S   # exit 0, http://localhost:4620
dotnet test test/DevKit.Tests                                # 17/17
```

Erwartetes Ergebnis: Rollen-Start plant/startet `infra → api`, druckt
`http://localhost:4620` ohne „Kein devkit.yaml gefunden" und endet mit Exit 0.

## Notizen

- Die doppelte Config-Suche in der TUI (`HostCommand.RunOpenAsync([])` usw.) war
  bewusst außerhalb dieses Tickets und ist in T-0008 erledigt.
