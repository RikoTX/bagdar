"use client";

import { HubConnectionBuilder, HubConnectionState, LogLevel } from "@microsoft/signalr";
import { useEffect, useRef, useState } from "react";
import { API_URL, ApiError } from "@/lib/api";

/** Типы ответов /conversations, /leads, /channels. Заменятся типами из OpenAPI (ARCH-07). */

export type Channel = "whatsApp" | "instagram" | "telegram";
export type MessageAuthor = "customer" | "ai" | "human";
export type DeliveryStatus = "received" | "sent" | "delivered" | "read" | "failed";
export type LeadStage = "new" | "inDialog" | "handedOff" | "ordered" | "paid" | "repeatSale" | "refused";
export type LeadTemperature = "hot" | "warm" | "cold";

export type Customer = { id: string; name: string | null; phone: string | null };

export type Conversation = {
  id: string;
  channel: Channel;
  customer: Customer;
  lastMessage: { text: string; author: MessageAuthor; sentAt: string } | null;
  unread: number;
  awaitingReply: boolean;
  agentPaused: boolean;
  assignedUserId: string | null;
  assignedUserName: string | null;
  lead: { id: string; stage: LeadStage; temperature: LeadTemperature | null } | null;
  windowExpiresAt: string | null;
  lastMessageAt: string;
  /** Агент передал диалог человеку (FR-401) */
  needsHuman: boolean;
  handoffReason: string | null;
  /** Есть неутверждённый черновик агента (5.2) */
  hasDraft: boolean;
};

/** Черновик ответа агента на подтверждение (5.2) */
export type AgentDraft = {
  id: string;
  conversationId: string | null;
  draftText: string;
  reason: string | null;
  createdAt: string;
};

/** stage — этап самостоятельности (5.2); agentEnabled — есть ли на сервере ключ модели; off — владелец выключил агента */
export type Autonomy = { stage: 1 | 2 | 3; agentEnabled: boolean; off: boolean };

/** Режим агента для переключателя: выключен или один из трёх этапов */
export type AgentMode = "off" | Autonomy["stage"];

export function agentMode(a: Autonomy): AgentMode {
  return a.off ? "off" : a.stage;
}

export const autonomyStages: { stage: 1 | 2 | 3; title: string; description: string }[] = [
  { stage: 1, title: "Помощник", description: "Агент готовит каждый ответ, человек проверяет и отправляет. С этого этапа начинают" },
  { stage: 2, title: "Полуавтомат", description: "Про цены, наличие и график агент отвечает сам, остальное — через подтверждение" },
  { stage: 3, title: "Автомат", description: "Агент отвечает сам, человек выборочно проверяет. Возвраты, жалобы и споры — всегда человек" },
];

export type Message = {
  id: string;
  author: MessageAuthor;
  authorName: string | null;
  text: string;
  deliveryStatus: DeliveryStatus;
  deliveryError: string | null;
  sentAt: string;
};

export type Lead = {
  id: string;
  customer: Customer;
  conversationId: string;
  channel: Channel;
  promoCode: string | null;
  /** Публикация — источник лида (FR-302) */
  postId: string | null;
  postTopic: string | null;
  /** Источник выбрал человек, сервер его больше не меняет */
  sourceSetManually: boolean;
  need: string | null;
  temperature: LeadTemperature | null;
  temperatureReason: string | null;
  stage: LeadStage;
  amount: number;
  sellerUserId: string | null;
  sellerName: string | null;
  nextStep: string | null;
  refusalReason: string | null;
  createdAt: string;
  updatedAt: string;
  /** Согласие клиента на сообщения (FR-306): null — ответа нет */
  messagingConsent: boolean | null;
  messagingConsentAt: string | null;
};

/** Публикация, которую можно выбрать источником лида; telegramLink — ссылка на бота для текста публикации */
export type LeadSourceOption = { postId: string; codeWord: string; topic: string; publishOn: string; telegramLink: string | null };

