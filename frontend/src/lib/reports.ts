import type { Metric } from "@/lib/sales";

/** Типы GET/POST /api/v1/reports (6.12). */

export type SystemDecisionKind = "notEnoughData" | "stop" | "scale" | "repeatAndCheck" | "fix" | "observe";
export type HumanDecision = "repeat" | "scale" | "fix" | "stop" | "observe";

export type CpaRow = {
  postId: string | null;
  title: string;
  codeWord: string | null;
  spend: number;
  leads: number;
  sales: number;
  revenue: number;
  cpl: Metric;
  cpa: Metric;
  conversion: Metric;
  profitBeforeMarketing: Metric;
  resultAfterMarketing: Metric;
  romi: Metric;
  decision: { ruleCode: string | null; kind: SystemDecisionKind; reason: string; warnings: string[] } | null;
};

export type CpaTableData = { rows: CpaRow[]; total: CpaRow; warnings: string[] };

export type Decision = {
  id: string;
  postId: string;
  decision: HumanDecision;
  comment: string | null;
  decidedByName: string | null;
  createdAt: string;
};

export type CpaReport = { table: CpaTableData; decisions: Decision[] };

export type WeeklyReport = {
  id: string;
  periodStart: string;
  periodEnd: string;
  kind: "preliminary" | "final";
  data: {
    posts: number;
    attention: { views: number | null; reach: number | null; skipRate3s: number | null; averageWatchSeconds: number | null };
    interest: { likes: number | null; comments: number | null; saves: number | null; shares: number | null };
    leads: number;
    sales: number;
    revenue: number;
    money: CpaTableData;
    offers: { offer: string; segment: string; posts: number; leads: number; sales: number; revenue: number }[];
  };
  createdAt: string;
};

export const systemDecisionLabels: Record<SystemDecisionKind, string> = {
  notEnoughData: "Мало данных",
  stop: "Остановить",
  scale: "Масштабировать",
  repeatAndCheck: "Повторить и проверить",
  fix: "Исправить",
  observe: "Наблюдать",
};

export const humanDecisionLabels: Record<HumanDecision, string> = {
  repeat: "Повторить",
  scale: "Масштабировать",
  fix: "Исправить",
  stop: "Остановить",
  observe: "Наблюдать",
};
