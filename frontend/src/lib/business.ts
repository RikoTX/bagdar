import { ApiError } from "@/lib/api";

/** Типы ответов /business, /faq, /promotions. Заменятся типами из OpenAPI (ARCH-07). */

export type DayKey = "mon" | "tue" | "wed" | "thu" | "fri" | "sat" | "sun";

export type ScheduleDay = { day: DayKey; closed: boolean; opens: string | null; closes: string | null };

export type Tone = "formal" | "informal";

export type Language = "ru" | "kk";

export type BusinessProfile = {
  id: string;
  name: string;
  niche: string | null;
  city: string | null;
  whatsAppNumber: string | null;
  instagram: string | null;
  telegram: string | null;
  schedule: ScheduleDay[] | null;
  delivery: string | null;
  payment: string | null;
  tone: Tone | null;
  languages: Language[];
  /** Когда менялось каждое поле профиля (FR-106) */
  fieldUpdatedAt: Partial<Record<ProfileField, string>>;
  updatedAt: string;
};

export type ProfileField =
  | "name"
  | "niche"
  | "city"
  | "whatsAppNumber"
  | "instagram"
  | "telegram"
  | "schedule"
  | "delivery"
  | "payment"
  | "tone"
  | "languages";

export type FaqItem = { id: string; question: string; answer: string; language: Language; updatedAt: string };

export type PromotionStatus = "active" | "scheduled" | "ended";

export type Promotion = {
  id: string;
  title: string;
  terms: string;
  startsOn: string | null;
  endsOn: string | null;
  status: PromotionStatus;
  updatedAt: string;
};

export const days: { key: DayKey; label: string }[] = [
  { key: "mon", label: "Понедельник" },
  { key: "tue", label: "Вторник" },
  { key: "wed", label: "Среда" },
  { key: "thu", label: "Четверг" },
  { key: "fri", label: "Пятница" },
  { key: "sat", label: "Суббота" },
  { key: "sun", label: "Воскресенье" },
];

export const languageLabel: Record<Language, string> = { ru: "Русский", kk: "Казахский" };

export const toneLabel: Record<Tone, string> = { formal: "На «вы»", informal: "На «ты»" };

export const promotionStatusLabel: Record<PromotionStatus, string> = {
  active: "Идёт",
  scheduled: "Запланирована",
  ended: "Закончилась",
};

/** Дата изменения для подписи под полем: «изменено 02.12.2026 в 16:40» */
export function changedAt(value: string | undefined) {
  if (!value) return "ещё не заполнено";
  const date = new Date(value);
  return `изменено ${date.toLocaleDateString("ru-RU")} в ${date.toLocaleTimeString("ru-RU", { hour: "2-digit", minute: "2-digit" })}`;
}

/** Дата акции из ISO (2026-12-31) для показа: 31.12.2026 */
export function formatDay(value: string) {
  const [y, m, d] = value.split("-");
  return `${d}.${m}.${y}`;
}

const errorMessages: Record<string, string> = {
  forbidden_role: "Менять профиль, FAQ и акции может только владелец",
  not_found: "Запись не найдена — возможно, её уже удалили. Обновите страницу",
};

/** Текст ошибки API для пользователя: ошибки полей при validation_failed, иначе понятная фраза. */
export function businessErrorText(e: unknown, fallback: string): string[] {
  if (e instanceof ApiError) {
    if (e.code === "validation_failed") return Object.values(e.errors).flat();
    if (e.code && errorMessages[e.code]) return [errorMessages[e.code]];
  }
  return [fallback];
}