/** «ОСЕНЬ — Пуховики к зиме» или «неизвестен» */
export function leadSourceLabel(lead: Pick<Lead, "promoCode" | "postTopic">) {
  if (!lead.promoCode) return "неизвестен";
  return lead.postTopic ? `${lead.promoCode} — ${lead.postTopic}` : lead.promoCode;
}

/** Ситуация в диалоге для подсказки продавцу (FR-405) */
export type SalesSituation = "priceAsked" | "tooExpensive" | "thinkingItOver" | "silent" | "readyToBuy";

/** Почему агент передал диалог человеку (FR-401) */
export type HandoffKind = "hotLead" | "missingData" | "askedHuman" | "refund" | "health" | "dispute" | "complaint" | "agentFailed" | "other";

/** Поле в скобках: value = null — значения нет в базе, продавец дописывает сам (FR-406) */
export type HintField = { name: string; value: string | null };

export type HintPhrase = { template: string; text: string; fields: HintField[] };

export type SituationHint = { situation: SalesSituation; title: string; advice: string; phrases: HintPhrase[] };

/** Сводка для продавца (FR-402) */
export type HandoffSummary = {
  customer: Customer;
  channel: Channel;
  need: string | null;
  leadTemperature: LeadTemperature | null;
  leadTemperatureReason: string | null;
  leadStage: LeadStage | null;
  agentAnswers: string[];
  handedOff: boolean;
  handoffKind: HandoffKind | null;
  handoffReason: string | null;
  handedOffAt: string | null;
  nextStep: string | null;
};

/** Действующая инструкция: пункт N — items[N-1] */
export type PlaybookItems = { version: number; items: string[] };

export type ConversationHints = {
  summary: HandoffSummary;
  current: SituationHint | null;
  all: SituationHint[];
  /** Инструкция продаж; null — владелец ещё не утвердил */
  salesPlaybook: PlaybookItems | null;
};

export const handoffKindLabel: Record<HandoffKind, string> = {
  hotLead: "Горячий лид",
  missingData: "Нет ответа в базе",
  askedHuman: "Клиент просит менеджера",
  refund: "Возврат",
  health: "Здоровье",
  dispute: "Спор",
  complaint: "Жалоба",
  agentFailed: "Агент не смог ответить",
  other: "Нужен человек",
};

export type ChannelAccount = {
  id: string;
  channel: Channel;
  externalId: string;
  displayName: string | null;
  verifiedName: string | null;
  createdAt: string;
};

/** Как сервер получает сообщения Telegram: вебхуком (есть публичный адрес) или опросом */
export type TelegramMode = "webhook" | "polling";

export type Channels = { whatsAppConfigured: boolean; webhookPath: string; telegramMode: TelegramMode; accounts: ChannelAccount[] };

export const channelLabel: Record<Channel, string> = { whatsApp: "WhatsApp", instagram: "Instagram", telegram: "Telegram" };

/** У WhatsApp есть 24-часовое окно ответа (FR-206), у Telegram — нет */
export function hasReplyWindow(channel: Channel) {
  return channel === "whatsApp";
}

export const stages: { key: LeadStage; label: string }[] = [
  { key: "new", label: "Новый лид" },
  { key: "inDialog", label: "В диалоге" },
  { key: "handedOff", label: "Передан продавцу" },
  { key: "ordered", label: "Заказ или запись" },
  { key: "paid", label: "Оплачено" },
  { key: "repeatSale", label: "Повторная продажа" },
  { key: "refused", label: "Отказ" },
];

export const stageLabel = Object.fromEntries(stages.map((s) => [s.key, s.label])) as Record<LeadStage, string>;

export const temperatureLabel: Record<LeadTemperature, string> = { hot: "Горячий", warm: "Тёплый", cold: "Холодный" };

export const deliveryLabel: Record<DeliveryStatus, string> = {
  received: "получено",
  sent: "отправлено",
  delivered: "доставлено",
  read: "прочитано",
  failed: "не доставлено",
};

