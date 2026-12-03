import { ApiError } from "@/lib/api";

/** Типы ответов /playbooks и /business/limits. Заменятся типами из OpenAPI (ARCH-07). */

export type PlaybookType = "sales" | "crisis";
export type PlaybookStatus = "proposed" | "active" | "archived";

export type Playbook = {
  id: string;
  type: PlaybookType;
  version: number;
  items: string[];
  note: string | null;
  status: PlaybookStatus;
  proposedByName: string | null;
  activatedByName: string | null;
  activatedAt: string | null;
  createdAt: string;
};

export type PlaybookList = { type: PlaybookType; versions: Playbook[]; template: string[] };

export type Limits = {
  aiRequestsLimitMonthly: number | null;
  paidMessagesLimitMonthly: number | null;
  minSales: number | null;
  stopCycles: number | null;
  scaleCycles: number | null;
  monthStart: string;
  aiRequestsThisMonth: number;
  paidMessagesThisMonth: number;
  limitReached: boolean;
};

export const playbookTypeLabel: Record<PlaybookType, string> = {
  sales: "Продажи",
  crisis: "Кризис",
};

export const playbookStatusLabel: Record<PlaybookStatus, string> = {
  proposed: "Предложена",
  active: "Действует",
  archived: "В архиве",
};

/** Текст редактора → пункты: каждая непустая строка — пункт, номер в начале строки убирается */
export function linesToItems(text: string): string[] {
  return text
    .split("\n")
    .map((l) => l.replace(/^\s*\d+[.)]\s*/, "").trim())
    .filter((l) => l.length > 0);
}

export function itemsToLines(items: string[]): string {
  return items.map((item, i) => `${i + 1}. ${item}`).join("\n");
}

const errorMessages: Record<string, string> = {
  forbidden_role: "Утверждает только владелец",
  invalid_status: "Эта версия уже действует. Обновите страницу",
  not_found: "Не найдено. Обновите страницу",
};

export function settingsErrorText(e: unknown, fallback: string): string[] {
  if (e instanceof ApiError) {
    if (e.code === "validation_failed") return Object.values(e.errors).flat();
    if (e.status === 403) return ["Не хватает прав: это делает владелец"];
    if (e.code && errorMessages[e.code]) return [errorMessages[e.code]];
  }
  return [fallback];
}
