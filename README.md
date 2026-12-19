# sopi-devkit

Generisches Entwickler-Werkzeug (Kommando `devkit`) für SoftwarePioniere-Projekte:
API-Workbench aus OpenAPI-Dokumenten, YAML-Szenarien, Compose-Orchestrierung, TUI für
Setup, Secrets und Tunnel. **Ohne Projektwissen** — jedes Projekt konfiguriert sich per
`devkit.yaml` im eigenen Config-Repo.

- Plan und Roadmap: [`docs/plan/devkit-plan.md`](docs/plan/devkit-plan.md)
- Entscheidungen: [`docs/adr/`](docs/adr/README.md) · Stand: [`docs/features.md`](docs/features.md)
- Vorgänger/Referenz: `orga-app-devkit` (wird erstes Config-Repo)

Status: **v0-Grundgerüst steht, Release v0.1.1 verifiziert** — Core/Host/WebUI portiert
und entorganisiert, CLI/TUI funktionsfähig (config, up/down/nuke, doctor, scenarios,
update), `devkit.yaml`-Schema v1, Tests grün (17/17), Release-Kanal mit Installern für
Linux/macOS/Windows. Offen: `start`-Rolle mit `open`, Vokabular- und
orga-Migrations-Tickets: `docs/features.md`.
Arbeitsweise siehe [`AGENTS.md`](AGENTS.md).

## Installation

Ein Binary pro Plattform, self-contained (kein .NET nötig), SPA enthalten:

```bash
# Linux / macOS (neuestes Release)
curl -fsSL https://raw.githubusercontent.com/SoftwarePioniere/sopi-devkit/main/install.sh | bash
# oder mit Ziel/Tag:  ./install.sh --version v0.1.1 --dir ~/tools/devkit

# Windows (PowerShell)
irm https://raw.githubusercontent.com/SoftwarePioniere/sopi-devkit/main/install.ps1 | iex
# oder:  .\install.ps1 -Version v0.1.1 -Dir D:\tools\devkit
```

Beide Skripte laden das Release-ZIP (`linux-x64`, `linux-arm64`, `osx-arm64`, `osx-x64`,
`win-x64`, `win-arm64`), prüfen die SHA-256 aus den Release-Prüfsummen und legen
`devkit`, `DevKit.Host`, `wwwroot/` und `schema/` gemeinsam ab (der Host braucht die
Dateien neben sich). Updates danach über `devkit update` (ADR 0004).

## Kurzbedienung

```bash
devkit config validate         # devkit.yaml im aktuellen Repo prüfen
devkit up infra api            # Compose-Kette nach needs-Graph
devkit doctor                  # Stack-Ampel
devkit serve                   # Workbench (SPA) unter http://localhost:4620
devkit                         # TUI-Menü (Rollen + freie Kombination)
```

Im Quellbaum: `dotnet run --project src/DevKit.Cli -- <befehl>`.
