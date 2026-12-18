import { ApiError } from "@/lib/api";
import type { Role } from "@/lib/auth";

/** Типы ответов /analyses (раздел 5.1). Заменятся типами из OpenAPI (ARCH-07). */

export type AnalysisTool = "sales" | "market" | "competitors" | "partners" | "segments" | "unitEconomics" | "cpaReport" | "leads";
export type AnalysisStatus = "draft" | "inReview" | "needsFix" | "approved";
export type MetricUnit = "money" | "percent" | "share" | "count";

export type MetricInput = { name: string; value: number | null; source: string };

/** Метрика с объяснением: формула, входы и источники (клик по цифре, HR-5.1.7) */
export type Metric = {
  id: string;
  value: number | null;
  unit: MetricUnit;
  formula: string;
  inputs: MetricInput[];
  warnings: string[];
  emptyLabel: string | null;
  displayValue: number | null;
};

export type AnalysisCell = { text: string | null; number: number | null; metricId: string | null };
export type AnalysisTable = { title: string; columns: string[]; rows: AnalysisCell[][] };
export type AnalysisOutput = { metrics: Metric[]; tables: AnalysisTable[]; assumptions: string[]; warnings: string[] };

export type Insight = { kind: string; text: string; refs: string[] };

/** Ссылка на исходные данные результата: тип, описание для человека, id записи */
export type AnalysisSource = { type: string; description: string; id: string | null };

/** Выводы ИИ, прошедшие серверную проверку чисел и ссылок (7.4). failure — почему выводов нет */
export type AnalysisExplanation = {
  insights: Insight[];
  kindTitles: Record<string, string>;
  refTitles: Record<string, string>;
  failure: string | null;
  model: string | null;
};

export type ReviewChecklist = {
  periodCorrect: boolean;
  totalsMatchSource: boolean;
  noDuplicatesOrGaps: boolean;
  assumptionsRecorded: boolean;
  conclusionsFollowFromNumbers: boolean;
};

export type Approval = {
  userId: string;
  userName: string;
  role: Role;
  approvedAt: string;
  version: number;
  checklist: ReviewChecklist;
  comment: string | null;
};

export type Analysis = {
  id: string;
  seriesId: string;
  version: number;
  tool: AnalysisTool;
  status: AnalysisStatus;
  isDraft: boolean;
  isCurrent: boolean;
  inputHash: string;
  formulaVersion: string;
  parameters: Record<string, unknown>;
  sources: AnalysisSource[];
  output: AnalysisOutput;
  explanation: AnalysisExplanation | null;
  reviewComment: string | null;
  approval: Approval | null;
  createdAt: string;
};

export const toolLabel: Record<AnalysisTool, string> = {
  sales: "Анализ продаж",
  market: "Анализ рынка",
  competitors: "Конкуренты",
  partners: "Партнёры",
  segments: "Аудитория и сегменты",
  unitEconomics: "Рентабельность и оффер",
  cpaReport: "Отчёт CPA",
  leads: "Выгрузка лидов",
};

/**
 * Экран инструмента: там пересчитывают анализ и правят исходные данные.
 * Анализа рынка в интерфейсе нет (решение 03.12.2026): старые результаты открываются без ссылки на инструмент
 */
export const toolHref: Partial<Record<AnalysisTool, string>> = {
  sales: "/tools/sales",
  competitors: "/competitors",
  partners: "/competitors",
  segments: "/tools/segments",
  unitEconomics: "/tools/unit-economics",
  cpaReport: "/reports",
  leads: "/crm",
};

export const statusLabel: Record<AnalysisStatus, string> = {
  draft: "Черновик",
  inReview: "На проверке",
  needsFix: "Нужны исправления",
  approved: "Подтверждено",
};

/** Пять пунктов чек-листа специалиста (5.1): все обязательны */
export const checklistItems: { key: keyof ReviewChecklist; label: string }[] = [
  { key: "periodCorrect", label: "Период данных верный" },
  { key: "totalsMatchSource", label: "Суммы сходятся с источником" },
  { key: "noDuplicatesOrGaps", label: "Нет дублей и пропусков" },
  { key: "assumptionsRecorded", label: "Допущения записаны" },
  { key: "conclusionsFollowFromNumbers", label: "Выводы следуют из цифр" },
];

const money = new Intl.NumberFormat("ru-RU", { maximumFractionDigits: 0 });
const decimal = new Intl.NumberFormat("ru-RU", { maximumFractionDigits: 1 });

/** Значение метрики для показа: деньги до тенге, проценты и доли до 0,1 % (8.1). Нет значения — подпись причины */
export function metricText(metric: Metric): string {
  if (metric.displayValue === null) return metric.emptyLabel ?? "нет данных";
  switch (metric.unit) {
    case "money":
      return `${money.format(metric.displayValue)} ₸`;
    case "percent":
    case "share":
      return `${decimal.format(metric.displayValue)} %`;
    default:
      return decimal.format(metric.displayValue);
  }
}

export function numberText(value: number): string {
  return decimal.format(value);
}

const errorMessages: Record<string, string> = {
  not_approved: "Скачать можно после проверки специалистом",
  approval_stale: "Данные изменились после расчёта. Пересчитайте анализ: новая версия проходит проверку заново",
  checklist_incomplete: "Перед подтверждением отметьте все пять пунктов чек-листа",
  invalid_status: "Статус уже изменился. Обновите страницу",
  forbidden_role: "Для этого действия не хватает прав",
  not_found: "Не найдено — возможно, запись удалили. Обновите страницу",
  limit_reached: "Достигнут предел записей",
};

/** Ошибка API понятным текстом (раздел 12): поля при validation_failed, иначе фраза по коду */
export function analysisErrorText(e: unknown, fallback: string): string[] {
  if (e instanceof ApiError) {
    if (e.code === "validation_failed") return Object.values(e.errors).flat();
    if (e.code === "limit_reached" || e.code === "invalid_status") return [e.message];
    if (e.code && errorMessages[e.code]) return [errorMessages[e.code]];
  }
  return [fallback];
}
