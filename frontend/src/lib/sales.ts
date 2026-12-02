/** Метрика Bagdar.Calc с объяснением: формула, входы с источниками, предупреждения (клик по цифре). */
export type Metric = {
  id: string;
  value: number | null;
  unit: "money" | "percent" | "share" | "count";
  formula: string;
  inputs: { name: string; value: number | null; source: string }[];
  warnings: string[];
  emptyLabel: string | null;
  displayValue: number | null;
};

export type Kpi = { id: string; title: string; current: Metric; previous: Metric; change: Metric };

export type ProductSales = {
  name: string;
  variant: string | null;
  units: number;
  revenue: number;
  previousRevenue: number;
  profit: number | null;
  changePercent: number | null;
};

export type Period = { start: string; end: string; days: number };

export type SalesSummary = {
  hasData: boolean;
  period: Period | null;
  previousPeriod: Period | null;
  dataStart: string | null;
  dataEnd: string | null;
  kpis: Kpi[];
  topProducts: ProductSales[];
  decliningProducts: ProductSales[];
  channels: { channel: string; revenue: number; orders: number; sharePercent: number }[];
  daily: { date: string; revenue: number; orders: number }[];
  formulaVersion: string;
};

export type SalesDataset = {
  id: string;
  fileName: string;
  rowCount: number;
  skippedCount: number;
  periodStart: string | null;
  periodEnd: string | null;
  uploadedAt: string;
};

const numberFormat = new Intl.NumberFormat("ru-RU", { maximumFractionDigits: 1 });

export function formatNumber(value: number) {
  return numberFormat.format(value);
}

export function formatMoney(value: number) {
  return `${numberFormat.format(Math.round(value))} ₸`;
}

/** Значение метрики для показа или подпись, почему посчитать нельзя. */
export function formatMetric(metric: Metric): string {
  if (metric.displayValue === null) return metric.emptyLabel ?? "нет данных";
  switch (metric.unit) {
    case "money":
      return formatMoney(metric.displayValue);
    case "share":
    case "percent":
      return `${formatNumber(metric.displayValue)}%`;
    default:
      return formatNumber(metric.displayValue);
  }
}

/** Дата API (yyyy-MM-dd) как 25.11.2026. */
export function formatDate(value: string) {
  const [y, m, d] = value.split("-");
  return `${d}.${m}.${y}`;
}
