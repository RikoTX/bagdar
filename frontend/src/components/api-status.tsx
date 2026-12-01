"use client";

import { useEffect, useState } from "react";
import { apiGet } from "@/lib/api";
import { cn } from "@/lib/cn";

type Health = { status: string; service: string; time: string };
type State = { kind: "loading" } | { kind: "ok"; data: Health } | { kind: "error"; message: string };

const marker: Record<State["kind"], string> = {
  loading: "bg-steel",
  ok: "bg-aqua-relay",
  error: "bg-danger",
};

const label: Record<State["kind"], string> = {
  loading: "Проверяем API",
  ok: "API доступен",
  error: "API недоступен",
};

/** Живой статус бэкенда по GET /api/health. */
export function ApiStatus() {
  const [state, setState] = useState<State>({ kind: "loading" });

  useEffect(() => {
    apiGet<Health>("/api/health")
      .then((data) => setState({ kind: "ok", data }))
      .catch((e: Error) => setState({ kind: "error", message: e.message }));
  }, []);

  return (
    <p className="flex items-center gap-8 text-small text-slate" title={state.kind === "error" ? state.message : undefined}>
      <span className={cn("size-8 rounded-md", marker[state.kind])} aria-hidden />
      {label[state.kind]}
    </p>
  );
}
