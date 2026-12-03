/** Типы ответов /competitors и /partners (6.7, 6.8). Заменятся типами из OpenAPI (ARCH-07). */

export type Criterion =
  | "followers"
  | "postsPerWeek"
  | "engagementRate"
  | "prices"
  | "offers"
  | "delivery"
  | "payment"
  | "responseMinutes"
  | "complaints"
  | "content";

export type DataSource = "api" | "publicPage" | "twoGis" | "mysteryShopper" | "manual";

export type CompetitorValue = { criterion: Criterion; number: number | null; text: string | null; source: DataSource; checkedOn: string };

export type Competitor = { id: string; name: string; account: string | null; isSelf: boolean; values: CompetitorValue[]; updatedAt: string };

export type PartnerDecision = "propose" | "check" | "skip" | "exclude";
export type ProposalStatus = "none" | "drafted" | "sent" | "accepted" | "declined";

export type Partner = {
  id: string;
  name: string;
  account: string | null;
  niche: string | null;
  city: string | null;
  sharedAudience: number | null;
  sharedAudienceSuggested: number | null;
  sharedAudienceReason: string | null;
  notCompetitor: number;
  sameCity: number;
  engagement: number;
  reputation: number;
  notes: string | null;
  total: number | null;
  decision: PartnerDecision | null;
  proposalStatus: ProposalStatus;
  proposalDraft: string | null;
  proposalText: string | null;
  updatedAt: string;
};

/** Критерии FR-702 в порядке таблицы. numeric — вводится число, иначе текст */
export const criteria: { key: Criterion; label: string; numeric: boolean; unit?: string; placeholder: string }[] = [
  { key: "followers", label: "Подписчики", numeric: true, placeholder: "число" },
  { key: "postsPerWeek", label: "Публикаций в неделю", numeric: true, placeholder: "число" },
  { key: "engagementRate", label: "Вовлечённость", numeric: true, unit: "%", placeholder: "в процентах" },
  { key: "prices", label: "Цены", numeric: false, placeholder: "главные товары и цены" },
  { key: "offers", label: "Офферы", numeric: false, placeholder: "что обещают клиентам" },
  { key: "delivery", label: "Доставка", numeric: false, placeholder: "сроки и стоимость" },
  { key: "payment", label: "Оплата", numeric: false, placeholder: "способы оплаты" },
  { key: "responseMinutes", label: "Время ответа", numeric: true, unit: "мин", placeholder: "в минутах" },
  { key: "complaints", label: "Частые жалобы", numeric: false, placeholder: "на что жалуются в отзывах" },
  { key: "content", label: "Темы и форматы контента", numeric: false, placeholder: "о чём и в каком формате" },
];

export const sourceLabel: Record<DataSource, string> = {
  manual: "ручной ввод",
  publicPage: "публичная страница",
  twoGis: "2ГИС",
  mysteryShopper: "тайный покупатель",
  api: "API",
};

export const decisionLabel: Record<PartnerDecision, string> = {
  propose: "Предложить",
  check: "Проверить",
  skip: "Пропустить",
  exclude: "Исключить: прямой конкурент",
};

export const proposalStatusLabel: Record<ProposalStatus, string> = {
  none: "Предложения нет",
  drafted: "Черновик готов",
  sent: "Отправлено",
  accepted: "Приняли",
  declined: "Отказались",
};

/** Пять критериев оценки партнёра (FR-801), каждый 0–2 */
export const partnerCriteria: { key: "sharedAudience" | "notCompetitor" | "sameCity" | "engagement" | "reputation"; label: string; hint: string }[] = [
  { key: "sharedAudience", label: "Общая аудитория", hint: "оценивает специалист, ИИ только предлагает" },
  { key: "notCompetitor", label: "Не конкурент", hint: "0 — прямой конкурент, исключается" },
  { key: "sameCity", label: "Тот же город", hint: "" },
  { key: "engagement", label: "Вовлечённость", hint: "" },
  { key: "reputation", label: "Репутация", hint: "" },
];

const number = new Intl.NumberFormat("ru-RU", { maximumFractionDigits: 2 });

/** Значение критерия для таблицы: «3 000», «2,5 %», «30 мин» или текст */
export function valueText(value: CompetitorValue): string {
  if (value.number === null) return value.text ?? "";
  const def = criteria.find((c) => c.key === value.criterion);
  return def?.unit ? `${number.format(value.number)} ${def.unit}` : number.format(value.number);
}

/** Сегодня в формате yyyy-mm-dd для поля даты */
export function todayIso(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

export function dayText(iso: string): string {
  const [y, m, d] = iso.split("-");
  return `${d}.${m}.${y}`;
}
