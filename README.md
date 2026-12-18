# sopi-devkit

Generisches Entwickler-Werkzeug (Kommando `devkit`) für SoftwarePioniere-Projekte:
API-Workbench aus OpenAPI-Dokumenten, YAML-Szenarien, Compose-Orchestrierung, TUI für
Setup, Secrets und Tunnel. **Ohne Projektwissen** — jedes Projekt konfiguriert sich per
`devkit.yaml` im eigenen Config-Repo.

- Plan und Roadmap: [`docs/plan/devkit-plan.md`](docs/plan/devkit-plan.md)
- Entscheidungen: [`docs/adr/`](docs/adr/README.md) · Stand: [`docs/features.md`](docs/features.md)
- Vorgänger/Referenz: `orga-app-devkit` (wird erstes Config-Repo)

Status: **v0-Grundgerüst steht** — Core/Host/WebUI portiert und entorganisiert, CLI/TUI
funktionsfähig (config, up/down/nuke, doctor, scenarios, update), `devkit.yaml`-Schema v1,
Tests grün, GitHub Actions angelegt (erster Release-Lauf steht aus, bis ein Remote
konfiguriert ist). Vokabular- und orga-Migrations-Tickets: `docs/features.md`.
Arbeitsweise siehe [`AGENTS.md`](AGENTS.md).

## Kurzbedienung (nach Bau des CLI)

```bash
dotnet run --project src/DevKit.Cli -- config validate   # devkit.yaml im aktuellen Repo prüfen
dotnet run --project src/DevKit.Cli -- up infra api      # Compose-Kette nach needs-Graph
dotnet run --project src/DevKit.Cli -- doctor            # Stack-Ampel
dotnet run --project src/DevKit.Cli --                   # TUI-Menü (Rollen + freie Kombination)
```
