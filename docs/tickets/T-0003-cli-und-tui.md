# T-0003 — CLI/TUI: devkit-Befehle, Compose, nuke, doctor, serve, scenarios

- Status: done
- Größe: L
- ADR: `docs/adr/0003-tui-orchestrator-webui-workbench.md`, `docs/adr/0006-rollen-als-vorbelegung-freie-kombinationen.md`, `docs/adr/0007-uebernahme-der-orga-kernregeln.md`
- Abhängig von: T-0002
- Betrifft: `src/DevKit.Cli`

## Ziel

Ein Kommando `devkit` steuert alles außer der Call-Arbeit: config, up/down/nuke, start
(Rolle), doctor, serve/open, scenarios, update, version — und ein TUI-Menü für die
freie Kombination (ADR 0003/0006).

## Umsetzung

1. `Program`: Kommando-Dispatch, `devkit help`, stiller Update-Check am Rand.
2. `ConfigCommands`: validate (Text/`--json`), show.
3. `ComposeCommands`: up/down aus `compose.commands` über den needs-Graph; `start <rolle>`;
   `nuke` nur eigenes Compose-Projekt + `data.dir`, Container bleiben gestoppt (ADR 0007),
   `--dry-run` gibt den exakten docker-Plan aus.
4. `DoctorCommand`: api/auth/openapi/mailpit/links/workbench als Spectre-Tabelle, Exit 1 bei fail.
5. `HostCommand`: serve (findet DevKit.Host neben devkit, setzt `DEVKIT_CONFIG`), open.
6. `ScenarioCommands`: list aus YAML; run über `/api/runs` + Statuspoll.
7. `UpdateCommand` + `UpdateProbe`: GitHub-Release-Check (gecacht, ≥ 24 h), `devkit update`
   mit SHA-256-Verifikation und Selbst-Tausch; `DEVKIT_NO_UPDATE_CHECK`.
8. `Tui`: Auswahlmenü (Rollen oben, „frei kombinieren" für Multi-Select, Einzelbefehle).

## Akzeptanzkriterien

- [x] config show/validate gegen Sample.
- [x] up/down/nuke real gegen Docker (Compose-Projekt sample-devkit) + `--dry-run`.
- [x] doctor zeigt api/auth/openapi/mailpit/links/workbench.
- [x] scenarios list + run.
- [x] update check (gecacht) + version; `devkit update` mit SHA-256-Selbst-Tausch.
- [x] `serve` öffnet die SPA über das im Release nebengestellte Host-Binary.
      (v0.1.1 am 2026-12-19: `GET /` → 200 SPA-HTML, `/api/health` 200.)
- [x] `start <rolle>` (needs-Graph, optional Szenario + `open`). needs-Graph und
      `open` mit `-c` verifiziert (T-0007); Szenario + `open` end-to-end gegen Host
      und Mock-API am 2026-12-19: Lauf `ok`, URL `http://localhost:14620`, Exit 0.
- [x] TUI-Menü: Rollen, freie Kombination, Einzelbefehle.

## Verifikation

```bash
export PATH=$HOME/.dotnet:$PATH
S=test/DevKit.Tests/Fixtures/sample
dotnet run --project src/DevKit.Cli -- config validate -c $S            # ok — keine Befunde
dotnet run --project src/DevKit.Cli -- up api --dry-run -c $S           # infra -> api
dotnet run --project src/DevKit.Cli -- up infra -c $S                   # Container hoch
dotnet run --project src/DevKit.Cli -- down infra -c $S                 # Container weg
dotnet run --project src/DevKit.Cli -- nuke --dry-run -c $S             # down --remove-orphans --volumes
dotnet run --project src/DevKit.Cli -- doctor -c $S                     # Ampel, Exit 1 ohne API
dotnet run --project src/DevKit.Cli -- scenarios list -c $S             # sample.minimal
```

Erwartetes Ergebnis (lokal belegt): validate `ok`; `up api --dry-run` plant
`infra → api`; `up infra` startet und `down infra` entfernt `sample-devkit-whoami-1`;
`nuke --dry-run` zeigt den projektbezogenen `down ... --volumes`; doctor malt die
Tabelle (api/auth/openapi/mailpit `fail`, workbench `off`, Exit 1).

## Notizen

- `serve`/`open` und `update`: mit Release-Binary v0.1.1 verifiziert (`serve` liefert SPA,
  `update --check` ok).
- `start <rolle>` nutzt denselben `ComposePlanner` wie `up`; mit Sample-Rollen geprüft
  (T-0007/`open`, Szenario-Pfad mit Temp-Config gegen Mock-API).
- Fixture `test/…/sample/scenarios/sample.minimal.yaml` auf das aktuelle Vokabular
  umgestellt (`doc`/`op`/`expect`, kein altes `method`/`verify.status`); Parser-Test
  `ScenarioFixtureTests.Sample_minimal_ist_gueltig`.
