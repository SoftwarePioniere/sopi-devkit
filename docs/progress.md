# Progress — sopi-devkit

Chronik mit Datum und Verifikation. Kein Status-Update ohne Datum.

## 2026-12-18 — Konstitution: Plan und Grundsatz-ADRs

- Repo `sopi-devkit` gegründet (leer, `main` ohne Commits zu diesem Zeitpunkt);
  Diskussion mit dem Menschen über Generisch-Machen von `orga-app-devkit`.
- Entschieden (Mensch, je empfohlene Option): .NET self-contained Single-File als
  `devkit` · TUI = Orchestrator / WebUI = Workbench · Update-Check + `devkit update` ·
  v0 = Fork + Entorganisieren, neue Features danach.
- Angelegt: `docs/plan/devkit-plan.md`, `docs/adr/0000–0005` + Index,
  `docs/tickets/_template.md`, `docs/features.md`, dieses Progress, `AGENTS.md`.
- Verifikation: `ls docs/plan docs/adr docs/tickets` zeigt die Artefakte; ADR-Status
  `accepted` entspricht den vier Entscheidungsrunden dieses Datums.

## 2026-12-18 — v0-Implementierung: Port, Schema v1, CLI/TUI, Entorganisation, Actions

- **Port (T-0001 done):** Fork aus `../orga-app-devkit` → `src/DevKit.Core` (Engine + Scenarios),
  `src/DevKit.Host`, `webui/`. Namespace `OrgaApp.DevKit.*` → `DevKit.*`. `dotnet build DevKit.slnx`
  grün; `webui`: `npm run typecheck` + `npm run build` → `src/DevKit.Host/wwwroot`.
- **`devkit.yaml` Schema v1 + Loader/Bridge (T-0002 done):** `DevKitConfig`, `ConfigLoader`
  (find/`${VAR}`/validate), `ComposePlanner` (needs-Graph), `ConfigBridge`,
  `schema/devkit.schema.json`. **Entorganisation der Engine:** DocStore, DevTokenService
  (`auth.provider`), ApiCallService (Slot-Header, api.headers), NotificationsClient,
  ScenarioRunner, HealthService (features.links/loginCheck), DocName (Suffix param),
  `ContextSlotService` ersetzt `MandantenService`, Host liest `--config`/`DEVKIT_CONFIG`.
  Kein harter Orga-Pfad/-Port/-Token-Endpoint mehr in `src/`.
- **CLI/TUI (T-0003 in-progress):** `Program`, `ConfigCommands`, `ComposeCommands`
  (up/down/nuke/start, `--dry-run`), `DoctorCommand`, `HostCommand` (serve/open),
  `ScenarioCommands`, `UpdateCommand`+`UpdateProbe` (SHA-256), `Tui`-Menü.
- **GitHub Actions (T-0004 in-progress):** `ci.yml`, `release.yml` (Matrix, ZIP, SHA-256,
  latest/sha-<7>).
- **Tests:** `dotnet test` = **14 passed / 0 failed** (ConfigLoader, ComposePlanner, ConfigBridge).

### Verifikation (ausgeführt)

```
$ dotnet build DevKit.slnx                          → Build succeeded
$ dotnet test test/DevKit.Tests                     → succeeded: 14, failed: 0
$ devkit config validate  -c test/…/sample          → ok — keine Befunde
$ devkit config show      -c test/…/sample          → JSON mit sample-projekt
$ devkit up api --dry-run -c test/…/sample          → plant infra -> api
$ devkit up infra      -c test/…/sample             → sample-devkit-whoami-1 Up
$ devkit down infra    -c test/…/sample             → Container/Network Removed
$ devkit nuke --dry-run  -c test/…/sample           → docker compose … down --remove-orphans --volumes
$ devkit doctor          -c test/…/sample           → Tabelle (api/auth/openapi/mailpit fail, workbench off), exit 1
$ devkit scenarios list  -c test/…/sample           → sample.minimal
$ (Host) devkit serve / curl :4620/api/health       → HealthReport (checks api/openapi/mailpit)
$ (Host) GET :4620/api/slots                         → primary Mandant, [Mandant/MandantId/60]
$ (Host) GET :4620/api/mandanten (API weg)           → 503, sauber via DevKitExceptionMiddleware
$ (Host) GET :4620/index.html                        → SPA 200 (devkit.yaml-gesteuerter Host)
$ webui npm run typecheck / build                    → gebaut (warnings nur chunk-size)
```

