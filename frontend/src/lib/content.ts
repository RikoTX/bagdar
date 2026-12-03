import { ApiError } from "@/lib/api";

/** Типы ответов /posts (6.11). Заменятся типами из OpenAPI (ARCH-07). */

export type PostFormat = "reels" | "post" | "stories" | "carousel";
export type PostGoal = "reach" | "leads" | "sales";
export type PostStatus = "idea" | "inReview" | "approved" | "published";

export type PostMetrics = {
  id: string;
  snapshotOn: string;
  views: number | null;
  reach: number | null;
  likes: number | null;
  comments: number | null;
  saves: number | null;
  shares: number | null;
};

export type Post = {
  id: string;
  publishOn: string;
  format: PostFormat;
  segment: string | null;
  offer: string | null;
  goal: PostGoal;
  codeWord: string;
  topic: string;
  productId: string | null;
  productName: string | null;
  repeatOfPostId: string | null;
  aiDraft: string | null;
  finalText: string | null;
  status: PostStatus;
  link: string | null;
  isAiGenerated: boolean;
  approvedByName: string | null;
  approvedAt: string | null;
  publishedAt: string | null;
  spend: number;
  leads: number;
  sales: number;
  latestMetrics: PostMetrics | null;
  updatedAt: string;
};

export type PostBody = {
  publishOn: string;
  format: PostFormat;
  segment: string | null;
  offer: string | null;
  goal: PostGoal;
  codeWord: string;
  topic: string;
  productId: string | null;
  repeatOfPostId: string | null;
  finalText: string | null;
};

export type GeneratePlanResult = { posts: Post[]; failure: string | null };
export type PostAiResult = { post: Post; failure: string | null };

export const formatLabel: Record<PostFormat, string> = {
  reels: "Reels",
  post: "Пост",
  stories: "Stories",
  carousel: "Карусель",
};

export const goalLabel: Record<PostGoal, string> = {
  reach: "Охват",
  leads: "Заявки",
  sales: "Продажи",
};

export const statusLabel: Record<PostStatus, string> = {
  idea: "Идея",
  inReview: "На проверке",
  approved: "Утверждено",
  published: "Опубликовано",
};

export const postFormats = Object.keys(formatLabel) as PostFormat[];
export const postGoals = Object.keys(goalLabel) as PostGoal[];

/** Текст, который уйдёт в публикацию: правка человека, без неё — черновик ИИ (как на сервере) */
export function postText(post: Post): string | null {
  return post.finalText?.trim() ? post.finalText : post.aiDraft?.trim() ? post.aiDraft : null;
}

export function hasCodeWord(text: string, codeWord: string): boolean {
  return text.toLocaleUpperCase("ru-RU").includes(codeWord.toLocaleUpperCase("ru-RU"));
}

/** Дата как yyyy-MM-dd по местному времени */
export function isoDate(date: Date): string {
  const m = String(date.getMonth() + 1).padStart(2, "0");
  const d = String(date.getDate()).padStart(2, "0");
  return `${date.getFullYear()}-${m}-${d}`;
}

export function parseIso(value: string): Date {
  const [y, m, d] = value.split("-").map(Number);
  return new Date(y, m - 1, d);
}

export function addDays(value: string, days: number): string {
  const date = parseIso(value);
  date.setDate(date.getDate() + days);
  return isoDate(date);
}

/** Понедельник недели, в которую входит дата */
export function mondayOf(date: Date): string {
  const shift = (date.getDay() + 6) % 7;
  const monday = new Date(date.getFullYear(), date.getMonth(), date.getDate() - shift);
  return isoDate(monday);
}

const dayFormat = new Intl.DateTimeFormat("ru-RU", { weekday: "short", day: "numeric", month: "long" });
const rangeFormat = new Intl.DateTimeFormat("ru-RU", { day: "numeric", month: "long", year: "numeric" });

export function formatDay(value: string): string {
  return dayFormat.format(parseIso(value));
}

export function formatWeek(weekStart: string): string {
  return `${rangeFormat.format(parseIso(weekStart))} — ${rangeFormat.format(parseIso(addDays(weekStart, 6)))}`;
}

const messages: Record<string, string> = {
  forbidden_role: "Контент-план ведут владелец и маркетолог",
  not_found: "Карточка не найдена — возможно, её удалили. Обновите страницу",
};

/** Ошибка API понятным текстом: поля при validation_failed, свой текст сервера для кодов с объяснением */
export function contentErrorText(e: unknown, fallback: string): string[] {
  if (e instanceof ApiError) {
    if (e.code === "validation_failed" || e.code === "code_word_taken") {
      const fields = Object.values(e.errors).flat();
      return e.code === "code_word_taken" ? [e.message] : fields.length > 0 ? fields : [e.message];
    }
    if (e.code === "invalid_status" || e.code === "not_approved") return [e.message];
    if (e.code && messages[e.code]) return [messages[e.code]];
  }
  return [fallback];
}
