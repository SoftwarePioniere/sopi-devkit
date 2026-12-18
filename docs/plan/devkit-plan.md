# Plan — sopi-devkit (Generisches Devkit)

> Stand: 2026-12-18 · Entscheidungen: [ADR 0001–0005](../adr/README.md) ·
> Diskussionsgrundlage: Übernahme von `orga-app-devkit` zu einem generischen Tool.

## 1. Ziel

`sopi-devkit` ist das **generische Entwickler-Werkzeug** (Kommando `devkit`) für
SoftwarePioniere-Projekte: Workbench für API-Calls aus OpenAPI-Dokumenten,
Szenario-Engine, Compose-Orchestrierung, Setup (envx, KeyVault → user-secrets/`.env`),
ssh-Tunnel, Diagnose. Das Tool enthält **kein Projektwissen**; jedes Projekt bringt
seine Konfiguration selbst mit (`devkit.yaml` plus Szenarien, Compose-Dateien,
User-Kataloge) in einem eigenen Config-Repo.

Der Feature-Kern (Explorer, Szenarien, History, Mailpit-Verify, Container-Betrieb)
existiert bereits in `../orga-app-devkit` und wird dorthin überführt (ADR 0005),
bevor neue Funktionen (Setup, Secrets, Tunnel) darauf gebaut werden.

## 2. Namen und Identität

| Aspekt | Wert |
|---|---|
| Repo | `SoftwarePioniere/sopi-devkit` |
| Kommando/Binary | `devkit` (`devkit up`, `devkit scenarios`, `devkit update`) |
| Projekt-Config | `devkit.yaml` (Schema-Version `schema: 1`) |
| Nutzerdaten | `~/.config/devkit/` (Update-Cache, Context-Merken, Verweise auf Config-Repos) |
| Update-Kanal | GitHub Releases von `sopi-devkit` (`latest` + `sha-<7>`), Opt-out `DEVKIT_NO_UPDATE_CHECK=1` |

## 3. Architektur

```
src/DevKit.Core/          # projektblind
                        #   Config-Schema + Loader + validate
                        #   OpenAPI-Index, Call-History, AuthProvider-Abstraktion,
                        #   Kontext-Slots, Szenario-Engine (doc+op, Blöcke, data/forEach,
                        #   verify, signal, mail), Diagnose
src/DevKit.Cli/         # "devkit": TUI-Orchestrator (Spectre.Console) + Subcommands,
                        #   Setup/Secrets/Tunnel (v0.1/v0.2), Update-Mechanik
src/DevKit.Host/        # Kestrel: WebUI-API + eingebettete SPA (wwwroot)
webui/                  # React-SPA (Vite), baut nach Host/wwwroot;
                        #   orga-Vokabular wird durch generische Kontext-Slots ersetzt
schema/devkit.schema.json
```

- **Ein Binary:** self-contained single-file publish pro Plattform
  (`linux-x64`, `osx-arm64`, `win-x64`); die SPA ist eingebettet, kein Node zur Laufzeit
  nötig (ADR 0001). Die heutige `ui/`-Entwicklungskette (`npm run dev` + Proxy) bleibt.
- **Discovery:** `devkit` sucht `devkit.yaml` von cwd aufwärts; `-c <pfad>` übersteuert.
  Der Host läuft immer im Kontext genau eines gefundenen Config-Repos.
- **Rollenverteilung** (ADR 0003): TUI/CLI = Orchestrator (setup, secrets, compose,
  tunnel, Szenario starten, doctor, `devkit open`); WebUI = Workbench (Explorer,
  History, Timeline, Doku, Mails).

## 4. devkit.yaml (Schema v1, Entwurf)

Jedes Projekt-Config-Repo enthält mindestens:

```yaml
schema: 1
project:
  name: orga-app
  composeProject: orga-app-devkit        # Zielmenge für nuke (com.docker.compose.project)

api:
  baseUrl: http://localhost:7000
  healthPath: /health
  headers: { X-Client-Version: v2 }
  openApi:
    indexUrl: /swaggerdocs
    docUrl: /openapi/{name}.json           # {name} = voller Name (z. B. admin-v2)
    suffix: "-v2"
    filter: "-v2$"

auth:
  provider: dev-endpoint                 # dev-endpoint | none  (entra: später)
  usersUrl: /dev/auth/users
  tokenUrl: /dev/auth/token              # Body { "user": "<key>" }
  defaultUser: SystemAdmin
  usersFile: users/dev-users.json        # Katalog im Config-Repo

context:                                 # optionale Slots, ersetzt Mandant-Hardcoding
  - name: Mandant
    header: MandantId                    # Header, den der Host mit dem Slot-Wert setzt
    source:
      doc: admin
      op: GetMandantenListe
      as: SystemAdmin                    # Token-user für den Call (sonst: aktuell gewählter user)
      items: "$.items[*]"
      label: name
      value: id
    fallback:                            # optional, z. B. bei 403/leerer Liste
      doc: mandanten
      op: GetMeineMandanten              # ohne as → aktuell gewählter user

compose:
  files: [docker/compose.dev.yml]
  commands:                              # TUI-Menü: welche Umgebung für welche Anforderung
    infra: { profiles: [infra] }
    api:   { services: [api], needs: [infra] }
    full:  {}

roles:                                   # Vorbelegung (ADR 0006); freie Kombination bleibt möglich
  - name: clients-gegen-container-api
    compose: [infra, api]                # Referenzen auf compose.commands (needs-Graph sortiert)
    open: workbench                      # nach up im Browser öffnen (optional)
  - name: api-ide
    compose: [infra]

scenarios:
  path: scenarios/
  blocks: scenarios/_blocks/

ports: { host: 4620 }
features: { mailpit: { url: http://localhost:8025 } }
```

