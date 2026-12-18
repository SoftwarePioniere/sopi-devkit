# T-0002 — devkit.yaml Schema v1, Loader, Validate, Config-Bridge

- Status: done
- Größe: L
- ADR: `docs/adr/0002-generisch-durch-devkit-yaml.md`, `docs/adr/0007-uebernahme-der-orga-kernregeln.md`
- Abhängig von: T-0001
- Betrifft: `src/DevKit.Core/Configuration`, `schema/`, `test/`

## Ziel

Das Projektwissen kommt vollständig aus `devkit.yaml`. `ConfigLoader` findet, interpoliert
und validiert sie; `ConfigBridge` übersetzt sie in die Engine-Laufzeit-Sicht. Kein harter
Projektname/-pfad/-Port mehr in `src/`.

## Kontext

ADR 0002 (projektblind) und 0005 (erst entkoppeln). Der Fork hatte orga-Werte hart:
`http://localhost:7000`, `/dev/auth/token`, `MandantId`-Header, `-v2`-Suffix, `SystemAdmin`,
Mandanten-Pfade, Mailpit, Compose. Diese Punkte werden zu Config-Feldern.

## Umsetzung

1. `DevKitConfig` + Subsections (project/api/auth/context/scenarios/compose/roles/features/
   ports/data); JSON-Schema `schema/devkit.schema.json` (draft 2020-12, Schema-Version `const: 1`).
2. `ConfigLoader`: `FindConfigFile` (cwd aufwärts), `${VAR:-default}`-Interpolation,
   `LoadFile`/`Load`, `Validate` → `ConfigIssue` (Error/Warning mit Code+Path).
3. `ComposePlanner`: needs-Graph (transitive Vorwegnahme, Topo, Zyklus) — Rollen und freie
   Kombination durch dieselbe Maschine (ADR 0006).
4. `ConfigBridge.Apply`: DevKitConfig → DevKitOptions; `defaultUser`-Fallback auf ersten
   Katalogbenutzer; Mailpit aus → leere URL.
5. Entorganisation der Engine: DocStore (`{name}`-Muster, Suffix, Filter), DevTokenService
   (`auth.provider`/users/tokenUrl), ApiCallService (Slot-Header aus context, api.headers),
   NotificationsClient (Signalpfade), ScenarioRunner (Vorlage + defaultUser), HealthService
   (links + loginCheck aus Config), DocName (Suffix parametrisiert), ContextSlotService
   ersetzt MandantenService, Host liest Config per `--config`/`DEVKIT_CONFIG`.

## Akzeptanzkriterien

- [x] Loader validiert Schema, URLs, Slots, Compose-Referenzen, Rollen, needs-Zyklus, defaultUser.
- [x] JSON-Schema deckt dieselben Schlüssel ab wie die POCOs.
- [x] Engine bezieht alle Außenwerte aus `DevKitConfig`/`DevKitOptions`, keine Orga-Literals in `src/`.
- [x] `dotnet test` grün.

## Verifikation

```bash
export PATH=$HOME/.dotnet:$PATH
dotnet test test/DevKit.Tests/DevKit.Tests.csproj        # 14/14 grün (0 failed)
dotnet run --project src/DevKit.Cli -- config show -c test/DevKit.Tests/Fixtures/sample
dotnet run --project src/DevKit.Cli -- config validate -c test/DevKit.Tests/Fixtures/sample
```

Erwartetes Ergebnis: Tests `succeeded: 14 / failed: 0`; `config validate` meldet `ok — keine
Befunde`; `config show` gibt die geparste Struktur mit den Sample-Werten zurück.

## Notizen

- Umgebungsvariablen-Interpolation ermöglicht CI/Container,BaseUrl & Co. zu überschreiben.
- Engine-Seitige Entorganisation ist mit Tests abgedeckt, die `ConfigBridge`-Effekte prüfen.
