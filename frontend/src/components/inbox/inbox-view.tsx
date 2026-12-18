"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useCallback, useEffect, useRef, useState, type FormEvent, type KeyboardEvent } from "react";
import { ArrowLeft } from "lucide-react";
import { Button, Card, SelectField, Text, fieldClass } from "@/components/ui";
import { FormErrors } from "@/components/business/form-messages";
import { AgentModeSwitch } from "@/components/inbox/agent-mode";
import { HintsPanel } from "@/components/inbox/hints-panel";
import { apiGet, apiPost } from "@/lib/api";
import { can } from "@/lib/auth";
import { cn } from "@/lib/cn";
import {
  channelLabel,
  customerTitle,
  deliveryLabel,
  hasReplyWindow,
  inboxErrorText,
  messageTime,
  stageLabel,
  temperatureLabel,
  useInboxEvents,
  windowLeft,
  type AgentDraft,
  type Channel,
  type Conversation,
  type LeadTemperature,
  type Message,
} from "@/lib/inbox";
import { useSession } from "@/lib/session";

type Filter = "all" | "awaiting" | "mine";
type Member = { userId: string; name: string };

/** «Входящие» (6.2): список диалогов, лента, ручной ответ, пауза агента, 24-часовое окно WhatsApp. */
export function InboxView() {
  const { session } = useSession();
  const me = session.kind === "user" ? session.me : null;
  const [conversations, setConversations] = useState<Conversation[] | null>(null);
  const [listErrors, setListErrors] = useState<string[]>([]);
  const [filter, setFilter] = useState<Filter>("all");
  const [channel, setChannel] = useState<Channel | "">("");
  const [temperature, setTemperature] = useState<LeadTemperature | "">("");
  const [seller, setSeller] = useState("");
  const [members, setMembers] = useState<Member[]>([]);
  // Список команды для фильтра по продавцу видят предприниматель и менеджер
  const seesTeam = me ? can(me.role, "viewTeam") : false;
  const filtered = filter !== "all" || channel !== "" || temperature !== "" || seller !== "";
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [listVersion, setListVersion] = useState(0);
  const [threadVersion, setThreadVersion] = useState(0);

  const selectedIdRef = useRef<string | null>(null);
  const live = useInboxEvents((_, payload) => {
    setListVersion((v) => v + 1);
    if (payload.conversationId && payload.conversationId === selectedIdRef.current) setThreadVersion((v) => v + 1);
  });

  useEffect(() => {
    selectedIdRef.current = selectedId;
  }, [selectedId]);

  useEffect(() => {
    let active = true;
    const params = new URLSearchParams();
    if (filter === "awaiting") params.set("awaitingReply", "true");
    if (filter === "mine" && me) params.set("assignedUserId", me.userId);
    else if (seller) params.set("assignedUserId", seller);
    if (channel) params.set("channel", channel);
    if (temperature) params.set("temperature", temperature);
    apiGet<Conversation[]>(`/api/v1/conversations?${params.toString()}`)
      .then((data) => {
        if (!active) return;
        setConversations(data);
        setListErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setListErrors(inboxErrorText(e, "Не удалось загрузить диалоги. Проверьте, что сервер запущен"));
      });
    return () => {
      active = false;
    };
  }, [filter, channel, temperature, seller, me, listVersion]);

  // Список продавцов для фильтра видит только владелец (пользователями управляет он)
  useEffect(() => {
    if (!seesTeam) return;
    let active = true;
    apiGet<{ members: Member[] }>("/api/v1/members")
      .then((data) => {
        if (active) setMembers(data.members);
      })
      .catch(() => {
        if (active) setMembers([]);
      });
    return () => {
      active = false;
    };
  }, [seesTeam]);

  const refresh = useCallback(() => {
    setListVersion((v) => v + 1);
    setThreadVersion((v) => v + 1);
  }, []);

  // Диалог из ссылки уведомления (?conversation=…) открывается, как только он есть в списке
  const linked = useSearchParams().get("conversation");
  const [openedLink, setOpenedLink] = useState<string | null>(null);
  if (linked && linked !== openedLink && conversations?.some((c) => c.id === linked)) {
    setOpenedLink(linked);
    setSelectedId(linked);
  }

  const selected = conversations?.find((c) => c.id === selectedId) ?? null;

  return (
    <div className="flex flex-col gap-16">
      <div className="flex flex-wrap items-start justify-between gap-16">
        <AgentModeSwitch />
        <Text variant="small" tone="slate">
          {live === "live" ? "Новые сообщения появляются сами" : live === "connecting" ? "Подключаемся к обновлениям" : "Обновления отключены — обновите страницу"}
        </Text>
      </div>

      <div className="grid gap-16 lg:grid-cols-3 xl:grid-cols-4">
        <section className={cn("flex flex-col gap-8", selectedId && "hidden lg:flex")} aria-label="Диалоги">
          <div className="grid grid-cols-2 gap-8">
            <SelectField label="Показать" value={filter} onChange={(e) => setFilter(e.target.value as Filter)}>
              <option value="all">Все диалоги</option>
              <option value="awaiting">Требуют ответа</option>
              <option value="mine">Назначенные мне</option>
            </SelectField>
            <SelectField label="Канал" value={channel} onChange={(e) => setChannel(e.target.value as Channel | "")}>
              <option value="">Все каналы</option>
              <option value="telegram">{channelLabel.telegram}</option>
              <option value="whatsApp">{channelLabel.whatsApp}</option>
            </SelectField>
            <SelectField
              label="Статус лида"
              value={temperature}
              onChange={(e) => setTemperature(e.target.value as LeadTemperature | "")}
            >
              <option value="">Любой</option>
              <option value="hot">{temperatureLabel.hot}</option>
              <option value="warm">{temperatureLabel.warm}</option>
              <option value="cold">{temperatureLabel.cold}</option>
            </SelectField>
            {seesTeam && (
              <SelectField
                label="Продавец"
                value={filter === "mine" ? "" : seller}
                disabled={filter === "mine"}
                onChange={(e) => setSeller(e.target.value)}
              >
                <option value="">Все</option>
                {members.map((m) => (
                  <option key={m.userId} value={m.userId}>
                    {m.name}
                  </option>
                ))}
              </SelectField>
            )}
          </div>

          <Card variant="paper" padding="none" className="overflow-hidden lg:sticky lg:top-72">
            {conversations === null && listErrors.length === 0 && (
              <Text tone="slate" className="p-16">
                Загружаем диалоги
              </Text>
            )}
            <div className="p-16 empty:hidden">
              <FormErrors messages={listErrors} />
            </div>
            {conversations?.length === 0 && (
              <Text tone="slate" className="p-16">
                {!filtered
                  ? "Диалогов пока нет. Они появятся, когда клиенты напишут боту Telegram или на номер WhatsApp, подключённые в Настройках."
                  : "Таких диалогов нет."}
              </Text>
            )}
            {conversations && conversations.length > 0 && (
              <ul className="flex max-h-screen flex-col divide-y divide-steel overflow-y-auto">
                {conversations.map((c) => (
                  <li key={c.id}>
                    <button
                      type="button"
                      onClick={() => setSelectedId(c.id)}
                      aria-current={c.id === selectedId ? "true" : undefined}
                      className={cn(
                        "flex w-full flex-col gap-4 px-16 py-12 text-left transition-colors duration-150 ease-standard hover:bg-cloud",
                        c.id === selectedId && "bg-cloud",
                      )}
                    >
                      <span className="flex items-center gap-8">
                        <Text as="span" variant="body-compact" className="min-w-0 flex-1 truncate">
                          {customerTitle(c.customer)}
                        </Text>
                        <Text as="span" variant="small" tone="slate" className="tabular-nums">
                          {messageTime(c.lastMessageAt)}
                        </Text>
                      </span>
                      <span className="flex items-center gap-8">
                        <Text as="span" variant="small" tone="slate" className="min-w-0 flex-1 truncate">
                          {c.lastMessage ? `${c.lastMessage.author === "customer" ? "" : c.lastMessage.author === "ai" ? "ИИ: " : "Вы: "}${c.lastMessage.text}` : "Нет сообщений"}
                        </Text>
                        {c.unread > 0 && (
                          <span className="rounded-md bg-ink px-4 font-mono text-annotation text-paper tabular-nums">{c.unread}</span>
                        )}
                      </span>
                      <Text as="span" variant="small" tone="slate">
                        {channelLabel[c.channel]}
                        {c.lead && ` · ${stageLabel[c.lead.stage]}`}
                        {c.lead?.temperature && ` · ${temperatureLabel[c.lead.temperature]}`}
                        {c.needsHuman ? " · нужен человек" : c.awaitingReply && " · ждёт ответа"}
                        {c.hasDraft && " · черновик агента"}
                        {c.assignedUserName && ` · ${c.assignedUserName}`}
                      </Text>
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </Card>
        </section>

        <section className={cn("lg:col-span-2 xl:col-span-3", !selectedId && "hidden lg:block")} aria-label="Переписка">
          {selected ? (
            <Thread
              key={selected.id}
              conversation={selected}
              version={threadVersion}
              myUserId={me?.userId ?? null}
              onBack={() => setSelectedId(null)}
              onChanged={refresh}
              onRead={() => setListVersion((v) => v + 1)}
            />
          ) : (
            <Card variant="cloud">
              <Text tone="slate">Выберите диалог слева</Text>
            </Card>
          )}
        </section>
      </div>
    </div>
  );
}

type ThreadProps = {
  conversation: Conversation;
  version: number;
  myUserId: string | null;
  onBack: () => void;
  onChanged: () => void;
  /** Открытие диалога сбросило непрочитанные — обновить счётчик в списке */
  onRead: () => void;
};

function Thread({ conversation, version, myUserId, onBack, onChanged, onRead }: ThreadProps) {
  const hadUnread = useRef(conversation.unread > 0);
  const onReadRef = useRef(onRead);
  useEffect(() => {
    onReadRef.current = onRead;
  });
  const [messages, setMessages] = useState<Message[] | null>(null);
  const [errors, setErrors] = useState<string[]>([]);
  const [text, setText] = useState("");
  const [pending, setPending] = useState(false);
  const [now, setNow] = useState(() => Date.now());
  const bottom = useRef<HTMLDivElement>(null);
  const input = useRef<HTMLTextAreaElement>(null);

  useEffect(() => {
    let active = true;
    apiGet<{ messages: Message[] }>(`/api/v1/conversations/${conversation.id}/messages`)
      .then((data) => {
        if (!active) return;
        setMessages(data.messages);
        if (hadUnread.current) {
          hadUnread.current = false;
          onReadRef.current();
        }
      })
      .catch((e: unknown) => {
        if (active) setErrors(inboxErrorText(e, "Не удалось загрузить переписку"));
      });
    return () => {
      active = false;
    };
  }, [conversation.id, version]);

  useEffect(() => {
    bottom.current?.scrollIntoView({ block: "end" });
  }, [messages]);

  // Таймер окна обновляется раз в минуту
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 60000);
    return () => window.clearInterval(timer);
  }, []);

  // У WhatsApp ответ свободным текстом возможен 24 часа после сообщения клиента, у Telegram ограничения нет
  const windowed = hasReplyWindow(conversation.channel);
  const left = windowed ? windowLeft(conversation.windowExpiresAt, now) : null;
  const canReply = !windowed || left !== null;

  // Пустое поле из подсказки ([адрес]) нельзя отправить клиенту — его дописывает продавец (FR-406)
  const unfilled = text.match(/\[[^[\]]+\]/g) ?? [];

  /** Вставить фразу из подсказки (FR-404) и выделить первое пустое поле, чтобы сразу его дописать */
  function insert(phrase: string) {
    const next = text.trim() ? `${text.trimEnd()} ${phrase}` : phrase;
    setText(next);
    window.requestAnimationFrame(() => {
      const el = input.current;
      if (!el) return;
      el.focus();
      const field = /\[[^[\]]+\]/.exec(next);
      if (field) el.setSelectionRange(field.index, field.index + field[0].length);
      else el.setSelectionRange(next.length, next.length);
    });
  }

  async function send(event?: FormEvent) {
    event?.preventDefault();
    if (!text.trim() || !canReply || unfilled.length > 0) return;
    setPending(true);
    setErrors([]);
    try {
      await apiPost(`/api/v1/conversations/${conversation.id}/messages`, { text });
      setText("");
      onChanged();
    } catch (e) {
      setErrors(inboxErrorText(e, "Не удалось отправить сообщение"));
    } finally {
      setPending(false);
    }
  }

  function onKeyDown(e: KeyboardEvent<HTMLTextAreaElement>) {
    if (e.key === "Enter" && (e.ctrlKey || e.metaKey)) void send();
  }

  async function action(path: string, body?: unknown) {
    setErrors([]);
    try {
      await apiPost(`/api/v1/conversations/${conversation.id}/${path}`, body);
      onChanged();
    } catch (e) {
      setErrors(inboxErrorText(e, "Не удалось выполнить действие"));
    }
  }

  const assignedToMe = myUserId !== null && conversation.assignedUserId === myUserId;

  return (
    <div className="grid gap-16 xl:grid-cols-3">
      <div className="flex min-w-0 flex-col gap-16 xl:col-span-2">
        <Card variant="paper" className="flex flex-col gap-12">
          <div className="flex flex-wrap items-start gap-12">
            <button
              type="button"
              onClick={onBack}
              aria-label="Назад к списку"
              className="flex size-32 items-center justify-center rounded-lg text-slate hover:bg-cloud hover:text-ink lg:hidden"
            >
              <ArrowLeft size={16} strokeWidth={1.5} aria-hidden />
            </button>
            <div className="flex min-w-0 flex-1 flex-col gap-4">
              <Text variant="body-large">{customerTitle(conversation.customer)}</Text>
              <Text variant="small" tone="slate">
                {channelLabel[conversation.channel]}
                {conversation.customer.phone && conversation.customer.name && ` · ${conversation.customer.phone}`}
                {conversation.assignedUserName ? ` · ведёт ${conversation.assignedUserName}` : " · никому не назначен"}
              </Text>
            </div>
            <div className="flex flex-wrap gap-8">
              {assignedToMe ? (
                <Button variant="graphite" onClick={() => void action("assign", { userId: null })}>
                  Снять с себя
                </Button>
              ) : (
                myUserId && (
                  <Button variant="graphite" onClick={() => void action("assign", { userId: myUserId })}>
                    Взять себе
                  </Button>
                )
              )}
              <Button variant="graphite" onClick={() => void action(conversation.agentPaused ? "resume" : "pause")}>
                {conversation.agentPaused ? "Включить агента" : "Пауза агента"}
              </Button>
            </div>
          </div>
          {conversation.lead && (
            <Text variant="small" tone="slate">
              Лид: {stageLabel[conversation.lead.stage]}
              {conversation.lead.temperature && ` · ${temperatureLabel[conversation.lead.temperature]}`} ·{" "}
              <Link href={`/crm?lead=${conversation.lead.id}`} className="text-ink underline">
                открыть в CRM
              </Link>
            </Text>
          )}
          {conversation.agentPaused && (
            <Text variant="small" tone="slate">
              Агент на паузе: в этом диалоге он только предлагает черновики, отправляете вы.
            </Text>
          )}
          {conversation.needsHuman && (
            <div className="flex items-start gap-8 rounded-lg bg-cloud p-12">
              <span className="mt-4 size-8 shrink-0 rounded-md bg-ink" aria-hidden />
              <Text variant="small">Нужен человек: {conversation.handoffReason ?? "агент передал диалог продавцу"}</Text>
            </div>
          )}
        </Card>

        {conversation.hasDraft && <DraftPanel conversationId={conversation.id} version={version} windowOpen={canReply} onChanged={onChanged} />}

        <Card variant="cloud" className="flex flex-col gap-8">
          {messages === null && errors.length === 0 && <Text tone="slate">Загружаем переписку</Text>}
          {messages?.length === 0 && <Text tone="slate">Сообщений нет</Text>}
          {messages?.map((m) => (
            <MessageBubble key={m.id} message={m} />
          ))}
          <div ref={bottom} />
        </Card>

        <form onSubmit={send} className="sticky bottom-16 flex flex-col gap-8 rounded-2xl border border-steel bg-paper p-16 shadow-card-cloud">
          {windowed && (
            <Text variant="small" tone={left ? "slate" : "danger"}>
              {left
                ? `Окно ответа WhatsApp: осталось ${left}`
                : "Окно ответа закрыто: клиент писал больше 24 часов назад. Ответить можно только шаблоном — шаблоны появятся позже"}
            </Text>
          )}
          <textarea
            ref={input}
            rows={3}
            value={text}
            maxLength={4096}
            disabled={!canReply || pending}
            onChange={(e) => setText(e.target.value)}
            onKeyDown={onKeyDown}
            placeholder={canReply ? "Ответ клиенту. Ctrl+Enter — отправить" : "Ответить свободным текстом нельзя"}
            aria-label="Ответ клиенту"
            className={cn(fieldClass, "py-8")}
          />
          <div className="flex items-center gap-16">
            <Button type="submit" variant="aqua" disabled={!canReply || pending || !text.trim() || unfilled.length > 0}>
              {pending ? "Отправляем" : "Отправить"}
            </Button>
            <Text variant="small" tone="slate">
              {unfilled.length > 0
                ? `Отправить нельзя: заполните ${unfilled.join(", ")}`
                : conversation.channel === "telegram"
                  ? "Уйдёт клиенту от бота бизнеса"
                  : "Уйдёт клиенту с номера бизнеса"}
            </Text>
          </div>
          <FormErrors messages={errors} />
        </form>
      </div>
      <aside aria-label="Подсказки продавцу" className="xl:sticky xl:top-72 xl:self-start">
        <HintsPanel conversationId={conversation.id} version={version} onInsert={insert} />
      </aside>
    </div>
  );
}

/**
 * Черновик ответа агента (5.2, HR-5.2.1): человек правит текст и отправляет или отклоняет.
 * Пока не утверждён — помечен «Черновик» и клиенту не ушёл.
 */
function DraftPanel({ conversationId, version, windowOpen, onChanged }: { conversationId: string; version: number; windowOpen: boolean; onChanged: () => void }) {
  const [draft, setDraft] = useState<AgentDraft | null>(null);
  const [text, setText] = useState("");
  const [errors, setErrors] = useState<string[]>([]);
  const [pending, setPending] = useState(false);

  useEffect(() => {
    let active = true;
    apiGet<AgentDraft[]>(`/api/v1/actions?conversationId=${conversationId}`)
      .then((data) => {
        if (!active) return;
        const first = data[0] ?? null;
        setDraft(first);
        setText(first?.draftText ?? "");
      })
      .catch((e: unknown) => {
        if (active) setErrors(inboxErrorText(e, "Не удалось загрузить черновик агента"));
      });
    return () => {
      active = false;
    };
  }, [conversationId, version]);

  if (!draft) return null;

  async function decide(kind: "approve" | "reject") {
    if (!draft) return;
    setPending(true);
    setErrors([]);
    try {
      await apiPost(`/api/v1/actions/${draft.id}/${kind}`, kind === "approve" ? { text: text === draft.draftText ? null : text } : undefined);
      onChanged();
    } catch (e) {
      setErrors(inboxErrorText(e, kind === "approve" ? "Не удалось отправить" : "Не удалось отклонить"));
    } finally {
      setPending(false);
    }
  }

  return (
    <Card variant="paper" className="flex flex-col gap-12 border-dashed">
      <div className="flex flex-wrap items-center gap-8">
        <span className="rounded-md bg-cloud px-8 py-2 font-mono text-annotation text-charcoal">Черновик</span>
        <Text variant="body-compact">Агент предлагает ответ</Text>
        {draft.reason && (
          <Text as="span" variant="small" tone="slate">
            · {draft.reason}
          </Text>
        )}
      </div>
      <textarea
        rows={4}
        value={text}
        maxLength={4096}
        disabled={pending}
        onChange={(e) => setText(e.target.value)}
        aria-label="Текст черновика агента"
        className={cn(fieldClass, "py-8")}
      />
      <div className="flex flex-wrap items-center gap-8">
        <Button variant="aqua" disabled={pending || !windowOpen || !text.trim()} onClick={() => void decide("approve")}>
          {text === draft.draftText ? "Отправить" : "Отправить с правкой"}
        </Button>
        <Button variant="graphite" disabled={pending} onClick={() => void decide("reject")}>
          Отклонить
        </Button>
        {!windowOpen && (
          <Text variant="small" tone="slate">
            Отправить нельзя: окно ответа закрыто
          </Text>
        )}
      </div>
      <FormErrors messages={errors} />
    </Card>
  );
}

function MessageBubble({ message }: { message: Message }) {
  const fromCustomer = message.author === "customer";
  return (
    <div className={cn("flex flex-col gap-4", fromCustomer ? "items-start" : "items-end")}>
      <div
        className={cn(
          "max-w-lg rounded-2xl px-12 py-8 text-body whitespace-pre-line",
          fromCustomer && "bg-paper text-ink",
          message.author === "human" && "bg-graphite text-paper",
          message.author === "ai" && "border border-steel bg-paper text-ink",
        )}
      >
        {message.author === "ai" && <span className="mb-4 block font-mono text-annotation text-slate">ИИ-помощник</span>}
        {message.text}
      </div>
      <Text as="span" variant="small" tone={message.deliveryStatus === "failed" ? "danger" : "slate"} className="tabular-nums">
        {messageTime(message.sentAt)}
        {message.author === "human" && message.authorName && ` · ${message.authorName}`}
        {!fromCustomer && ` · ${deliveryLabel[message.deliveryStatus]}`}
        {message.deliveryError && ` · ${message.deliveryError}`}
      </Text>
    </div>
  );
}
