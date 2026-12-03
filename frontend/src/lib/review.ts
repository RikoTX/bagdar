import { ApiError } from "@/lib/api";
import type { AnalysisStatus, AnalysisTool } from "@/lib/analysis";

/** Типы ответа /review-queue (экран «Очередь проверки», 5.1 и 5.2). Заменятся типами из OpenAPI (ARCH-07) */

export type ReviewQueueAnalysis = { id: string; tool: AnalysisTool; version: number; status: AnalysisStatus; createdAt: string };

export type ActionType = "sendMessage" | "crisisStatement";
export type ActionStatus = "proposed" | "approved" | "rejected" | "executed" | "failed";

/** Действие агента на подтверждение: draftText — что предложил ИИ, finalText — что утвердил человек */
export type ActionRequest = {
  id: string;
  type: ActionType;
  status: ActionStatus;
  conversationId: string | null;
  draftText: string;
  finalText: string | null;
  reason: string | null;
  createdAt: string;
};

export type ReviewQueue = { analyses: ReviewQueueAnalysis[]; actions: ActionRequest[] };

export const actionTypeLabel: Record<ActionType, string> = {
  sendMessage: "Ответ клиенту",
  crisisStatement: "Кризисное заявление",
};

const errorMessages: Record<string, string> = {
  outside_24h_window: "Прошло больше 24 часов с последнего сообщения клиента: канал разрешает писать только шаблоном",
  channel_not_configured: "Канал не настроен на сервере: нет ключей доступа",
  channel_not_connected: "Канал бизнеса отключён. Владелец может подключить его заново в Настройках",
  forbidden_role: "Для этого действия не хватает прав",
  invalid_status: "Действие уже утверждено или отклонено. Обновите страницу",
  not_found: "Не найдено — возможно, запись удалили. Обновите страницу",
};

/** Ошибка API словами (раздел 12). Тексты проверок кризисного заявления и сбоя канала приходят готовыми с сервера */
export function reviewErrorText(e: unknown, fallback: string): string[] {
  if (e instanceof ApiError) {
    if (e.code === "validation_failed") return Object.values(e.errors).flat();
    if (e.code && errorMessages[e.code]) return [errorMessages[e.code]];
    if (["placeholder_unfilled", "statement_mixed", "channel_send_failed", "channel_taken"].includes(e.code ?? "")) return [e.message];
  }
  return [fallback];
}