- `devkit setup` + KeyVault (v0.1) und `devkit tunnel` (v0.2) erweitern das Schema um
  die Sections `environments` (envx: subscription/tenant, keyvault, Mapping
  Geheimnis → user-secrets/`.env`) und `tunnel` (VM-Rolle, Ports) — nachrichtentauglich,
  Projekte lassen Sections weg, das Menü zeigt nur, was konfiguriert ist.
- **Rollen** (`roles:`, ADR 0006) sind Vorbelegungen aus `compose.commands` (+ optionalem
  `open`); das TUI startet Rollen **oder** frei kombinierbare Einzel-Commands — dieselbe
  needs-Graph-Maschine, Presets ohne Kapselung.
- `devkit config validate` prüft gegen das mitgelieferte JSON-Schema **und** die
  Semantik (Erreichbarkeit Docs, Pfadauflösung, Portkollisionen).
- Grundsatz: passt etwas nicht ins Schema, ist es ein Feature-Request am Tool oder
  ein Extension-Punkt — kein projektspezifischer Code im Core.

## 5. Roadmap

### v0 — Entorganisieren + Kern (Ziel: orga läuft vollständig auf dem generischen Tool)

1. **Fork** `src/OrgaApp.DevKit.Engine` + `Host` + `ui/` nach sopi-devkit
   (`DevKit.Core`, `DevKit.Host`, `webui/`); Referenz bleibt `../orga-app-devkit`.
2. **Schema v1** + Loader + `devkit config validate` (ADR 0002).
3. **Entorganisieren:** AuthProvider `dev-endpoint|none`; Kontext-Slot statt
   Mandant-Festcode; `dev-users.json`/Ports/Mailpit aus der Config; Szenario-Schema
   bleibt (`doc`+`op`, verify, Blöcke, data/forEach, signal, mail).
4. **CLI-Gerüst:** `devkit` mit TUI-Menü (Spectre.Console) und Subcommands
   `up|down|nuke|doctor|open|config|scenarios|serve`; Compose-Orchestrierung aus der
   Config (Profiles, `needs`, nuke nur eigenes Compose-Projekt, Container bleiben
   gestoppt — Regeln aus ADR 0044/0045 des Vorgängers werden Kernverhalten).
5. **Release-Kanal:** GitHub Actions baut taggete Releases (single-file, sha-Tag);
   `devkit update` + Start-Check (ADR 0004).
6. **orga migriert:** `orga-app-devkit` wird reines Config-Repo (devkit.yaml,
   scenarios/, docker/, users/, docs/Runbooks); `scripts/dev.sh` wandert ins Tool.

Verifikation v0: Workbench gegen orga-API wie heute (Explorer ~780 Operationen,
Szenarien `stammdaten.minimal` + `benutzer.einladen` grün, `doctor` grün) —
bei identischem Verhalten wie der Fork-Stand.

### v0.1 — Setup + Secrets

`devkit setup` und `devkit secrets pull`: envx-Auswahl, Azure-Login, KeyVault →
dotnet user-secrets / `.env` (Port der `orga-app-tools/setup-env.ps1`-Logik nach C#,
Mapping deklariert in `devkit.yaml`; secrets-Handling ohne Rückfrage nach
Plain-Text-Ausgabe).

### v0.2 — Tunnel

`devkit tunnel <name>`: ssh-Connect-Definitionen aus `devkit.yaml`
(Vorbild `orga-app-tools/ssh-connect.ps1`; AZ-VM-Ermittlung über `azure-*`-CLI,
kein PowerShell).

### Danach (nach Bedarf)

AuthProvider `entra` (Real-Env-Calls in der Workbench) · weitere Projekte als
Config-Repos · CI-Szenario-Lauf mit JUnit · Schema-Version 2, wenn Erweiterungs-punkte
den Bedarf zeigen.

## 6. Konsequenzen und Risiken

- **−** Doppelte Pflege, solange `orga-app-devkit` unverändert läuft: v0 wird daher in
  einem Zug migriert, der alte `dev.sh`-Weg wird mit v0-Release eingefroren.
- **−** Schema-Blähung ist die Hauptgefahr: neue Sections nur gegen ein nutzendes
  Projekt; `config validate` als Contract-Test des Config-Repos.
- **−** orga-spezifische Zusagen (Dev-Auth im API-Repo, `sub == Mail`) bleiben im
  Config-Repo dokumentiert, nicht im Tool.
- **→** ADR-/Ticket-/Progress-Workflow und Coach/Implementer-Agenten werden als
  Vorlage aus `orga-app-devkit` übernommen (`.opencode/` folgt mit v0-Implementierung).
- **→** Der Vorgänger-Plan `../orga-app-devkit/docs/plan/devkit-plan.md` und seine ADRs
  bleiben Referenz; übernahmewürdige Entscheidungen (nuken nur eigenes Projekt, kein
  Reset-Endpoint, dokumentgetriebene Szenarien) werden in sopi-ADRs zementiert.
