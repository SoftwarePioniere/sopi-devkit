# ui

React 19 + Vite + TypeScript + Tailwind (Phase 1).

Panels:

1. **Kontext-Leiste** — User-Switcher, Mandant (aus `admin.GetMandantenListe` als Systemadmin), Health
2. **Explorer** — Scalar + Schema-Formulare, `doc`-Facette, direkter Call ohne Szenario
3. **History** — letzte Calls, Replay, Diff, `.http`-Export
4. **Szenarien** — Katalog, Run, Live-Timeline (Phase 2)
5. **Logs & Dienste** — SSE-Log, Mailpit, Seq, Zipkin, Swagger-UI

Der Host liefert die gebaute SPA aus (`wwwroot`), Port 4620. Details: `docs/adr/0002-…`.
