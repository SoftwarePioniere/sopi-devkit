/** Kleine Formatierer — keine Bibliothek für vier Funktionen. */

export function formatMs(ms: number): string {
  if (ms < 1) return "<1 ms";
  if (ms < 1000) return `${Math.round(ms)} ms`;
  return `${(ms / 1000).toFixed(2)} s`;
}

export function formatBytes(bytes: number | undefined | null): string {
  if (!bytes && bytes !== 0) return "–";
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

export function formatTime(iso: string | undefined | null): string {
  if (!iso) return "–";
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return iso;
  return date.toLocaleTimeString("de-DE", { hour12: false });
}

export function formatDateTime(iso: string | undefined | null): string {
  if (!iso) return "–";
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return iso;
  return date.toLocaleString("de-DE", { hour12: false });
}

export function relativeTime(iso: string | undefined | null): string {
  if (!iso) return "–";
  const then = new Date(iso).getTime();
  if (Number.isNaN(then)) return iso;

  const seconds = Math.round((Date.now() - then) / 1000);

  if (seconds < 5) return "gerade";
  if (seconds < 60) return `vor ${seconds}s`;
  if (seconds < 3600) return `vor ${Math.round(seconds / 60)}min`;
  if (seconds < 86400) return `vor ${Math.round(seconds / 3600)}h`;
  return `vor ${Math.round(seconds / 86400)}d`;
}

export function statusTone(status: number | undefined): "ok" | "warn" | "err" | "muted" {
  if (!status) return "err";
  if (status >= 200 && status < 300) return "ok";
  if (status >= 300 && status < 400) return "warn";
  if (status === 401 || status === 403 || status === 404) return "warn";
  return "err";
}

export function shortUrl(url: string): string {
  try {
    const parsed = new URL(url);
    return parsed.pathname + parsed.search;
  } catch {
    return url;
  }
}

export function toCurl(call: {
  method: string;
  url: string;
  requestHeaders: Record<string, string>;
  requestBody?: string | null;
}): string {
  const parts = [`curl -sS -X ${call.method} '${call.url}'`];

  for (const [name, value] of Object.entries(call.requestHeaders)) {
    if (name.toLowerCase() === "accept") continue;
    parts.push(`  -H '${name}: ${value}'`);
  }

  if (call.requestBody) {
    parts.push(`  --data '${call.requestBody.replaceAll("'", "'\\''")}'`);
  }

  return parts.join(" \\\n");
}

/** Simpler struktureller Diff zweier JSON-Werte → Liste geänderter Pfade. */
export type DiffEntry = {
  path: string;
  kind: "added" | "removed" | "changed";
  left?: unknown;
  right?: unknown;
};

export function diffJson(left: unknown, right: unknown, path = "$"): DiffEntry[] {
  if (left === right) return [];

  const isObject = (v: unknown) => v !== null && typeof v === "object" && !Array.isArray(v);

  if (isObject(left) && isObject(right)) {
    const l = left as Record<string, unknown>;
    const r = right as Record<string, unknown>;
    const keys = new Set([...Object.keys(l), ...Object.keys(r)]);
    const entries: DiffEntry[] = [];

    for (const key of keys) {
      const childPath = `${path}.${key}`;
      if (!(key in l)) entries.push({ path: childPath, kind: "added", right: r[key] });
      else if (!(key in r)) entries.push({ path: childPath, kind: "removed", left: l[key] });
      else entries.push(...diffJson(l[key], r[key], childPath));
    }

    return entries;
  }

  if (Array.isArray(left) && Array.isArray(right)) {
    if (left.length !== right.length) {
      return [{ path, kind: "changed", left: `${left.length} Einträge`, right: `${right.length} Einträge` }];
    }

    const entries: DiffEntry[] = [];
    for (let index = 0; index < left.length; index += 1) {
      entries.push(...diffJson(left[index], right[index], `${path}[${index}]`));
    }
    return entries;
  }

  return [{ path, kind: "changed", left, right }];
}