### Offen / Grenzen

- **Release-Lauf steht aus:** Remote `SoftwarePioniere/sopi-devkit` ist eingerichtet, der
  erste **CI-Lauf ist grün** (vom Menschen bestätigt, 2026-12-18). Noch offen: ein `v*`-Tag,
  der `release.yml` auslöst — erst damit sind `devkit serve`/`open`/`update` gegen echte
  Release-Binaries verifiziert (T-0003 AC serve/open, T-0004 letzte AC). In dieser Umgebung
  ist `gh` nicht angemeldet, der Tag muss vom Menschen gesetzt werden.
- **Szenario-Vokabular (T-0005 offen):** `mandant`/`Mandant` bleibt in Scenarios/RunModel/SPA
  als Fork-Übernahme; Generisch-Machen auf Kontext-Slot ist eigenes Ticket, nicht vergessen.
- **orga-Regeln:** ADR 0007 angenommen (nuke-Zielmenge, kein Reset, doc+op, maskierte Exports).
- **V0.1/V0.2:** setup/secrets/tunnel noch nicht begonnen (Plan §5).
- **`.opencode/`-Agenten:** noch nicht übernommen (Plan §6).
- **Noch ohne ADR (aus der Konstitution):** Default-Port-Überschreibungsregel,
  Trimm-Entscheidung (0001 →), Verhalten mehrerer Config-Repos auf einer Maschine
  (Host-Port je Projekt).

## 2026-12-19 — Erster Release-Lauf, Release-Fixes, Installer

- **Release v0.1.0:** Run `50415534810` schlug im Schritt „Publish" fehl — Ursache:
  `-p:Version=v0.1.0` (MSBuild verlangt numerische Version, das `v`-Präfix aus dem Tag).
  Fix im Workflow: `num` ohne `v` für `-p:Version`, `IncludeSourceRevisionInInformationalVersion=false`;
  zusätzlich `CoreVersion()`-Parsing im Update-Check (Build-Metadaten `+sha` ignorierten den
  Vergleich vorher). Neuer Lauf `50508341279` (Commit `1f41693`): **success**, Release `v0.1.0`
  mit drei ZIPs + `SHA256SUMS.txt`; Tags `latest` + `sha-1f41693` gesetzt.
- **Release-Binaries verifiziert (linux-x64):** ZIP heruntergeladen, SHA-256 gegen
  Release-Body geprüft (identisch), `devkit version` → `v0.1.0`, `devkit update --check` →
  „aktuell“, `devkit serve` startet den Host, `/api/slots` antwortet.
- **Zwei Release-Lücken gefunden und behoben:**
  1. Die SPA fehlte im ZIP (Single-File-Binary hat keinen `wwwroot`-Pfad; `File.Exists`
     schlug fehl). Fix: Host fällt auf `<BinaryDir>/wwwroot` zurück (PhysicalFileProvider),
     Workflow kopiert `wwwroot` ins Paket.
  2. `devkit update` parste die `SHA256SUMS.txt` mit `./`-Präfix nicht (Digest wurde
     verworfen). Fix: `ParseDigestBody()` normalisiert Namen; Tests ergänzt.
- **Install-Skripte:** `install.sh` (Linux/macOS) und `install.ps1` (Windows) — RID-Erkennung
  (linux/osx/win × x64/arm64), Release-Auflösung (`latest` oder `--version`), SHA-256 aus
  `SHA256SUMS.txt`, Installation in `~/.local/share/devkit` bzw. `%LOCALAPPDATA%\devkit`
  (Layout: `devkit`, `DevKit.Host`, `wwwroot/`, `schema/`), optionaler PATH-Eintrag/Symlink.
  Release-Matrix auf sechs RIDs erweitert.
