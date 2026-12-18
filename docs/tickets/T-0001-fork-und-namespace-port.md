# T-0001 — Fork und Namespace-Port nach sopi-devkit

- Status: done
- Größe: M
- ADR: `docs/adr/0005-v0-fork-und-entorganisieren.md`
- Abhängig von: —
- Betrifft: `src/DevKit.Core`, `src/DevKit.Host`, `webui/`

## Ziel

Engine, Host und SPA liegen als `DevKit.Core`, `DevKit.Host` und `webui/` in diesem Repo
und bauen unverändert (Verhalten identisch zum Fork-Stand, Namespace `OrgaApp.DevKit.*` → `DevKit.*`).

## Kontext

ADR 0005 Punkt 1: v0 forked den verifizierten Kern, bevor entorganisiert wird. Reine
Kopie mit zwei Ersetzungen — keine Logikänderung im Port-Schritt (halten den Diff prüfbar).

## Umsetzung

1. `OrgaApp.DevKit.Engine` → `DevKit.Core` (19 + 14 Szenario-Dateien, Unterordnerstruktur gleich).
2. `OrgaApp.DevKit.Host` → `DevKit.Host` (Program + 5 Endpoints + appsettings).
3. `ui/` → `webui/` (32 Dateien; package-Name, vite-outDir, index-Titel angepasst).
4. Projektgerüst: `DevKit.slnx`, `Directory.Build.props`, `Directory.Packages.props`
   (YamlDotNet, SignalR-Client, Spectre.Console, TUnit), `global.json`, csproj für Core/Host/Cli/Tests.

## Akzeptanzkriterien

- [x] Kein `OrgaApp` in quellenseitigen Dateien (`.cs`, `.ts`, `.tsx`, `.json`, `.yaml`).
- [x] `dotnet build DevKit.slnx` folgt dem Port (vor der Entorganisation in T-0002..).
- [x] `webui`: `npm run typecheck` und `npm run build` grün, `wwwroot` im Host.

## Verifikation

```bash
export PATH=$HOME/.dotnet:$PATH
dotnet build DevKit.slnx                       # Build succeeded
grep -rn OrgaApp src webui/src schema test --include='*.cs' --include='*.ts' --include='*.tsx'
```

Erwartetes Ergebnis: Build grün; kein `OrgaApp`-Treffer in Quell-/Schema-/Test-Dateien
(Rest nur in `.dll`/`.pdb`-Build-Artefakten unter `bin/`, die nicht eingecheckt werden).

## Notizen

- Die `.dll`/`.pdb` unter `bin/` stammen aus dem Build und enthalten den alten Text als
  Assembly-Metadaten-Reste der Referenzen — nicht quellenseitig, kein Befund.
