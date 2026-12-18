/**
 * Der einzige Weg der SPA zur API: der Devkit-Host unter /api (Plan 6.1).
 * Tokens, Dev-Header und History bleiben im Host — hier kommt nur noch Darstellung.
 */

export type HealthCheckItem = {
  name: string;
  status: "ok" | "warn" | "fail";
  detail?: string | null;
  durationMs: number;
  isOk: boolean;
};

export type HealthReport = {
  checkedAt: string;
  ok: boolean;
  checks: HealthCheckItem[];
  links: Record<string, string>;
  apiUrl: string;
  clientVersion: string;
};

export type DevUser = {
  key: string;
  mail: string;
  name?: string | null;
  systemAdmin: boolean;
};

export type WorkbenchContext = {
  user: string;
  mandant?: string | null;
};

export type UsersResponse = {
  context: WorkbenchContext;
  users: DevUser[];
};

export type TokenResponse = {
  user: string;
  sub: string;
  name?: string | null;
  systemAdmin: boolean;
  expiresAt: string;
  context: WorkbenchContext;
};

export type MandantItem = {
  id: string;
  name?: string | null;
  beschreibung?: string | null;
};

export type MandantenResponse = {
  source?: string | null;
  items: MandantItem[];
};

export type OperationParameter = {
  name: string;
  in: "path" | "query" | "header" | "cookie" | string;
  required: boolean;
  type?: string | null;
  format?: string | null;
  description?: string | null;
  enum: string[];
  example?: string | null;
};

export type Operation = {
  key: string;
  doc: string;
  docShort: string;
  operationId: string;
  method: string;
  path: string;
  summary?: string | null;
  tags: string[];
  requiresAuth: boolean;
  hasBody: boolean;
  parameters: OperationParameter[];
};

export type OperationsResponse = {
  count: number;
  items: Operation[];
};

export type DocInfo = {
  name: string;
  short: string;
  cached: boolean;
  reachable: boolean;
};

/** Herkunft eines Calls (ADR 0047): `manual` meint alle Nicht-System-Calls inklusive Szenario-Läufen. */
export type CallSource = "all" | "manual" | "system";

export type CallResult = {
  id: string;
  timestamp: string;
  doc?: string | null;
  operationId?: string | null;
  method: string;
  url: string;
  requestHeaders: Record<string, string>;
  requestBody?: string | null;
  status: number;
  isSuccess: boolean;
  contentType?: string | null;
  responseBody?: string | null;
  truncated: boolean;
  durationMs: number;
  user: string;
  mandant?: string | null;
  /** Vom Devkit ausgelöster Diagnose-Call (ADR 0047); fehlt in alten Antworten und gilt dann als `false`. */
  system: boolean;
  error?: string | null;
  key: string;
};

export type CallRequest = {
  doc?: string | null;
  operationId?: string | null;
  method?: string | null;
  path?: string | null;
  pathParams?: Record<string, string>;
  query?: Record<string, string>;
  headers?: Record<string, string>;
  body?: unknown;
  rawBody?: string | null;
  contentType?: string | null;
  user?: string | null;
  mandant?: string | null;
};

export type MailpitMessage = {
  ID: string;
  Subject: string;
  From?: { Name?: string; Address?: string };
  To?: { Name?: string; Address?: string }[];
  Created?: string;
  Size?: number;
  Attachments?: number;
  Snippet?: string;
};

export type MailpitList = {
  uiUrl?: string;
  total?: number;
  unread?: number;
  count?: number;
  messages: MailpitMessage[];
};

/** WebSocket-Nachricht der API-Debug-Ansicht (ADR 0021); `content` ist der Roh-Text. */
export type WebSocketSignal = {
  id: string;
  timeStampUtc: string;
  mandantId: string;
  notificationType: string;
  userId: string;
  userName?: string | null;
  featureId?: string | null;
  empfaengerBenutzerIds: string[];
  sendToAll: boolean;
  content?: string | null;
};

export type RoomSignalPayload = {
  mandant_id?: string;
  user_id?: string | null;
  modified_on_utc?: string | null;
  item_id?: string | null;
};

export type RoomSignal = {
  id: string;
  timeStampUtc: string;
  mandantId: string;
  userId: string;
  roomName: string;
  on: string;
  roomId: string;
  roomOn: string;
  payload?: RoomSignalPayload | null;
};

export type WebSocketSignals = {
  notifications: WebSocketSignal[];
  roomNotifications: RoomSignal[];
  maxEntries: number;
};

