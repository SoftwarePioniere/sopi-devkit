import { useHealth, useMandanten, useSetContext, useToken, useUsers } from "../lib/hooks";
import { formatDateTime } from "../lib/format";
import { Dot } from "./atoms";

export function TopBar() {
  const users = useUsers();
  const health = useHealth();
  const mandanten = useMandanten();
  const setContext = useSetContext();

  const context = users.data?.context;
  const token = useToken(context?.user);

  const userList = users.data?.users ?? [];
  const mandantList = mandanten.data?.items ?? [];

  const healthTone = health.data ? (health.data.ok ? "ok" : "warn") : health.error ? "err" : "muted";
  const healthTitle = health.data
    ? health.data.checks.map((c) => `${c.name}: ${c.status}${c.detail ? ` — ${c.detail}` : ""}`).join("\n")
    : (health.error?.message ?? "prüfe …");

  const currentUser = userList.find((user) => user.key === context?.user);

  return (
    <header className="flex flex-col gap-2 border-b border-line bg-panel px-3 py-2">
      <div className="flex flex-wrap items-center gap-2">
        <div className="flex items-center gap-2">
          <span className="text-[15px]">🧰</span>
          <span className="text-[13px] font-semibold tracking-tight">Devkit</span>
          <span className="hidden text-[11px] text-muted md:inline">{health.data?.apiUrl ?? "API"}</span>
        </div>

        <span
          className="flex items-center gap-1.5 rounded border border-line2 px-2 py-1 text-[11px]"
          title={healthTitle}
        >
          <Dot tone={healthTone} />
          {health.data ? (health.data.ok ? "Stack ok" : "Stack auffällig") : health.error ? "API weg" : "prüfe …"}
        </span>

        <div className="mx-1 hidden h-5 w-px bg-line sm:block" />

        <label className="flex items-center gap-1.5 text-[11px] text-muted">
          als
          <select
            className="input w-[150px]"
            value={context?.user ?? ""}
            disabled={users.isLoading || setContext.isPending}
            onChange={(event) => setContext.mutate({ user: event.target.value })}
            title="Fake-Auth: Token wird beim Wechsel neu geholt"
          >
            {userList.map((user) => (
              <option key={user.key} value={user.key}>
                {user.key}
                {user.systemAdmin ? " ⚡" : ""}
              </option>
            ))}
          </select>
        </label>

        <label className="flex items-center gap-1.5 text-[11px] text-muted">
          Mandant
          <select
            className="input w-[190px]"
            value={context?.mandant ?? ""}
            disabled={mandanten.isLoading || setContext.isPending}
            onChange={(event) => setContext.mutate({ mandant: event.target.value || null })}
            title={mandanten.data?.source ?? undefined}
          >
            <option value="">— keiner —</option>
            {mandantList.map((mandant) => (
              <option key={mandant.id} value={mandant.id}>
                {mandant.id}
              </option>
            ))}
          </select>
        </label>

        <button
          type="button"
          className="btn"
          onClick={() => void mandanten.refetch()}
          title="Mandanten neu laden"
          disabled={mandanten.isFetching}
        >
          ↻
        </button>

        {currentUser ? (
          <span className="chip" title={`HankoUserId = Mail: ${currentUser.mail}`}>
            {currentUser.mail}
          </span>
        ) : null}

        <span className="chip hidden sm:inline-flex" title="Auth=Fake über /dev/auth/token — kein Hanko, kein Entra">
          Fake-Auth
        </span>
        <span className="chip hidden lg:inline-flex" title="Wird vom Host bei jedem Call gesetzt">
          X-Client-Version: v2
        </span>
        <span className="text-[11px] text-muted" title="Dev-Token läuft ab — der Host erneuert automatisch">
          {token.data ? `Token bis ${formatDateTime(token.data.expiresAt).slice(-8)}` : ""}
        </span>
      </div>

      <div className="flex flex-wrap items-center gap-1.5">
        {health.data
          ? Object.entries(health.data.links).map(([name, url]) => (
              <a key={name} className="btn" href={url} target="_blank" rel="noreferrer" title={url}>
                {name} ↗
              </a>
            ))
          : null}
      </div>
    </header>
  );
}
