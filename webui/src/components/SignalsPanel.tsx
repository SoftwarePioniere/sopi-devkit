import { useMemo, useState, type ReactNode } from "react";
import type { PushSend, PushSignal, RoomSignal, WebSocketSignal } from "../lib/api";
import { formatDateTime } from "../lib/format";
import { useHealth, usePushSignals, useWebSocketSignals } from "../lib/hooks";
import {
  defaultFacet,
  facetsFor,
  filterRowsByFacet,
  typeFilterText,
  type SignalFacet,
} from "../lib/workbench";
import { Empty, ErrorBox, Spinner } from "./atoms";
import { JsonView } from "./JsonView";

type Kind = "websockets" | "push";

type SignalRow = {
  id: string;
  /** Fachliche Herkunft der Zeile — bestimmt die Facette (ADR 0038). */
  facet: SignalFacet;
  time: string;
  title: string;
  type: string;
  /** Worauf der Typ-Filter dieser Facette wirkt (normalisiert). */
  typeText: string;
  mandantId: string;
  userId: string;
  search: string;
  detail: ReactNode;
};

const labels: Record<Kind, { title: string; trigger: string; startSwitch: string; link: string }> = {
  websockets: {
    title: "WebSockets",
    trigger: "PostSendWebSocketToUser",
    startSwitch: "StartWebSockets=true",
    link: "websockets",
  },
  push: {
    title: "Push",
    trigger: "PostSendTestPushNotification",
    startSwitch: "StartPushNotifications=true",
    link: "pushnotifications",
  },
};

function Chip({ label, value }: { label: string; value: ReactNode }) {
  if (value === null || value === undefined || value === "") return null;

  return (
    <span className="chip" title={`${label}: ${String(value)}`}>
      <span className="text-muted">{label}</span> {value}
    </span>
  );
}

function WsNotificationDetail({ item }: { item: WebSocketSignal }) {
  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap gap-1.5">
        <Chip label="Mandant" value={item.mandantId} />
        <Chip label="Typ" value={item.notificationType} />
        <Chip label="User" value={item.userId} />
        <Chip label="Name" value={item.userName} />
        <Chip label="Feature" value={item.featureId} />
        <Chip label="Empfänger" value={item.sendToAll ? "ALLE" : item.empfaengerBenutzerIds.join(", ")} />
        <Chip label="Zeit" value={formatDateTime(item.timeStampUtc)} />
      </div>
      {item.content ? (
        <div>
          <div className="mb-1 text-[10.5px] tracking-wide text-muted uppercase">Content</div>
          <pre className="max-h-64 overflow-auto rounded border border-line bg-panel p-2 font-mono text-[11px] whitespace-pre-wrap break-all">
            {item.content}
          </pre>
        </div>
      ) : null}
    </div>
  );
}

function RoomDetail({ item }: { item: RoomSignal }) {
  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap gap-1.5">
        <Chip label="Mandant" value={item.mandantId} />
        <Chip label="Room" value={item.roomName} />
        <Chip label="on" value={item.on} />
        <Chip label="roomId" value={item.roomId} />
        <Chip label="roomOn" value={item.roomOn} />
        <Chip label="User" value={item.userId} />
        <Chip label="Zeit" value={formatDateTime(item.timeStampUtc)} />
      </div>
      <div>
        <div className="mb-1 text-[10.5px] tracking-wide text-muted uppercase">Payload</div>
        <div className="rounded border border-line bg-panel font-mono text-[11.5px]">
          {item.payload ? <JsonView value={item.payload} depth={0} /> : <div className="p-2 text-muted">Kein Payload.</div>}
        </div>
      </div>
    </div>
  );
}

function PushNotificationDetail({ item }: { item: PushSignal }) {
  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap gap-1.5">
        <Chip label="Mandant" value={item.mandantId} />
        <Chip label="Typ" value={item.notificationType} />
        <Chip label="User" value={item.userId} />
        <Chip label="Feature" value={item.featureId} />
        <Chip label="Empfänger" value={item.sendToAll ? "ALLE" : item.empfaengerBenutzerIds.join(", ")} />
        <Chip label="Zeit" value={formatDateTime(item.timeStampUtc)} />
      </div>
      {item.titel ? <div className="text-[12.5px] font-semibold text-fg">{item.titel}</div> : null}
      {item.text ? <div className="text-[12px] whitespace-pre-wrap text-fg/90">{item.text}</div> : null}
      {item.data ? (
        <div>
          <div className="mb-1 text-[10.5px] tracking-wide text-muted uppercase">Data</div>
          <div className="rounded border border-line bg-panel font-mono text-[11.5px]">
            <JsonView value={item.data} depth={0} />
          </div>
        </div>
      ) : null}
    </div>
  );
}