export type PushSignal = {
  id: string;
  timeStampUtc: string;
  mandantId: string;
  notificationType: string;
  userId: string;
  featureId?: string | null;
  empfaengerBenutzerIds: string[];
  sendToAll: boolean;
  titel?: string | null;
  text?: string | null;
  data?: Record<string, unknown> | null;
};

/** Ein Push-Token mit der Entscheidung des App-Filters; `token` ist bereits maskiert. */
export type PushToken = {
  benutzerId: string;
  token: string;
  source: string;
  appId?: string | null;
  deviceId?: string | null;
  erlaubt: boolean;
  grund: string;
};

export type PushSend = {
  id: string;
  timeStampUtc: string;
  mandantId: string;
  notificationType: string;
  titel?: string | null;
  text?: string | null;
  empfaengerBenutzerIds: string[];
  sendToAll: boolean;
  senderType: string;
  /** Enum-Name (`KeineEmpfaenger` …). */
  status: string;
  /** Deutsche Beschriftung aus der HTML-Ansicht. */
  statusText: string;
  filterConfig: Record<string, string[]>;
  tokens: PushToken[];
};

export type PushSignals = {
  notifications: PushSignal[];
  sends: PushSend[];
  maxEntries: number;
};

export type ScenarioParam = {
  type?: string;
  default?: unknown;
  description?: string | null;
};

export type ScenarioInfo = {
  id: string;
  title: string;
  description?: string | null;
  tags: string[];
  file: string;
  mandantMode: "new" | "existing" | string;
  mandantId?: string | null;
  users: string[];
  stepCount: number;
  params: Record<string, ScenarioParam | string | number>;
  error?: string | null;
};

export type ScenariosResponse = {
  directory: string;
  count: number;
  items: ScenarioInfo[];
};

export type ScenarioPlanItem = {
  kind: "call" | "lookup" | "mail" | "macro";
  name: string;
  doc?: string | null;
  op?: string | null;
  user?: string | null;
  when?: string | null;
  steps?: ScenarioPlanItem[];
};

/** Letzte Mandantenwahl eines Szenarios im Host (ADR 0018); genau eines der Ids ist gesetzt. */
export type ScenarioDefaults = {
  mode: "new" | "existing" | string;
  mandant?: string | null;
  newMandantId?: string | null;
};

export type ScenarioDetail = {
  scenario: ScenarioInfo;
  defaults?: ScenarioDefaults | null;
  yaml?: string | null;
  plan?: ScenarioPlanItem[] | null;
};

export type RunSummary = {
  id: string;
  scenarioId: string;
  title: string;
  status: "running" | "ok" | "failed" | "cancelled" | string;
  startedAt: string;
  finishedAt?: string | null;
  durationMs: number;
  mandant: string;
  mandantMode: string;
  user: string;
  stepCount: number;
  failedCount: number;
};

export type AssertResult = {
  path: string;
  expected?: string | null;
  actual?: string | null;
  passed: boolean;
  message?: string | null;
};

export type VerifyReport = {
  doc: string;
  op: string;
  status: string;
  attempts: number;
  durationMs: number;
  statusCode?: number | null;
  error?: string | null;
  asserts: AssertResult[];
};

export type StepReport = {
  index: number;
  name: string;
  kind: "call" | "lookup" | "mail" | "macro" | string;
  doc?: string | null;
  op?: string | null;
  method?: string | null;
  url?: string | null;
  user?: string | null;
  status: string;
  statusCode?: number | null;
  durationMs: number;
  requestBody?: string | null;
  responseBody?: string | null;
  error?: string | null;
  skipReason?: string | null;
  saved: Record<string, string | null>;
  verifies: VerifyReport[];
  children: StepReport[];
};

export type RunDetail = RunSummary & {
  error?: string | null;
  steps: StepReport[];
  variables: Record<string, unknown>;
};

/** Laufstart mit explizitem Mandantenmodus (ADR 0018): `new` mit `newMandantId`, sonst `existing`. */
export type StartRunRequest = {
  scenario: string;
  params?: Record<string, unknown>;
  mandant?: string | null;
  mandantMode?: "new" | "existing" | null;
  newMandantId?: string | null;
  user?: string | null;
};

export type StartRunResponse = {
  id: string;
  status: string;
  mandant: string;
  mandantMode: string;
};

export class ApiError extends Error {
  status: number;
  title: string;