/** Имя клиента для списка: имя из мессенджера, иначе телефон */
export function customerTitle(c: Customer) {
  return c.name ?? c.phone ?? "Без имени и номера";
}

const money = new Intl.NumberFormat("ru-RU");

export function tenge(value: number) {
  return `${money.format(value)} ₸`;
}

/** Время сообщения: сегодня — часы, иначе дата */
export function messageTime(value: string) {
  const date = new Date(value);
  const today = new Date();
  return date.toDateString() === today.toDateString()
    ? date.toLocaleTimeString("ru-RU", { hour: "2-digit", minute: "2-digit" })
    : date.toLocaleDateString("ru-RU", { day: "2-digit", month: "2-digit" });
}

/** Остаток 24-часового окна WhatsApp (FR-206): «5 ч 12 мин» или null, если окно закрыто */
export function windowLeft(expiresAt: string | null, now: number) {
  if (!expiresAt) return null;
  const ms = new Date(expiresAt).getTime() - now;
  if (ms <= 0) return null;
  const minutes = Math.floor(ms / 60000);
  return `${Math.floor(minutes / 60)} ч ${minutes % 60} мин`;
}

const errorMessages: Record<string, string> = {
  outside_24h_window: "Прошло больше 24 часов с последнего сообщения клиента. WhatsApp разрешает писать только шаблоном — шаблоны появятся позже",
  channel_not_configured: "Канал не настроен на сервере: нет ключей доступа",
  channel_not_connected: "Канал бизнеса отключён. Владелец может подключить его заново в Настройках",
  forbidden_role: "Для этого действия не хватает прав",
  invalid_status: "Черновик уже утверждён или отклонён. Обновите страницу",
  not_found: "Не найдено — возможно, запись удалили. Обновите страницу",
};

/** Ошибка API понятным текстом (раздел 12: коды ошибок показываются словами) */
export function inboxErrorText(e: unknown, fallback: string): string[] {
  if (e instanceof ApiError) {
    if (e.code === "validation_failed") return Object.values(e.errors).flat();
    if (e.code && errorMessages[e.code]) return [errorMessages[e.code]];
    if (e.code === "channel_send_failed" || e.code === "channel_taken") return [e.message];
  }
  return [fallback];
}

export type LiveStatus = "connecting" | "live" | "offline";

type InboxEvent = "message.created" | "conversation.updated" | "lead.updated" | "conversation.handed_off" | "incident.updated";

type InboxEventPayload = { conversationId?: string; leadId?: string; incidentId?: string };

/**
 * Подписка на события /hubs/inbox (SignalR): новые сообщения, изменения диалогов и лидов.
 * События несут только id — данные экран перечитывает через API.
 */
export function useInboxEvents(onEvent: (event: InboxEvent, payload: InboxEventPayload) => void): LiveStatus {
  const handler = useRef(onEvent);
  const [status, setStatus] = useState<LiveStatus>("connecting");

  useEffect(() => {
    handler.current = onEvent;
  });

  useEffect(() => {
    const connection = new HubConnectionBuilder()
      .withUrl(`${API_URL}/hubs/inbox`, { withCredentials: true })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.None)
      .build();

    for (const event of ["message.created", "conversation.updated", "lead.updated", "conversation.handed_off", "incident.updated"] as const) {
      connection.on(event, (payload: InboxEventPayload) => handler.current(event, payload));
    }

    connection.onreconnecting(() => setStatus("connecting"));
    connection.onreconnected(() => setStatus("live"));
    connection.onclose(() => setStatus("offline"));

    let cancelled = false;
    connection
      .start()
      .then(() => {
        if (!cancelled) setStatus("live");
      })
      .catch(() => {
        if (!cancelled) setStatus("offline");
      });

    return () => {
      cancelled = true;
      if (connection.state !== HubConnectionState.Disconnected) void connection.stop();
    };
  }, []);

  return status;
}
