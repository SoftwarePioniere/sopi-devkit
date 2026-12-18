import { useState } from "react";
import { api } from "../lib/api";
import { formatBytes, formatDateTime } from "../lib/format";
import { useMail, useMails } from "../lib/hooks";
import { Empty, Spinner } from "./atoms";

export function MailPanel() {
  const [to, setTo] = useState("");
  const [selectedId, setSelectedId] = useState<string | null>(null);

  const mails = useMails(to || undefined);
  const mail = useMail(selectedId ?? undefined);

  const items = mails.data?.messages ?? [];

  async function clear() {
    await api.clearMails();
    setSelectedId(null);
    await mails.refetch();
  }

  return (
    <div className="flex h-full min-h-0 flex-col lg:flex-row">
      <aside className="flex max-h-[45vh] w-full shrink-0 flex-col border-b border-line bg-panel lg:max-h-none lg:w-[400px] lg:border-r lg:border-b-0">
        <div className="flex flex-col gap-2 border-b border-line p-3">
          <div className="flex gap-2">
            <input
              className="input"
              placeholder="Empfänger filtern, z. B. t.techner@"
              value={to}
              onChange={(event) => setTo(event.target.value)}
            />
            <button type="button" className="btn" onClick={clear} disabled={items.length === 0}>
              leeren
            </button>
          </div>
          <div className="flex items-center gap-2 text-[11px] text-muted">
            <span>{items.length} Mails</span>
            {mails.data?.uiUrl ? (
              <a className="btn ml-auto" href={mails.data.uiUrl} target="_blank" rel="noreferrer">
                Mailpit-UI ↗
              </a>
            ) : null}
          </div>
        </div>

        <div className="min-h-0 flex-1 overflow-auto">
          {mails.isLoading ? (
            <div className="p-3">
              <Spinner label="Mailpit lädt …" />
            </div>
          ) : mails.error ? (
            <div className="p-3 text-[12px] text-err">{mails.error.message}</div>
          ) : items.length === 0 ? (
            <Empty>
              Keine Mails. Einladungen und Kommunikation landen in Mailpit (:8025) — sobald ein Szenario Mail auslöst.
            </Empty>
          ) : (
            items.map((message) => (
              <button
                key={message.ID}
                type="button"
                onClick={() => setSelectedId(message.ID)}
                className={`block w-full border-b border-line/60 px-3 py-2 text-left ${
                  selectedId === message.ID ? "bg-panel2" : "hover:bg-panel2/60"
                }`}
              >
                <div className="truncate text-[12px]">{message.Subject || "(ohne Betreff)"}</div>
                <div className="truncate text-[11px] text-muted">
                  {message.To?.map((recipient) => recipient.Address).join(", ")}
                </div>
                <div className="flex gap-2 text-[10.5px] text-muted/70">
                  <span>{formatDateTime(message.Created)}</span>
                  <span>{formatBytes(message.Size)}</span>
                  {message.Attachments ? <span>{message.Attachments} Anhänge</span> : null}
                </div>
              </button>
            ))
          )}
        </div>
      </aside>

      <section className="min-w-0 flex-1 bg-bg">
        {!selectedId ? (
          <Empty>Mail auswählen.</Empty>
        ) : mail.isLoading ? (
          <div className="p-3">
            <Spinner label="Mail lädt …" />
          </div>
        ) : mail.error ? (
          <div className="p-3 text-[12px] text-err">{mail.error.message}</div>
        ) : (
          <MailDetail data={mail.data as Record<string, unknown>} />
        )}
      </section>
    </div>
  );
}

function MailDetail({ data }: { data: Record<string, unknown> }) {
  const [mode, setMode] = useState<"html" | "text">("html");
  const subject = String(data.Subject ?? "");
  const html = typeof data.HTML === "string" ? data.HTML : "";
  const text = typeof data.Text === "string" ? data.Text : "";

  return (
    <div className="flex h-full min-h-0 flex-col">
      <div className="border-b border-line px-4 py-2">
        <div className="text-[13px] font-semibold">{subject || "(ohne Betreff)"}</div>
        <div className="mt-1 flex flex-wrap gap-2 text-[11px] text-muted">
          <span className="chip">
            von {String((data.From as { Address?: string } | undefined)?.Address ?? "–")}
          </span>
          <span className="chip">
            an{" "}
            {((data.To as { Address?: string }[] | undefined) ?? [])
              .map((recipient) => recipient.Address)
              .join(", ") || "–"}
          </span>
          <span className="chip">{formatDateTime(String(data.Date ?? ""))}</span>
          <div className="ml-auto flex gap-1">
            <button type="button" className={`btn ${mode === "html" ? "border-accent" : ""}`} onClick={() => setMode("html")}>
              HTML
            </button>
            <button type="button" className={`btn ${mode === "text" ? "border-accent" : ""}`} onClick={() => setMode("text")}>
              Text
            </button>
          </div>
        </div>
      </div>

      <div className="min-h-0 flex-1 overflow-auto">
        {mode === "html" && html ? (
          <iframe
            title={subject}
            sandbox=""
            className="h-full w-full border-0 bg-white"
            srcDoc={html}
          />
        ) : (
          <pre className="p-4 font-mono text-[11.5px] whitespace-pre-wrap">{text || "(kein Text-Body)"}</pre>
        )}
      </div>
    </div>
  );
}
