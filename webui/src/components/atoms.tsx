import { useState, type ReactNode } from "react";
import { statusTone } from "../lib/format";

const methodTones: Record<string, string> = {
  GET: "text-emerald-300 border-emerald-700/60 bg-emerald-500/10",
  POST: "text-sky-300 border-sky-700/60 bg-sky-500/10",
  PUT: "text-amber-300 border-amber-700/60 bg-amber-500/10",
  PATCH: "text-violet-300 border-violet-700/60 bg-violet-500/10",
  DELETE: "text-rose-300 border-rose-700/60 bg-rose-500/10",
};

export function MethodBadge({ method }: { method: string }) {
  const tone = methodTones[method.toUpperCase()] ?? "text-muted border-line2 bg-panel2";
  return (
    <span className={`inline-block w-[52px] shrink-0 rounded border px-1 py-[1px] text-center font-mono text-[10px] font-bold ${tone}`}>
      {method.toUpperCase()}
    </span>
  );
}

export function StatusPill({ status }: { status: number }) {
  const tone = statusTone(status);
  const color =
    tone === "ok"
      ? "text-ok border-ok/40 bg-ok/10"
      : tone === "warn"
        ? "text-warn border-warn/40 bg-warn/10"
        : "text-err border-err/40 bg-err/10";

  return <span className={`rounded border px-1.5 py-[1px] font-mono text-[11px] font-semibold ${color}`}>{status || "ERR"}</span>;
}

/** Herkunftsmarke der History: nur Diagnose-Calls des Devkits tragen sie (ADR 0047 Punkt 4). */
export function SystemBadge() {
  return (
    <span className="chip shrink-0 border-accent/40 text-accent" title="Vom Devkit ausgelöster Diagnose-Call">
      System
    </span>
  );
}

export function Dot({ tone }: { tone: "ok" | "warn" | "err" | "muted" }) {
  const color = tone === "ok" ? "bg-ok" : tone === "warn" ? "bg-warn" : tone === "err" ? "bg-err" : "bg-muted";
  return <span className={`inline-block size-2 rounded-full ${color}`} />;
}

export function CopyButton({
  value,
  label = "Kopieren",
  className = "",
}: {
  value: string | (() => string | Promise<string>);
  label?: string;
  className?: string;
}) {
  const [state, setState] = useState<"idle" | "done" | "error">("idle");

  async function copy() {
    try {
      const text = typeof value === "function" ? await value() : value;
      await navigator.clipboard.writeText(text);
      setState("done");
    } catch {
      setState("error");
    } finally {
      window.setTimeout(() => setState("idle"), 1500);
    }
  }

  return (
    <button type="button" className={`btn ${className}`} onClick={copy} title={label}>
      {state === "done" ? "✓ kopiert" : state === "error" ? "✗ Fehler" : label}
    </button>
  );
}

export function Field({
  label,
  hint,
  children,
  wide = false,
}: {
  label: ReactNode;
  hint?: ReactNode;
  children: ReactNode;
  wide?: boolean;
}) {
  return (
    <label className={`flex flex-col gap-1 ${wide ? "" : ""}`}>
      <span className="text-[11px] font-medium tracking-wide text-muted uppercase">{label}</span>
      {children}
      {hint ? <span className="text-[11px] text-muted">{hint}</span> : null}
    </label>
  );
}

export function Empty({ children }: { children: ReactNode }) {
  return <div className="flex h-full items-center justify-center p-8 text-center text-[12px] text-muted">{children}</div>;
}

export function Spinner({ label }: { label?: string }) {
  return (
    <span className="inline-flex items-center gap-2 text-[12px] text-muted">
      <span className="size-3 animate-spin rounded-full border-2 border-line2 border-t-accent" />
      {label}
    </span>
  );
}

export function ErrorBox({ title, detail }: { title: string; detail?: string | null }) {
  return (
    <div className="rounded-md border border-err/40 bg-err/10 p-3 text-[12px]">
      <div className="font-semibold text-err">{title}</div>
      {detail ? <div className="mt-1 whitespace-pre-wrap font-mono text-[11px] text-fg/80">{detail}</div> : null}
    </div>
  );
}
