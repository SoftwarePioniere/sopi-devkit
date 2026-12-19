# sopi-devkit

Generisches Entwickler-Werkzeug (Kommando `devkit`) für SoftwarePioniere-Projekte:
API-Workbench aus OpenAPI-Dokumenten, YAML-Szenarien, Compose-Orchestrierung, TUI für
Setup, Secrets und Tunnel. **Ohne Projektwissen** — jedes Projekt konfiguriert sich per
`devkit.yaml` im eigenen Config-Repo.

- Plan und Roadmap: [`docs/plan/devkit-plan.md`](docs/plan/devkit-plan.md)
- Entscheidungen: [`docs/adr/`](docs/adr/README.md) · Stand: [`docs/features.md`](docs/features.md)
- Vorgänger/Referenz: `orga-app-devkit` (wird erstes Config-Repo)

Status: **v0-Grundgerüst steht, Release v0.1.2 verifiziert** — Core/Host/WebUI portiert
und entorganisiert, CLI/TUI funktionsfähig (config, up/down/nuke, doctor, scenarios,
update), `devkit.yaml`-Schema v1, Tests grün (21/21), Release-Kanal mit Installern für
Linux/macOS/Windows. Offen: Vokabular- und orga-Migrations-Tickets (T-0005/T-0006):
`docs/features.md`.
Arbeitsweise siehe [`AGENTS.md`](AGENTS.md).

## Installation

Ein Binary pro Plattform, self-contained (kein .NET nötig), SPA enthalten:

Linux / macOS:

```bash
# neuestes Release
curl -fsSL https://raw.githubusercontent.com/SoftwarePioniere/sopi-devkit/main/install.sh | bash
# oder mit Ziel/Tag:
./install.sh --version v0.1.2 --dir ~/tools/devkit
```

Windows (PowerShell):

```powershell
# neuestes Release
irm https://raw.githubusercontent.com/SoftwarePioniere/sopi-devkit/main/install.ps1 | iex
# oder mit Ziel/Tag:
.\install.ps1 -Version v0.1.2 -Dir D:\tools\devkit
```

Beide Skripte laden das Release-ZIP (`linux-x64`, `linux-arm64`, `osx-arm64`, `osx-x64`,
`win-x64`, `win-arm64`), prüfen die SHA-256 aus den Release-Prüfsummen und legen
`devkit`, `DevKit.Host`, `wwwroot/` und `schema/` gemeinsam ab (der Host braucht die
Dateien neben sich). Updates danach über `devkit update` (ADR 0004).

## Aus dem Quellcode starten

Voraussetzungen: .NET SDK 11 (siehe `global.json`) und Node.js/npm für die WebUI.

```bash
git clone https://github.com/SoftwarePioniere/sopi-devkit.git
cd sopi-devkit

# WebUI bauen (einmalig bzw. nach SPA-Änderungen) → src/DevKit.Host/wwwroot
cd webui
npm ci
npm run build
cd ..

# .NET bauen und Tests ausführen
dotnet build DevKit.slnx
dotnet test test/DevKit.Tests
```

Die CLI im Quellbaum entspricht dem installierten Kommando `devkit`:

```bash
dotnet run --project src/DevKit.Cli -- version
dotnet run --project src/DevKit.Cli -- config validate -c test/DevKit.Tests/Fixtures/sample
dotnet run --project src/DevKit.Cli -- up api --dry-run -c test/DevKit.Tests/Fixtures/sample
dotnet run --project src/DevKit.Cli -- doctor -c <pfad-zum-config-repo>
dotnet run --project src/DevKit.Cli --                 # TUI-Menü (interaktives Terminal, sucht devkit.yaml im cwd)
dotnet run --project src/DevKit.Cli -- -c test/DevKit.Tests/Fixtures/sample   # TUI mit Config-Pfad
```

Die TUI startet auch explizit mit `devkit tui [-c <pfad>]` (im Quellbaum z. B.
`dotnet run --project src/DevKit.Cli -- tui -c test/DevKit.Tests/Fixtures/sample`).

`<pfad-zum-config-repo>` ist ein Verzeichnis mit `devkit.yaml` (oder der direkte Pfad zur
Datei); ohne `-c` wird im aktuellen Verzeichnis gesucht. Nach `dotnet build` kann auch
`serve` genutzt werden; es findet `DevKit.Host` unter `src/DevKit.Host/bin/`.

Zum Ausprobieren liegt eine vollständige Beispiel-Config unter
`test/DevKit.Tests/Fixtures/sample/devkit.yaml` (inkl. `docker/`, `scenarios/`,
`users/`); `-c test/DevKit.Tests/Fixtures/sample` funktioniert direkt. Die Sample-API
läuft nicht wirklich auf `localhost:7000` — `doctor`/API-Calls melden dort erwartungsgemäß
Fehler, Compose- und Config-Befehle funktionieren.

Workbench (SPA + API) aus dem Quellbaum starten:

```bash
# Host direkt starten (Content Root src/DevKit.Host, liefert gebautes wwwroot) → :4620
# Hinweis: --config hier absolut angeben (bzw. mit $PWD), weil der Host-Prozess
# relativ zu src/DevKit.Host startet. Beispiel mit der Sample-Fixture:
dotnet run --project src/DevKit.Host -- --config="$PWD/test/DevKit.Tests/Fixtures/sample/devkit.yaml"

# Alternativ Entwicklungsmodus mit Hot Reload:
dotnet run --project src/DevKit.Cli -- serve -c test/DevKit.Tests/Fixtures/sample   # Terminal 1: Host/API auf :4620
cd webui && npm run dev                                                              # Terminal 2: Vite auf :4621, proxyt /api → :4620
```

Unter Windows (PowerShell) den Config-Pfad z. B. mit
`--config="$((Get-Location).Path)\test\DevKit.Tests\Fixtures\sample\devkit.yaml"` übergeben.

Die Workbench läuft dann unter `http://localhost:4620` (bzw. mit Vite unter
`http://localhost:4621`).

## Kurzbedienung

```bash
devkit config validate         # devkit.yaml im aktuellen Repo prüfen
devkit up infra api            # Compose-Kette nach needs-Graph
devkit doctor                  # Stack-Ampel
devkit serve                   # Workbench (SPA) unter http://localhost:4620
devkit                         # TUI-Menü im aktuellen Config-Repo
devkit -c <pfad>               # TUI-Menü mit Config-Pfad (auch: devkit tui -c <pfad>)
```
