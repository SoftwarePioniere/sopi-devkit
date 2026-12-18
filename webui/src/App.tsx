import { Suspense, lazy, useEffect, useState } from "react";
import type { Operation } from "./lib/api";
import { useCalls, useMails, useOperations, usePushSignals, useWebSocketSignals } from "./lib/hooks";
import { CommandPalette } from "./components/CommandPalette";
import { Explorer, type OpenRequest } from "./components/Explorer";
import { HistoryPanel } from "./components/HistoryPanel";
import { MailPanel } from "./components/MailPanel";
import { ScenariosPanel } from "./components/ScenariosPanel";
import { SignalsPanel } from "./components/SignalsPanel";
import { TopBar } from "./components/TopBar";

// Scalar ist groß (Vue + Doku-Renderer) und wird nur für die Doku-Ansicht gebraucht.
const DocsPanel = lazy(() => import("./components/DocsPanel").then((module) => ({ default: module.DocsPanel })));

type Tab = "explorer" | "scenarios" | "history" | "docs" | "mails" | "websockets" | "push";

export default function App() {
  const [tab, setTab] = useState<Tab>("explorer");
  const [request, setRequest] = useState<OpenRequest | null>(null);
  const [palette, setPalette] = useState(false);

  const operations = useOperations();
  const calls = useCalls(1000);
  const mails = useMails(undefined);
  const webSockets = useWebSocketSignals();
  const push = usePushSignals();

  useEffect(() => {
    function onKey(event: KeyboardEvent) {
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "k") {
        event.preventDefault();
        setPalette((value) => !value);
      }
    }

    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  // Jeder Aufruf ist ein neuer Wunsch (stamp), damit auch ein zuvor geschlossener Tab wieder aufgeht.
  function open(operation: Operation) {
    setRequest({ operation, stamp: Date.now() });
    setTab("explorer");
  }

  const tabs: { key: Tab; label: string; count?: number }[] = [
    { key: "explorer", label: "Explorer", count: operations.data?.count },
    { key: "scenarios", label: "Szenarien" },
    { key: "history", label: "History", count: calls.data?.length },
    { key: "docs", label: "Doku" },
    { key: "mails", label: "Mails", count: mails.data?.messages.length },
    {
      key: "websockets",
      label: "WebSockets",
      count: webSockets.data ? webSockets.data.notifications.length + webSockets.data.roomNotifications.length : undefined,
    },
    {
      key: "push",
      label: "Push",
      count: push.data ? push.data.notifications.length + push.data.sends.length : undefined,
    },
  ];

  return (
    <div className="flex h-full flex-col">
      <TopBar />

      <nav className="flex items-center gap-1 border-b border-line bg-panel px-2">
        {tabs.map((entry) => (
          <button
            key={entry.key}
            type="button"
            onClick={() => setTab(entry.key)}
            className={`-mb-px border-b-2 px-3 py-2 text-[12px] ${
              tab === entry.key
                ? "border-accent text-fg"
                : "border-transparent text-muted hover:text-fg"
            }`}
          >
            {entry.label}
            {entry.count !== undefined ? (
              <span className="ml-1.5 text-[10.5px] text-muted/70">{entry.count}</span>
            ) : null}
          </button>
        ))}

        <button type="button" className="btn ml-auto my-1" onClick={() => setPalette(true)}>
          Operation suchen <span className="text-[10px] opacity-70">⌘K</span>
        </button>
      </nav>

      <main className="min-h-0 flex-1">
        <div className="h-full" style={{ display: tab === "explorer" ? "block" : "none" }}>
          <Explorer request={request} />
        </div>
        <div className="h-full" style={{ display: tab === "scenarios" ? "block" : "none" }}>
          <ScenariosPanel />
        </div>
        <div className="h-full" style={{ display: tab === "history" ? "block" : "none" }}>
          <HistoryPanel />
        </div>
        <div className="h-full" style={{ display: tab === "docs" ? "block" : "none" }}>
          <Suspense fallback={<div className="p-4 text-[12px] text-muted">Doku lädt …</div>}>
            <DocsPanel onOpenOperation={open} />
          </Suspense>
        </div>
        <div className="h-full" style={{ display: tab === "mails" ? "block" : "none" }}>
          <MailPanel />
        </div>
        <div className="h-full" style={{ display: tab === "websockets" ? "block" : "none" }}>
          <SignalsPanel kind="websockets" />
        </div>
        <div className="h-full" style={{ display: tab === "push" ? "block" : "none" }}>
          <SignalsPanel kind="push" />
        </div>
      </main>

      <CommandPalette open={palette} onClose={() => setPalette(false)} onSelect={open} />
    </div>
  );
}