  constructor(status: number, title: string, detail: string) {
    super(detail);
    this.status = status;
    this.title = title;
  }
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(path, {
    ...init,
    headers: {
      ...(init?.body ? { "content-type": "application/json" } : {}),
      ...(init?.headers ?? {}),
    },
  });

  const text = await response.text();

  if (!response.ok) {
    let title = response.statusText || "Fehler";
    let detail = text;

    try {
      const parsed = JSON.parse(text) as { title?: string; detail?: string };
      title = parsed.title ?? title;
      detail = parsed.detail ?? text;
    } catch {
      // kein JSON — Text unverändert anzeigen
    }

    throw new ApiError(response.status, title, detail || title);
  }

  if (!text) return undefined as T;

  return JSON.parse(text) as T;
}

export const api = {
  health: () => request<HealthReport>("/api/health"),
  users: () => request<UsersResponse>("/api/users"),
  context: () => request<WorkbenchContext>("/api/context"),
  setContext: (context: { user?: string | null; mandant?: string | null }) =>
    request<WorkbenchContext>("/api/context", { method: "PUT", body: JSON.stringify(context) }),
  token: (body: { user?: string | null; mandant?: string | null; refresh?: boolean }) =>
    request<TokenResponse>("/api/token", { method: "POST", body: JSON.stringify(body) }),
  mandanten: (refresh = false) =>
    request<MandantenResponse>(`/api/mandanten${refresh ? "?refresh=true" : ""}`),
  docs: () => request<{ reachable: boolean; items: DocInfo[] }>("/api/openapi/docs"),
  doc: (doc: string, refresh = false) =>
    request<Record<string, unknown>>(`/api/openapi/docs/${encodeURIComponent(doc)}${refresh ? "?refresh=true" : ""}`),
  refreshDocs: () => request<{ refreshed: number }>("/api/openapi/refresh", { method: "POST" }),
  operations: () => request<OperationsResponse>("/api/openapi/operations"),
  call: (body: CallRequest) => request<CallResult>("/api/calls", { method: "POST", body: JSON.stringify(body) }),
  calls: (params?: { doc?: string; user?: string; limit?: number; source?: CallSource }) => {
    const search = new URLSearchParams();
    if (params?.doc) search.set("doc", params.doc);
    if (params?.user) search.set("user", params.user);
    if (params?.limit) search.set("limit", String(params.limit));
    if (params?.source && params.source !== "all") search.set("source", params.source);
    const suffix = search.toString();
    return request<CallResult[]>(`/api/calls${suffix ? `?${suffix}` : ""}`);
  },
  clearCalls: () => request<{ removed: number }>("/api/calls", { method: "DELETE" }),
  callAsHttp: async (id: string) => {
    const response = await fetch(`/api/calls/${id}/http`);
    if (!response.ok) throw new ApiError(response.status, "Export fehlgeschlagen", await response.text());
    return response.text();
  },
  websocketSignals: () => request<WebSocketSignals>("/api/notifications/websockets"),
  pushSignals: () => request<PushSignals>("/api/notifications/push"),
  mails: (to?: string) =>
    request<MailpitList>(`/api/mailpit/messages${to ? `?to=${encodeURIComponent(to)}` : ""}`),
  mail: (id: string) => request<Record<string, unknown>>(`/api/mailpit/messages/${encodeURIComponent(id)}`),
  clearMails: () => request<{ cleared: boolean }>("/api/mailpit/messages", { method: "DELETE" }),
  scenarios: () => request<ScenariosResponse>("/api/scenarios"),
  scenario: (id: string) => request<ScenarioDetail>(`/api/scenarios/${encodeURIComponent(id)}`),
  runs: (limit = 25) => request<{ count: number; items: RunSummary[] }>(`/api/runs?limit=${limit}`),
  run: (id: string) => request<RunDetail>(`/api/runs/${encodeURIComponent(id)}`),
  startRun: (body: StartRunRequest) =>
    request<StartRunResponse>("/api/runs", { method: "POST", body: JSON.stringify(body) }),
  clearRuns: () => request<{ removed: number }>("/api/runs", { method: "DELETE" }),
  runArtifact: async (id: string, name: string) => {
    const response = await fetch(`/api/runs/${encodeURIComponent(id)}/artifacts/${name}`);
    if (!response.ok) throw new ApiError(response.status, "Artefakt fehlt", await response.text());
    return response.text();
  },
};