- **Tests:** 17/17 (neu: `UpdateTests` — Digest-Body, `CoreVersion`).

### Verifikation (ausgeführt)

```
$ bash install.sh --dir /tmp/…/devkit-install-test --no-path
  → SHA-256 ok · installiert · devkit v0.1.0 · DevKit.Host gefunden
$ dotnet test …                                     → succeeded: 17, failed: 0
$ (Rel2-Test) Host-Publish + wwwroot neben Binary   → GET / → 200, SPA-HTML
```

## 2026-12-19 — v0.1.1 veröffentlicht und verifiziert

- **Release v0.1.1** (Tag auf `f972bf4`) vom Menschen bestätigt: installierbar und
  startet. Damit sind SPA im Paket, Host-Fallback und Digest-Parsing im Release
  ausgeliefert; letzte offene AC von T-0004 erfüllt.
- **Gegenprüfung hier (linux-x64):** `install.sh --version v0.1.1 --no-path` →
  SHA-256 ok, `devkit v0.1.1`, `DevKit.Host: gefunden`, `wwwroot/` und `schema/`
  im Zielverzeichnis; `devkit serve -c test/…/sample` → Host startet, `GET /` liefert
  200 mit SPA-HTML („DevKit Workbench"), `GET /api/health` 200 JSON.
- **Tests:** 17/17 grün (`dotnet test test/DevKit.Tests`).
- **Offen:** T-0003-AC `start <rolle>` (optional Szenario + `open`) nicht abgehakt;
  `start` plant/startet den needs-Graph, der `open`-Aufruf verliert aber `-c`/cwd
  („Kein devkit.yaml gefunden"). T-0005/T-0006 unverändert offen.

### Verifikation (ausgeführt)

```
$ git ls-remote --tags origin                 → v0.1.1 → f972bf4 (auch latest, sha-f972bf4)
$ bash install.sh --version v0.1.1 --dir /tmp/opencode/devkit-v011-test --no-path
  → Plattform: linux-x64 · Version: v0.1.1 · SHA-256 ok · devkit v0.1.1 · DevKit.Host: gefunden
$ /tmp/opencode/devkit-v011-test/devkit version → devkit v0.1.1 · DevKit.Host: gefunden
$ devkit serve -c test/…/sample + curl :4620/   → HTTP 200, SPA-HTML
$ curl :4620/api/health                         → HTTP 200, HealthReport-JSON
$ dotnet test test/DevKit.Tests                 → succeeded: 17, failed: 0
```

## 2026-12-19 — T-0007: `start <rolle>` öffnet Workbench mit geladener Config

- `HostCommand.OpenAsync(DevKitConfig)` herausgezogen; `ComposeCommands.RunRoleAsync`
  nutzt ihn statt `RunOpenAsync([])` — der `open`-Aufruf verliert `-c`/cwd nicht mehr.
  Ticket: `docs/tickets/T-0007-start-open-config.md` (done).
- Offen bleibt die TUI-Delegation (`HostCommand.RunOpenAsync([])`/`RunServeAsync([])`
  usw. in `Tui.cs`) — gleiche Ursache, eigener Aufrufpfad, nicht in T-0007.

### Verifikation (ausgeführt)

```
$ dotnet test test/DevKit.Tests                              → succeeded: 17, failed: 0
$ (cwd /workspaces/devkit) devkit start mit-api -c …/sample  → infra → api up, http://localhost:4620,
                                                               Browser-Fallback, exit 0
```

## 2026-12-19 — T-0008: TUI gibt Config-Pfad an alle Delegationen weiter

- `Tui.WithConfig(config, args...)` hängt `-c <ConfigPath>` an; alle Menü-Delegationen
  (`validate`, `doctor`, `serve`, `open`, `scenarios`, `down`, `nuke`, `up`, `start`,
  `frei kombinieren`) nutzen die einmal geladene Config statt erneut im cwd zu suchen.
  Ticket: `docs/tickets/T-0008-tui-config-path.md` (done); Tests `TuiTests`.

### Verifikation (ausgeführt)

```
$ dotnet test test/DevKit.Tests → succeeded: 19, failed: 0 (neu: TuiTests)
```

## 2026-12-19 — T-0003 abgeschlossen: `start <rolle>` mit Szenario + `open` end-to-end

- Rollen-Start mit `open: workbench` und `scenario: sample.minimal` gegen laufenden Host
  (Temp-Config mit Host-Port 14620, Mock-API 17001 mit `common-v2`/`GetIdentity`) aus
  einem fremden cwd geprüft: Lauf `ok`, Workbench-URL gedruckt, Exit 0.
  T-0003 damit auf `done` (letzte offene AC).
- Fixture `sample.minimal.yaml` auf `doc`/`op` + `expect.status` umgestellt (altes
  `method`/`verify.status` entfernt) und Parser-Test `ScenarioFixtureTests` ergänzt.

### Verifikation (ausgeführt)

```
$ devkit start scenario-test -c /tmp/opencode/t0003/devkit.yaml   (cwd /workspaces/devkit)
  → Rolle 'scenario-test':  + szenario sample.minimal
  → Lauf 20261219-182530-162bea … ok
  → http://localhost:14620 · Browser-Fallback · exit 0
$ (Run-Report) status ok, Schritt statusCode 200 (GET /identity)
$ dotnet test test/DevKit.Tests → succeeded: 20, failed: 0 (neu: ScenarioFixtureTests)
```

## 2026-12-19 — T-0009: TUI mit `-c <pfad>` / `tui` startbar

- `Tui.IsTuiStart(args)` erkennt leere Argumentliste, `-c`/`--config` und `tui`;
  `Program` routet vor dem Kommando-Switch zur TUI (bei `tui` ohne das Wort selbst).
  Hilfe nennt `tui`; README-Quellcode-Beispiel zeigt `-c` für die TUI.
  Ticket: `docs/tickets/T-0009-tui-config-argument.md` (done).

### Verifikation (ausgeführt)

```
$ dotnet test test/DevKit.Tests/DevKit.Tests.csproj → succeeded: 21, failed: 0 (neu: IsTuiStart)
$ devkit tui -c test/…/sample  → erreicht TUI (im nicht-interaktiven Lauf: Terminal-Hinweis)
$ devkit -c /tmp/nope/…        → erreicht TUI (loadet Config, Terminal-Hinweis)
$ devkit help                  → listet tui
```

## 2026-12-19 — Release v0.1.2 veröffentlicht

- Tag `v0.1.2` auf `342ba6c` (T-0007/T-0008/T-0009 + Doku); Release-Run
  `50533046361` **success**: alle 6 Matrix-Builds und Release-Job grün.
- Assets: sechs ZIPs (`linux-x64`, `linux-arm64`, `osx-arm64`, `osx-x64`, `win-x64`,
  `win-arm64`) + `SHA256SUMS.txt` im Release-Body; bewegliche Tags `latest` und
  `sha-342ba6c` gesetzt.
- Installer-Smoke hier (linux-x64): `install.sh --version v0.1.2` → SHA-256 ok,
  `devkit v0.1.2`, `DevKit.Host: gefunden`; `devkit help` listet `tui`.

### Verifikation (ausgeführt)

```
$ git push origin v0.1.2                              → Run 50533046361 (release) success
$ gh api …/releases/tags/v0.1.2 (curl)                → 6 ZIPs + SHA256SUMS.txt, kein Draft
$ git ls-remote --tags origin                         → latest, sha-342ba6c, v0.1.2 auf 342ba6c
$ install.sh --version v0.1.2 --dir /tmp/… --no-path  → SHA-256 ok · devkit v0.1.2
```
