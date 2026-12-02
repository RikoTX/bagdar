"use client";

import { useRouter } from "next/navigation";
import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from "react";
import { ApiError, apiGet, apiPost } from "@/lib/api";
import type { MeResponse } from "@/lib/auth";

export type Session = { kind: "loading" } | { kind: "guest" } | { kind: "error" } | { kind: "user"; me: MeResponse };

type SessionContextValue = { session: Session; logout: () => Promise<void> };

const SessionContext = createContext<SessionContextValue | null>(null);

/**
 * Текущий пользователь из GET /api/v1/me для оболочки CRM. Гостя отправляет на вход.
 * Запрос повторяется при каждом показе оболочки: с cacheComponents Next хранит скрытую страницу
 * вместе с состоянием, и после входа или выхода старое состояние нельзя использовать.
 */
export function SessionProvider({ children }: { children: ReactNode }) {
  const router = useRouter();
  const [session, setSession] = useState<Session>({ kind: "loading" });

  useEffect(() => {
    let active = true;
    apiGet<MeResponse>("/api/v1/me")
      .then((me) => {
        if (!active) return;
        setSession({ kind: "user", me });
        // Временный пароль от владельца нужно сменить до работы в системе
        if (me.mustChangePassword) router.replace("/change-password");
      })
      .catch((e: unknown) => {
        if (!active) return;
        // 401 и 403 — не вошёл; остальное (сервер недоступен) — ошибка, а не выход из аккаунта
        if (e instanceof ApiError && (e.status === 401 || e.status === 403)) {
          setSession({ kind: "guest" });
          router.replace("/login");
        } else {
          setSession({ kind: "error" });
        }
      });
    return () => {
      active = false;
      setSession({ kind: "loading" });
    };
  }, [router]);

  const logout = useCallback(async () => {
    await apiPost("/api/v1/auth/logout");
    setSession({ kind: "guest" });
  }, []);

  return <SessionContext value={{ session, logout }}>{children}</SessionContext>;
}

/**
 * Может ли текущий пользователь менять профиль бизнеса, товары, FAQ и акции (матрица раздела 3: только владелец).
 * Только для интерфейса: права всё равно проверяет сервер.
 */
export function useCanManageBusiness(): boolean {
  const { session } = useSession();
  return session.kind === "user" && session.me.role === "owner";
}

export function useSession(): SessionContextValue {
  const value = useContext(SessionContext);
  if (!value) throw new Error("useSession вызван вне SessionProvider");
  return value;
}
