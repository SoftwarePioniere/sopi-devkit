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
