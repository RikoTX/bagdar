import { ApiError } from "@/lib/api";

/** Типы ответов /incidents. Заменятся типами из OpenAPI (ARCH-07). */

export type IncidentLevel = "green" | "yellow" | "red" | "watch";
export type FaultType = "rumor" | "victim" | "accidentFirst" | "accidentRepeat" | "ourFault" | "unknown";
export type IncidentStatus = "proposed" | "open" | "closed" | "dismissed";
export type StepStatus = "pending" | "inProgress" | "done";
export type StatementTemplate = "underReview" | "faultConfirmed" | "refuted";
export type ActionStatus = "proposed" | "approved" | "rejected" | "executed" | "failed";

export type IncidentListItem = {
  id: string;
  title: string;
  status: IncidentStatus;
  level: IncidentLevel | null;
  suggestedLevel: IncidentLevel | null;
  faultType: FaultType | null;
  responsibleUserId: string | null;
  responsibleName: string | null;
  proposedByAgent: boolean;
  dataBreach: boolean;
  stepsDone: number;
  nextDueAt: string | null;
  nextDueStep: number | null;
  createdAt: string;
  openedAt: string | null;
  closedAt: string | null;
};

export type IncidentStep = {
  number: number;
  title: string;
  dueText: string;
  agentRole: string;
  dueAt: string | null;
  responsibleUserId: string | null;
  responsibleName: string | null;
  status: StepStatus;
  notes: string | null;
  completedAt: string | null;
  completedByName: string | null;
};

export type Statement = {
  id: string;
  template: StatementTemplate;
  status: ActionStatus;
  draftText: string;
  finalText: string | null;
  unfilledFields: string[];
  decidedByName: string | null;
  decidedAt: string | null;
  createdAt: string;
};

export type Incident = {
  id: string;
  title: string;
  status: IncidentStatus;
  suggestedLevel: IncidentLevel | null;
  suggestedLevelReason: string | null;
  level: IncidentLevel | null;
  levelApprovedByName: string | null;
  levelApprovedAt: string | null;
  faultType: FaultType | null;
  what: string | null;
  whenText: string | null;
  where: string | null;
  whoAffected: string | null;
  evidence: string | null;
  actionsTaken: string | null;
  remedy: string | null;
  measures: string | null;
  contact: string | null;
  nextUpdateAt: string | null;
  responsibleUserId: string | null;
  responsibleName: string | null;
  dataBreach: boolean;
  authorityNotifyDueAt: string | null;
  authorityNotifiedAt: string | null;
  conversationId: string | null;
  proposedByAgent: boolean;
  createdAt: string;
  openedAt: string | null;
  closedAt: string | null;
  steps: IncidentStep[];
  statements: Statement[];
};

export type CrisisGuide = {
  levels: { level: IncidentLevel; title: string; example: string; action: string; dueText: string }[];
  strategies: { faultType: FaultType; title: string; strategy: string; recommendedTemplate: StatementTemplate }[];
  templates: { template: StatementTemplate; title: string; text: string }[];
};

/** Тело PATCH /incidents/{id}: карточка целиком, status и level — только если меняются */
export type IncidentUpdate = {
  title: string;
  faultType: FaultType | null;
  what: string | null;
  whenText: string | null;
  where: string | null;
  whoAffected: string | null;
  evidence: string | null;
  actionsTaken: string | null;
  remedy: string | null;
  measures: string | null;
  contact: string | null;
  nextUpdateAt: string | null;
  responsibleUserId: string | null;
  dataBreach: boolean;
  authorityNotified: boolean;
  status: IncidentStatus | null;
  level: IncidentLevel | null;
};

export function toUpdate(i: Incident): IncidentUpdate {
  return {
    title: i.title,
    faultType: i.faultType,
    what: i.what,
    whenText: i.whenText,
    where: i.where,
    whoAffected: i.whoAffected,
    evidence: i.evidence,
    actionsTaken: i.actionsTaken,
    remedy: i.remedy,
    measures: i.measures,
    contact: i.contact,
    nextUpdateAt: i.nextUpdateAt,
    responsibleUserId: i.responsibleUserId,
    dataBreach: i.dataBreach,
    authorityNotified: i.authorityNotifiedAt !== null,
    status: null,
    level: null,
  };
}

