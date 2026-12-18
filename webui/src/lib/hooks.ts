import { useEffect, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, type CallRequest } from "./api";

export const queryKeys = {
  health: ["health"] as const,
  users: ["users"] as const,
  mandanten: (refresh: boolean) => ["mandanten", refresh] as const,
  docs: ["docs"] as const,
  doc: (short: string) => ["doc", short] as const,
  operations: ["operations"] as const,
  calls: ["calls"] as const,
  runs: (limit: number) => ["runs", limit] as const,
  signals: (kind: "websockets" | "push") => ["signals", kind] as const,
  mails: (to: string | undefined) => ["mails", to ?? ""] as const,
  mail: (id: string) => ["mail", id] as const,
};

export function useHealth() {
  return useQuery({
    queryKey: queryKeys.health,
    queryFn: api.health,
    refetchInterval: 20_000,
    retry: 0,
  });
}

export function useUsers() {
  return useQuery({ queryKey: queryKeys.users, queryFn: api.users, retry: 0 });
}

export function useMandanten() {
  return useQuery({ queryKey: queryKeys.mandanten(false), queryFn: () => api.mandanten(), retry: 0 });
}

/**
 * Mandantenliste am Host-Cache vorbei holen (`?refresh=true`) und in den gemeinsamen Query-Cache
 * legen — nach einem Lauf ist ein frisch angelegter Mandant sonst bis zu 60 s unsichtbar.
 */
export function useRefreshMandanten() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: () => api.mandanten(true),
    onSuccess: (data) => {
      queryClient.setQueryData(queryKeys.mandanten(false), data);
    },
  });
}

export function useDocs() {
  return useQuery({ queryKey: queryKeys.docs, queryFn: api.docs, staleTime: 60_000, retry: 0 });
}

export function useToken(user: string | undefined) {
  return useQuery({
    queryKey: ["token", user ?? ""],
    queryFn: () => api.token({ user }),
    enabled: Boolean(user),
    staleTime: 5 * 60_000,
    retry: 0,
  });
}

export function useOperations() {
  return useQuery({ queryKey: queryKeys.operations, queryFn: api.operations, staleTime: 60_000 });
}

export function useDoc(short: string | undefined) {
  return useQuery({
    queryKey: queryKeys.doc(short ?? ""),
    queryFn: () => api.doc(short!),
    enabled: Boolean(short),
    staleTime: 5 * 60_000,
  });
}

export function useCalls(limit = 1000) {
  return useQuery({
    queryKey: queryKeys.calls,
    queryFn: () => api.calls({ limit }),
    refetchInterval: 10_000,
  });
}

/** History leeren: Zielzustand direkt in den Cache, danach invalidieren (ADR 0037 Punkt 1). */
export function useClearCalls() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: api.clearCalls,
    onSuccess: () => {
      queryClient.setQueryData(queryKeys.calls, []);
      void queryClient.invalidateQueries({ queryKey: queryKeys.calls });
    },
  });
}

/** Letzte Läufe: eigener Poll, damit fremde Läufe und Statuswechsel ohne SSE ankommen (ADR 0037). */
export function useRuns(limit = 25) {
  return useQuery({
    queryKey: queryKeys.runs(limit),
    queryFn: () => api.runs(limit),
    refetchInterval: 5_000,
    retry: 0,
  });
}

/** Takt für relative Zeitangaben — 10 s genügen, kein Sekundentakt (ADR 0037 Punkt 4). */
export function useNow(intervalMs = 10_000) {
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), intervalMs);
    return () => window.clearInterval(timer);
  }, [intervalMs]);

  return now;
}

/** WebSocket-Signale: Polling alle 3 s, kein Retry — ein `503` soll sichtbar bleiben (ADR 0021). */
export function useWebSocketSignals() {
  return useQuery({
    queryKey: queryKeys.signals("websockets"),
    queryFn: api.websocketSignals,
    refetchInterval: 3000,
    retry: 0,
  });
}

/** Push-Signale: Polling alle 3 s, kein Retry (ADR 0021). */
export function usePushSignals() {
  return useQuery({
    queryKey: queryKeys.signals("push"),
    queryFn: api.pushSignals,
    refetchInterval: 3000,
    retry: 0,
  });
}

export function useMails(to: string | undefined) {
  return useQuery({
    queryKey: queryKeys.mails(to),
    queryFn: () => api.mails(to),
    refetchInterval: 10_000,
  });
}

export function useMail(id: string | undefined) {
  return useQuery({
    queryKey: queryKeys.mail(id ?? ""),
    queryFn: () => api.mail(id!),
    enabled: Boolean(id),
  });
}

/** Benutzer/Mandant setzen: Kontext im Host umstellen und — bei Benutzerwechsel — Token ziehen. */
export function useSetContext() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (input: { user?: string | null; mandant?: string | null }) => {
      const context = await api.setContext(input);

      // Token sofort besorgen: der nächste Call soll nicht warten, und die Anzeige
      // (Ablauf) gehört zum Kontext.
      const token = await api.token({ user: context.user, mandant: context.mandant });

      return { context, token };
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.users });
      void queryClient.invalidateQueries({ queryKey: queryKeys.health });
    },
  });
}

export function useCall() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (request: CallRequest) => api.call(request),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.calls });
    },
  });
}

export function useRefreshDocs() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: api.refreshDocs,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.docs });
      void queryClient.invalidateQueries({ queryKey: ["doc"] });
      void queryClient.invalidateQueries({ queryKey: queryKeys.operations });
      void queryClient.invalidateQueries({ queryKey: queryKeys.health });
    },
  });
}
