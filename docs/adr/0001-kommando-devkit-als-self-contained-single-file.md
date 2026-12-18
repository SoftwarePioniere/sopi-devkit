# 0001 — Kommando `devkit`, Verteilung als .NET self-contained Single-File

- Status: accepted
- Datum: 2026-12-18
- Betrifft: `sopi-devkit` (Repo-Struktur, CI, Releases)
- Supersedes: —

## Kontext

Das generische Devkit (Plan §1) soll schnell installierbar und aktualisierbar sein,
ohne dass Nutzer eine Laufzeitumgebung mitbringen. Der existierende Kern
(`../orga-app-devkit`: Engine, Host, React-SPA) ist .NET 8+ / C# und soll weitergenutzt
werden (ADR 0005). Verteilt wird über GitHub Releases unter `SoftwarePioniere`.

Der Mensch hat Naming und Stack entschieden (2026-12-18): Repo `sopi-devkit` (Bau durch
SoftwarePioniere), Startkommando `devkit`.

## Entscheidung

1. Das Repo heißt `sopi-devkit`; Binary und Kommando heißen `devkit`.
   Nutzerdaten liegen unter `~/.config/devkit/`.
2. Verteilt wird ein **.NET self-contained single-file Publish** pro Plattform
   (`linux-x64`, `osx-arm64`, `win-x64`) über GitHub Releases; die React-SPA wird als
   `wwwroot` ins Binary eingebettet. Eine .NET-Runtime ist beim Nutzer nicht nötig.
3. Release-Tags: `latest` (beweglich) und `sha-<7>` (pinnbar) — gleiches Muster wie beim
   Vorgänger für die Devkit-Images (orga-ADR 0026), hier ohne Registry.

## Alternativen

- **dotnet global tool** — verworfen: setzt .NET-SDK/-Runtime voraus und hat keinen
  sauberen Self-Update-Weg (ADR 0004).
- **Go/Rust-Neuentwicklung** — verworfen: hübschere Distribution, aber Engine, Host und
  SPA wären weggeworfen; der Migrationsaufwand stünde in keinem Verhältnis.
- **Template-Repo statt generisches Tool** — siehe ADR 0002.

## Konsequenzen

- **+** Ein Download, kein Installer, keine Runtime-Abhängigkeit; `devkit update` kann
  das Binary selbst tauschen.
- **−** Binary-Größe ~70–90 MB pro Plattform; drei Plattform-Builds in der CI.
- **→** CI-Job für Releases (Build, Smoke `devkit --version`, Publish) als v0-Ticket.
- **→** Trimm-Möglichkeiten (PublishTrimmed, Crossgen) sind Optimierung, nicht v0-Zwang.
