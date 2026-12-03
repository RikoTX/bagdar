/** Типы и подписи для журнала действий, расходов и счётчика ИИ (SCR-15, NFR-11, NFR-12). */

export type AuditActorType = "user" | "agent" | "system";

export type AuditEntry = {
  id: string;
  at: string;
  actorType: AuditActorType;
  actorUserId: string | null;
  actorName: string | null;
  action: string;
  objectType: string;
  objectId: string | null;
  aiProposal: string | null;
  before: string | null;
  after: string | null;
};

export type AuditPage = { items: AuditEntry[]; page: number; pageSize: number; total: number };

export type ExpenseKind = "shooting" | "ads" | "blogger" | "messages" | "ai" | "video";

export type Expense = {
  id: string;
  kind: ExpenseKind;
  amount: number;
  spentOn: string;
  postId: string | null;
  postCodeWord: string | null;
  postTopic: string | null;
  campaign: string | null;
  note: string | null;
  enteredBy: string | null;
  createdAt: string;
};

export type ExpensePostOption = { id: string; codeWord: string; topic: string; publishOn: string };

export type Usage = {
  from: string;
  to: string;
  aiRequests: number;
  aiRejected: number;
  inputTokens: number;
  outputTokens: number;
  messagesSent: number;
  messagesFailed: number;
};

export const expenseKindLabels: Record<ExpenseKind, string> = {
  shooting: "Съёмка",
  ads: "Реклама",
  blogger: "Блогер",
  messages: "Сообщения",
  ai: "ИИ",
  video: "Видео",
};

export const actorLabels: Record<AuditActorType, string> = {
  user: "Человек",
  agent: "Агент",
  system: "Система",
};

/** Разделы журнала для фильтра: тип объекта записи. */
export const objectTypeLabels: Record<string, string> = {
  conversation: "Диалоги",
  lead: "Лиды",
  analysis_result: "Анализы",
  dataset: "Загрузки данных",
  expense: "Расходы",
  post: "Публикации",
  weekly_report: "Отчёты",
  business: "Профиль бизнеса",
  playbook: "Инструкция",
  product: "Товары",
  channel_account: "Каналы",
  member: "Команда",
  incident: "Кризисный центр",
  partner: "Партнёры",
};

const actionLabels: Record<string, string> = {
  "action.approved": "Подтвердил черновик агента",
  "action.proposed": "Агент предложил действие",
  "action.rejected": "Отклонил черновик агента",
  "agent.reply_proposed": "Агент подготовил ответ",
  "analysis.created": "Запустил анализ",
  "analysis.submitted_for_review": "Отправил анализ на проверку",
  "analysis.approved": "Подтвердил анализ",
  "analysis.changes_requested": "Вернул анализ на доработку",
  "analysis.exported": "Скачал результат анализа",
  "business.profile_updated": "Изменил профиль бизнеса",
  "business.autonomy_changed": "Сменил режим агента",
  "channel.connected": "Подключил канал",
  "channel.disconnected": "Отключил канал",
  "consent.given": "Клиент дал согласие",
  "consent.refused": "Клиент отказал в согласии",
  "competitor.created": "Добавил конкурента",
  "competitor.updated": "Изменил конкурента",
  "competitor.deleted": "Удалил конкурента",
  "conversation.agent_paused": "Поставил агента на паузу",
  "conversation.agent_resumed": "Снял агента с паузы",
  "conversation.assigned": "Назначил ответственного",
  "conversation.handed_off": "Агент передал диалог человеку",
  "conversation.updated": "Изменил диалог",
  "dataset.uploaded": "Загрузил файл данных",
  "dataset.deleted": "Удалил файл данных",
  "expense.created": "Внёс расход",
  "playbook.proposed": "Предложил версию инструкции",
  "playbook.activated": "Утвердил версию инструкции",
  "limits.changed": "Изменил лимиты и правила",
  "limit.reached": "Лимит расходов исчерпан — диалоги переданы людям",
  "expense.deleted": "Удалил расход",
  "faq.created": "Добавил вопрос-ответ",
  "faq.updated": "Изменил вопрос-ответ",
  "faq.deleted": "Удалил вопрос-ответ",
  "incident.opened": "Открыл инцидент",
  "incident.proposed": "ИИ предложил уровень инцидента",
  "incident.level_approved": "Утвердил уровень инцидента",
  "incident.step_updated": "Отметил шаг инцидента",
  "incident.updated": "Изменил инцидент",
  "invitation.accepted": "Принял приглашение",
  "invitation.revoked": "Отозвал приглашение",
  "lead.sale_marked": "Отметил оплату",
  "lead.updated": "Изменил лид",
  "lead.source_detected": "Найден источник лида",
  "lead.source_set": "Указал источник лида",
  "member.created": "Создал пользователя",
  "member.invited": "Пригласил пользователя",
  "member.removed": "Удалил пользователя",
  "member.role_changed": "Сменил роль",
  "message.created": "Сообщение",
  "message.sent": "Отправил сообщение",
  "partner.created": "Добавил партнёра",
  "partner.updated": "Изменил партнёра",
  "partner.deleted": "Удалил партнёра",
  "partner.proposal_drafted": "ИИ подготовил предложение партнёру",
  "partner.proposal_updated": "Изменил предложение партнёру",
  "post.decision_made": "Принял решение по публикации",
  "report.weekly_built": "Собрал недельный отчёт",
  "products.imported": "Загрузил каталог",
  "promotion.created": "Добавил акцию",
  "promotion.updated": "Изменил акцию",
  "promotion.deleted": "Удалил акцию",
};

export function actionLabel(action: string) {
  return actionLabels[action] ?? action;
}

/** Кто сделал: имя человека или «Агент» / «Система». */
export function actorName(entry: AuditEntry) {
  if (entry.actorType !== "user") return actorLabels[entry.actorType];
  return entry.actorName ?? "Удалённый пользователь";
}

/** JSON из журнала в читаемый вид; не JSON — как есть. */
export function prettyJson(value: string | null) {
  if (!value) return null;
  try {
    return JSON.stringify(JSON.parse(value), null, 2);
  } catch {
    return value;
  }
}

/** Дата и время записи журнала: 03.12.2026, 14:05. */
export function formatDateTime(value: string) {
  return new Intl.DateTimeFormat("ru-RU", { dateStyle: "short", timeStyle: "short" }).format(new Date(value));
}

/** Сегодня по локальному времени браузера в формате API (yyyy-MM-dd). */
export function todayIso() {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

/** Первый день текущего месяца в формате API. */
export function monthStartIso() {
  return `${todayIso().slice(0, 8)}01`;
}