export const statusLabel: Record<IncidentStatus, string> = {
  proposed: "Предложен агентом",
  open: "В работе",
  closed: "Закрыт",
  dismissed: "Отклонён",
};

export const stepStatusLabel: Record<StepStatus, string> = {
  pending: "Не начат",
  inProgress: "Делается",
  done: "Готово",
};

export const statementStatusLabel: Record<ActionStatus, string> = {
  proposed: "Ждёт владельца",
  approved: "Утверждено",
  rejected: "Отклонено",
  executed: "Опубликовано",
  failed: "Сбой",
};

/** Цвет точки уровня. Наблюдение — нейтральный: публично не отвечаем */
export const levelDot: Record<IncidentLevel, string> = {
  green: "bg-level-green",
  yellow: "bg-level-yellow",
  red: "bg-level-red",
  watch: "bg-slate",
};

/** Остаток до срока: «25 мин», «3 ч 10 мин», «2 дн 4 ч» или «просрочено на …» */
export function timeLeft(dueAt: string, now: number): { text: string; overdue: boolean } {
  const ms = new Date(dueAt).getTime() - now;
  const minutes = Math.floor(Math.abs(ms) / 60000);
  const days = Math.floor(minutes / 1440);
  const hours = Math.floor((minutes % 1440) / 60);
  const mins = minutes % 60;
  const span = days > 0 ? `${days} дн ${hours} ч` : hours > 0 ? `${hours} ч ${mins} мин` : `${mins} мин`;
  return ms >= 0 ? { text: `осталось ${span}`, overdue: false } : { text: `просрочено на ${span}`, overdue: true };
}

export function dateTime(value: string) {
  return new Date(value).toLocaleString("ru-RU", { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });
}

/** ISO → значение поля datetime-local в часовом поясе браузера */
export function toLocalInput(value: string | null) {
  if (!value) return "";
  const d = new Date(value);
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

export function fromLocalInput(value: string) {
  return value ? new Date(value).toISOString() : null;
}

/** Поля в квадратных скобках — как на сервере */
export const placeholderPattern = /(\[[^[\]]+\])/;

const errorMessages: Record<string, string> = {
  forbidden_role: "Утверждает только владелец",
  invalid_status: "Статус уже изменился. Обновите страницу",
  not_found: "Не найдено — возможно, запись удалили. Обновите страницу",
};

/** Ошибка API словами. placeholder_unfilled, statement_mixed и statement_forbidden приходят с готовым текстом сервера */
export function crisisErrorText(e: unknown, fallback: string): string[] {
  if (e instanceof ApiError) {
    if (e.code === "validation_failed") return Object.values(e.errors).flat();
    if (e.code === "placeholder_unfilled" || e.code === "statement_mixed" || e.code === "statement_forbidden") return [e.message];
    if (e.code && errorMessages[e.code]) return [errorMessages[e.code]];
  }
  return [fallback];
}

/** Помощь агента по инциденту: GET /incidents/{id}/assist */
export type AssistCheck = { text: string; done: boolean | null };
export type StepAssist = { number: number; checks: AssistCheck[]; text: string | null };
export type ReputationCounters = { complaints: number; unhappyCustomers: number; medianReplyMinutes: number | null };
export type IncidentAssist = {
  suggestion: { level: IncidentLevel; faultType: FaultType; reason: string };
  steps: StepAssist[];
  affected: { conversationId: string; customerName: string; complaint: string | null; at: string; text: string }[];
  reputation: { from: string; to: string; during: ReputationCounters; before: ReputationCounters; repeatIncidents: number } | null;
  /** Действующая кризисная инструкция: шаг N ссылается на пункт N */
  playbook: { version: number; items: string[] } | null;
};
