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

/** Поля продажи, которые берутся из столбцов файла (FR-502). required — без них загрузка невозможна */
export const salesFields = [
  { field: "date", label: "Дата", required: true },
  { field: "product", label: "Товар", required: true },
  { field: "amount", label: "Сумма", required: false },
  { field: "unitPrice", label: "Цена за штуку", required: false },
  { field: "quantity", label: "Количество", required: false },
  { field: "orderNumber", label: "Номер заказа", required: false },
  { field: "customer", label: "Клиент", required: false },
  { field: "variant", label: "Вариант", required: false },
  { field: "cost", label: "Себестоимость", required: false },
  { field: "channel", label: "Канал", required: false },
  { field: "status", label: "Статус заказа", required: false },
] as const;

export type SalesField = (typeof salesFields)[number]["field"];

export const salesFieldLabel = Object.fromEntries(salesFields.map((f) => [f.field, f.label])) as Record<SalesField, string>;

/** Сопоставление: поле → заголовок столбца как в файле */
export type SalesMapping = Partial<Record<SalesField, string>>;

/** Исправления строк перед загрузкой: номер строки → поле → значение */
export type SalesFixes = Record<number, Partial<Record<SalesField, string>>>;

/** Предпросмотр загрузки (POST /datasets/preview): ничего не сохранено */
export type SalesPreview = {
  fileName: string;
  headers: string[];
  mapping: { field: SalesField; header: string }[];
  missingRequired: string[];
  accepted: number;
  cancelled: number;
  alreadyLoaded: number;
  excluded: number;
  errors: { row: number; message: string; values: Partial<Record<SalesField, string>> }[];
};

/** Сохранённая строка продажи для правки (FR-504) */
export type SaleRow = {
  id: string;
  rowNumber: number;
  soldOn: string;
  orderNumber: string | null;
  customer: string | null;
  productName: string;
  variant: string | null;
  quantity: number;
  amount: number;
  cost: number | null;
  channel: string | null;
};

export type SaleRows = { total: number; rows: SaleRow[] };

/** Форма с файлом и решениями человека для /datasets и /datasets/preview */
export function salesForm(file: File, mapping: SalesMapping | null, fixes: SalesFixes, excluded: number[]): FormData {
  const form = new FormData();
  form.append("file", file);
  if (mapping) form.append("mapping", JSON.stringify(mapping));
  if (Object.keys(fixes).length > 0) form.append("fixes", JSON.stringify(fixes));
  if (excluded.length > 0) form.append("excluded", JSON.stringify(excluded));
  return form;
}