function PushSendDetail({ item }: { item: PushSend }) {
  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap gap-1.5">
        <Chip label="Mandant" value={item.mandantId} />
        <Chip label="Typ" value={item.notificationType} />
        <Chip label="Status" value={`${item.status} · ${item.statusText}`} />
        <Chip label="Sender" value={item.senderType} />
        <Chip label="Empfänger" value={item.sendToAll ? "ALLE" : item.empfaengerBenutzerIds.join(", ")} />
        <Chip label="Zeit" value={formatDateTime(item.timeStampUtc)} />
      </div>
      {item.titel ? <div className="text-[12.5px] font-semibold text-fg">{item.titel}</div> : null}
      {item.text ? <div className="text-[12px] whitespace-pre-wrap text-fg/90">{item.text}</div> : null}

      <div>
        <div className="mb-1 text-[10.5px] tracking-wide text-muted uppercase">App-Filter</div>
        {Object.keys(item.filterConfig).length === 0 ? (
          <div className="text-[11px] text-muted">keine Konfiguration</div>
        ) : (
          <div className="flex flex-wrap gap-1.5">
            {Object.entries(item.filterConfig).map(([app, types]) => (
              <Chip key={app} label={app} value={types.length === 0 ? "–" : types.join(", ")} />
            ))}
          </div>
        )}
      </div>

      <div>
        <div className="mb-1 text-[10.5px] tracking-wide text-muted uppercase">
          Tokens ({item.tokens.length}, {item.tokens.filter((token) => token.erlaubt).length} erlaubt)
        </div>
        {item.tokens.length === 0 ? (
          <div className="text-[11px] text-muted">Keine Tokens geladen — Sends ohne registrierten Dev-Token sind normal.</div>
        ) : (
          <table className="w-full table-fixed text-left text-[10.5px]">
            <tbody>
              {item.tokens.map((token, index) => (
                <tr key={`${token.token}-${index}`} className="border-t border-line/40">
                  <td className="w-[22px] py-1">
                    {token.erlaubt ? <span className="text-ok">✓</span> : <span className="text-err">✗</span>}
                  </td>
                  <td className="w-[30%] truncate py-1 font-mono text-fg/80">{token.token}</td>
                  <td className="w-[16%] truncate py-1 text-muted">{token.source}</td>
                  <td className="py-1 text-muted">{token.grund}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
    </div>
  );
}

/**
 * Ein Signale-Tab (ADR 0021): Liste links, Detail rechts, clientseitige Filter, Polling alle 3 s.
 * Die API liefert höchstens 100 Einträge je Liste; die Workbench hält keinen eigenen Verlauf.
 */
export function SignalsPanel({ kind }: { kind: Kind }) {
  const health = useHealth();
  const webSockets = useWebSocketSignals();
  const push = usePushSignals();
  const query = kind === "websockets" ? webSockets : push;

  const [mandantFilter, setMandantFilter] = useState("");
  const [userFilter, setUserFilter] = useState("");
  const [typeFilter, setTypeFilter] = useState("");
  const [textFilter, setTextFilter] = useState("");
  const [selectedId, setSelectedId] = useState<string | null>(null);
  // Facette je Haupt-Tab; die Wahl überlebt einen Wechsel zwischen WebSockets und Push (ADR 0038).
  const [facet, setFacet] = useState<Record<Kind, SignalFacet>>({
    websockets: defaultFacet,
    push: defaultFacet,
  });
  const activeFacet = facet[kind];

  function chooseFacet(next: SignalFacet) {
    setFacet((prev) => ({ ...prev, [kind]: next }));
    // Eine Zeile aus der vorherigen Facette wäre im Detail irreführend.
    setSelectedId(null);
  }

  const rows = useMemo<SignalRow[]>(() => {
    if (kind === "websockets") {
      const data = webSockets.data;
      if (!data) return [];

      return [
        ...data.notifications.map((item) => ({
          id: `n:${item.id}`,
          facet: "notifications" as SignalFacet,
          time: item.timeStampUtc,
          title: item.notificationType || "(ohne Typ)",
          type: item.notificationType,
          typeText: typeFilterText([item.notificationType]),
          mandantId: item.mandantId,
          userId: item.userId,
          search: [item.notificationType, item.userId, item.userName, item.featureId, item.content, item.mandantId]
            .filter(Boolean)
            .join(" ")
            .toLowerCase(),
          detail: <WsNotificationDetail item={item} />,
        })),
        ...data.roomNotifications.map((item) => ({
          id: `r:${item.id}`,
          facet: "rooms" as SignalFacet,
          time: item.timeStampUtc,
          title: `${item.roomName} · ${item.on}`,
          type: item.on,
          typeText: typeFilterText([item.on]),
          mandantId: item.mandantId,
          userId: item.userId,
          search: [item.roomName, item.on, item.roomId, item.roomOn, item.userId, item.mandantId, JSON.stringify(item.payload ?? {})]
            .join(" ")
            .toLowerCase(),
          detail: <RoomDetail item={item} />,
        })),
      ];
    }

    const data = push.data;
    if (!data) return [];

    return [
      ...data.notifications.map((item) => ({
        id: `n:${item.id}`,
        facet: "notifications" as SignalFacet,
        time: item.timeStampUtc,
        title: item.titel || item.notificationType || "(ohne Titel)",
        type: item.notificationType,
        typeText: typeFilterText([item.notificationType]),
        mandantId: item.mandantId,
        userId: item.userId,
        search: [item.titel, item.text, item.notificationType, item.userId, item.featureId, item.mandantId, JSON.stringify(item.data ?? {})]
          .filter(Boolean)
          .join(" ")
          .toLowerCase(),
        detail: <PushNotificationDetail item={item} />,
      })),
      ...data.sends.map((item) => ({
        id: `s:${item.id}`,
        facet: "sends" as SignalFacet,
        time: item.timeStampUtc,
        title: item.titel || item.notificationType || "(ohne Titel)",
        type: item.notificationType,
        typeText: typeFilterText([item.notificationType, item.status, item.statusText, item.senderType]),
        mandantId: item.mandantId,
        userId: item.empfaengerBenutzerIds.join(", "),
        search: [
          item.titel,
          item.text,
          item.notificationType,
          item.status,
          item.statusText,
          item.senderType,
          item.mandantId,
          item.empfaengerBenutzerIds.join(" "),
        ]
          .filter(Boolean)
          .join(" ")
          .toLowerCase(),
        detail: <PushSendDetail item={item} />,
      })),
    ];
  }, [kind, webSockets.data, push.data]);

  const facetRows = useMemo(() => filterRowsByFacet(rows, activeFacet), [rows, activeFacet]);

  const filtered = useMemo(() => {
    const contains = (value: string, needle: string) =>
      needle.trim() === "" || value.toLowerCase().includes(needle.trim().toLowerCase());

    return facetRows.filter(
      (row) =>
        contains(row.mandantId, mandantFilter) &&
        contains(row.userId, userFilter) &&
        contains(row.typeText, typeFilter) &&
        contains(row.search, textFilter)
    );
  }, [facetRows, mandantFilter, userFilter, typeFilter, textFilter]);

  const selected = filtered.find((row) => row.id === selectedId) ?? facetRows.find((row) => row.id === selectedId) ?? null;
  const meta = labels[kind];
  const maxEntries = kind === "websockets" ? webSockets.data?.maxEntries : push.data?.maxEntries;
  const htmlLink = health.data?.links?.[meta.link];

  return (
    <div className="flex h-full min-h-0 flex-col lg:flex-row">
      <aside className="flex max-h-[45vh] w-full shrink-0 flex-col border-b border-line bg-panel lg:max-h-none lg:w-[440px] lg:border-r lg:border-b-0">
        <div className="flex flex-col gap-2 border-b border-line p-3">
          <div className="flex flex-wrap items-center gap-2 text-[11px] text-muted">
            <span className="text-[12px] font-semibold text-fg">{meta.title}</span>
            <span>
              {filtered.length} von {facetRows.length}
              {maxEntries ? ` · max. ${maxEntries}` : ""}
            </span>
            <button type="button" className="btn ml-auto" onClick={() => void query.refetch()} disabled={query.isFetching}>
              ↻
            </button>
            {htmlLink ? (
              <a className="btn" href={htmlLink} target="_blank" rel="noreferrer" title={htmlLink}>
                API-HTML ↗
              </a>
            ) : null}
          </div>

          <div className="flex flex-wrap gap-1">
            {facetsFor(kind).map((entry) => {
              const count = rows.filter((row) => row.facet === entry.key).length;
              return (
                <button
                  key={entry.key}
                  type="button"
                  onClick={() => chooseFacet(entry.key)}
                  className={`chip ${activeFacet === entry.key ? "border-accent text-fg" : "hover:text-fg"}`}
                >
                  {entry.label}
                  <span className="text-muted/60">{count}</span>
                </button>
              );
            })}
          </div>

          <div className="grid grid-cols-2 gap-2">
            <input className="input" placeholder="Mandant" value={mandantFilter} onChange={(event) => setMandantFilter(event.target.value)} />
            <input className="input" placeholder="User" value={userFilter} onChange={(event) => setUserFilter(event.target.value)} />
            <input
              className="input"
              placeholder={activeFacet === "rooms" ? "on" : activeFacet === "sends" ? "Typ, Status, Sender" : "Typ"}
              value={typeFilter}
              onChange={(event) => setTypeFilter(event.target.value)}
            />
            <input className="input" placeholder="Freitext" value={textFilter} onChange={(event) => setTextFilter(event.target.value)} />
          </div>

          <div className="text-[10.5px] text-muted">API-Neustart leert die Sammlung — es gibt keinen Reset-Endpunkt (ADR 0004).</div>
        </div>

        <div className="min-h-0 flex-1 overflow-auto">
          {query.isLoading ? (
            <div className="p-3">
              <Spinner label={`${meta.title} lädt …`} />
            </div>
          ) : query.error ? (
            <div className="p-3">
              <ErrorBox
                title={`${meta.title} nicht lesbar`}
                detail={`${query.error.message}\n\nLäuft die API mit DOTNET_ENVIRONMENT=Development und ${meta.startSwitch}?`}
              />
            </div>
          ) : facetRows.length === 0 ? (
            <Empty>
              Keine Signale. Auslöser im Explorer: <code className="mx-1">{meta.trigger}</code> — die API muss mit{" "}
              <code className="mx-1">{meta.startSwitch}</code> laufen, ein API-Neustart leert die Sammlung.
            </Empty>
          ) : filtered.length === 0 ? (
            <Empty>Kein Eintrag passt zu den Filtern.</Empty>
          ) : (
            filtered.map((row) => (
              <button
                key={row.id}
                type="button"
                onClick={() => setSelectedId(row.id)}
                className={`block w-full border-b border-line/60 px-3 py-2 text-left ${
                  selectedId === row.id ? "bg-panel2" : "hover:bg-panel2/60"
                }`}
              >
                <div className="truncate text-[12px] text-fg">{row.title}</div>
                <div className="flex flex-wrap items-center gap-2 text-[10.5px] text-muted">
                  <span className="font-mono">{row.mandantId || "–"}</span>
                  {row.userId ? <span className="truncate">· {row.userId}</span> : null}
                  <span className="ml-auto shrink-0" title={formatDateTime(row.time)}>
                    {formatDateTime(row.time).slice(-8)}
                  </span>
                </div>
              </button>
            ))
          )}
        </div>
      </aside>

      <section className="min-w-0 flex-1 overflow-auto bg-bg">
        {!selected ? (
          <Empty>Signal auswählen.</Empty>
        ) : (
          <div className="flex flex-col gap-3 p-4">
            <header className="flex flex-wrap items-center gap-2">
              <span className="text-[13px] font-semibold text-fg">{selected.title}</span>
              <span className="chip font-mono text-[10px]">{selected.type || "–"}</span>
              <span className="ml-auto text-[10.5px] text-muted">{formatDateTime(selected.time)}</span>
            </header>
            {selected.detail}
          </div>
        )}
      </section>
    </div>
  );
}
