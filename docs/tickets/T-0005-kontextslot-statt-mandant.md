# T-0005 — Szenario-Vokabular generisch: mandant → Kontext-Slot

- Status: open
- Größe: L
- ADR: `docs/adr/0002-generisch-durch-devkit-yaml.md` (Punkt 4), `docs/adr/0007-uebernahme-der-orga-kernregeln.md`
- Abhängig von: T-0002
- Betrifft: `src/DevKit.Core/Scenarios`, `src/DevKit.Host`, `webui/src`

## Ziel

Das Szenario-Schema und die Workbench sprechen vom **Kontext-Slot**, nicht von
„Mandant": YAML-Schlüssel, Run-Modelle, Host-Verträge und SPA-Beschriftungen werden
generisch; der orga-Fall bleibt als Config (Slot „Mandant", Header `MandantId`) abbildbar.

## Kontext

v0 (T-0001–T-0003) deliberately übernommen: `RunOptions.Mandant/MandantMode/NewMandantId`,
`ScenarioModel.Mandant`, `RunReport.Mandant*`, YAML `mandant:`/`mandantMode:`,
`WorkbenchContext.Mandant`, Host-Route `/api/mandanten` (Alias), SPA-Texte. Das ist
v0-Schuld — dokumentiert in `docs/progress.md`.

## Scope

### In

- YAML: `context:`/`contextMode:` (+ Lese-Aliasse `mandant`/`mandantMode` für Übergang, Deprecated-Warnung).
- `RunOptions`/`RunReport`/`ScenarioModel`/`ScenarioDefaults`: Slot-Wort → `Context…`.
- Host: `/api/slots/{name}/items` wird Hauptweg; `/api/mandanten` aliasweise.
- SPA: Beschriftung/State über Slot-Metadaten aus `/api/slots` (Label, Header) statt Festtext.

### Out

- Mehrere gleichzeitige Slots in der Kontext-Leiste (ein Primär-Slot bleibt v0-Verhalten).
- KeyVault/Setup/Tunnel (eigene Tickets v0.1/v0.2).

## Akzeptanzkriterien

- [ ] Kein `Mandant`-String mehr in `src/` und `webui/src/` außer Kompatibilitäts-Aliassen.
- [ ] Bestehende orga-Szenarien laufen unverändert (Aliasse) mit Deprecation-Hinweis.
- [ ] `devkit scenarios run` + Workbench-Timeline grün gegen ein gemocktes Fixture.

## Verifikation

```bash
dotnet test test/DevKit.Tests/DevKit.Tests.csproj
grep -rn Mandant src webui/src | grep -v 'Alias\|abandon\|legacy'
```

Erwartetes Ergebnis: Tests grün; Treffer nur noch in klar markierten Alias-Stellen.

## Notizen

- Migrationslauf: einmalige YAML-Inspektion (`devkit scenarios lint`) kann beim Umstieg helfen.
