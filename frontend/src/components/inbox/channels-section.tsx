"use client";

import { Hammer } from "lucide-react";
import { useCallback, useEffect, useState, type FormEvent, type ReactNode } from "react";
import { Button, Card, Heading, InputField, Text } from "@/components/ui";
import { FormErrors } from "@/components/business/form-messages";
import { API_URL, apiDelete, apiGet, apiPost } from "@/lib/api";
import { inboxErrorText, type ChannelAccount, type Channels } from "@/lib/inbox";

/**
 * Подключение каналов (раздел 11). Только владелец.
 * WhatsApp — номер по Phone number ID из Meta, Telegram — бот по токену из @BotFather.
 */
export function ChannelsSection() {
  const [channels, setChannels] = useState<Channels | null>(null);
  const [errors, setErrors] = useState<string[]>([]);
  const [version, setVersion] = useState(0);

  const reload = useCallback(() => setVersion((v) => v + 1), []);

  useEffect(() => {
    let active = true;
    apiGet<Channels>("/api/v1/channels")
      .then((data) => {
        if (active) setChannels(data);
      })
      .catch((e: unknown) => {
        if (active) setErrors(inboxErrorText(e, "Не удалось загрузить каналы"));
      });
    return () => {
      active = false;
    };
  }, [version]);

  async function disconnect(account: ChannelAccount) {
    if (!window.confirm(`Отключить ${account.displayName ?? account.externalId}? Переписка останется, но отвечать из Bagdar будет нельзя.`)) return;
    setErrors([]);
    try {
      await apiDelete(`/api/v1/channels/${account.id}`);
      reload();
    } catch (e) {
      setErrors(inboxErrorText(e, "Не удалось отключить канал"));
    }
  }

  const whatsApp = channels?.accounts.filter((a) => a.channel === "whatsApp") ?? [];
  const telegram = channels?.accounts.filter((a) => a.channel === "telegram") ?? [];

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Каналы
        </Heading>
        <Text tone="slate">Куда пишут клиенты. Сообщения из всех каналов приходят во Входящие, ответ уходит туда же, откуда написал клиент.</Text>
      </div>

      {channels === null && errors.length === 0 && (
        <Card variant="cloud">
          <Text tone="slate">Загружаем каналы</Text>
        </Card>
      )}

      {channels && (
        <>
          <TelegramCard accounts={telegram} polling={channels.telegramMode === "polling"} onChanged={reload} onDisconnect={disconnect} />
          <WhatsAppCard channels={channels} accounts={whatsApp} onChanged={reload} onDisconnect={disconnect} />
        </>
      )}

      <FormErrors messages={errors} />
    </section>
  );
}

type CardProps = {
  accounts: ChannelAccount[];
  onChanged: () => void;
  onDisconnect: (account: ChannelAccount) => Promise<void>;
};

/** Telegram: бот бизнеса. Токен уходит на сервер один раз, хранится зашифрованным и обратно не показывается. */
function TelegramCard({ accounts, polling, onChanged, onDisconnect }: CardProps & { polling: boolean }) {
  const [token, setToken] = useState("");
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);

  async function connect(event: FormEvent) {
    event.preventDefault();
    setPending(true);
    setErrors([]);
    try {
      await apiPost("/api/v1/channels/telegram", { botToken: token });
      setToken("");
      onChanged();
    } catch (e) {
      setErrors(inboxErrorText(e, "Не удалось подключить бота"));
    } finally {
      setPending(false);
    }
  }

  return (
    <Card variant="paper" className="flex flex-col gap-16">
      <Text variant="body-large">Telegram</Text>

      {accounts.length === 0 ? (
        <div className="flex flex-col gap-8">
          <Text tone="slate">Бот не подключён. Клиенты будут писать ему, а отвечать — агент и ваши продавцы из Входящих.</Text>
          <ol className="flex list-decimal flex-col gap-4 pl-20 text-body text-charcoal">
            <li>Откройте в Telegram @BotFather и отправьте команду /newbot</li>
            <li>Придумайте название бота и имя, которое заканчивается на bot, например moy_magazin_bot</li>
            <li>Скопируйте токен из ответа BotFather и вставьте его ниже</li>
          </ol>
        </div>
      ) : (
        <ul className="flex flex-col divide-y divide-steel">
          {accounts.map((a) => (
            <AccountRow key={a.id} account={a} onDisconnect={onDisconnect}>
              {a.verifiedName ? `${a.verifiedName} · ` : ""}
              <a href={`https://t.me/${(a.displayName ?? "").replace(/^@/, "")}`} target="_blank" rel="noreferrer" className="text-ink underline">
                открыть в Telegram
              </a>
            </AccountRow>
          ))}
        </ul>
      )}

      <form onSubmit={connect} className="flex flex-wrap items-end gap-16">
        <InputField
          label="Токен бота"
          type="password"
          autoComplete="off"
          spellCheck={false}
          required
          value={token}
          disabled={pending}
          onChange={(e) => setToken(e.target.value)}
          hint="Хранится зашифрованным, после подключения его не увидит никто"
          className="min-w-0 flex-1"
        />
        <Button type="submit" variant="aqua" disabled={pending || !token.trim()}>
          {pending ? "Проверяем в Telegram" : accounts.length === 0 ? "Подключить бота" : "Подключить ещё бота"}
        </Button>
      </form>

      {polling && (
        <Text variant="small" tone="slate">
          Сервер сам забирает новые сообщения у Telegram, публичный адрес для этого не нужен.
        </Text>
      )}

      <FormErrors messages={errors} />
    </Card>
  );
}

/** WhatsApp: номер по Phone number ID. Работает, только когда на сервере заданы ключи Meta. */
function WhatsAppCard({ channels, accounts, onChanged, onDisconnect }: CardProps & { channels: Channels }) {
  const [phoneNumberId, setPhoneNumberId] = useState("");
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);

  async function connect(event: FormEvent) {
    event.preventDefault();
    setPending(true);
    setErrors([]);
    try {
      await apiPost("/api/v1/channels/whatsapp", { phoneNumberId });
      setPhoneNumberId("");
      onChanged();
    } catch (e) {
      setErrors(inboxErrorText(e, "Не удалось подключить номер"));
    } finally {
      setPending(false);
    }
  }

  if (!channels.whatsAppConfigured) {
    return (
      <Card variant="cloud" className="flex flex-col gap-8">
        <div className="flex flex-wrap items-center gap-8">
          <Text variant="body-large">WhatsApp</Text>
          <span className="inline-flex items-center gap-4 rounded-full border border-steel bg-paper px-8 py-2 text-small text-charcoal">
            <Hammer className="size-14 shrink-0" aria-hidden />В разработке
          </span>
        </div>
        <Text tone="slate">Интеграция с WhatsApp ещё в разработке. Пока клиенты пишут через Telegram-бота.</Text>
      </Card>
    );
  }

  return (
    <>
      <Card variant="paper" className="flex flex-col gap-16">
        <Text variant="body-large">WhatsApp</Text>
        {accounts.length === 0 ? (
          <Text tone="slate">Номер не подключён.</Text>
        ) : (
          <ul className="flex flex-col divide-y divide-steel">
            {accounts.map((a) => (
              <AccountRow key={a.id} account={a} onDisconnect={onDisconnect}>
                {a.verifiedName ? `${a.verifiedName} · ` : ""}Phone number ID {a.externalId}
              </AccountRow>
            ))}
          </ul>
        )}

        <form onSubmit={connect} className="flex flex-wrap items-end gap-16">
          <InputField
            label="Phone number ID"
            inputMode="numeric"
            required
            value={phoneNumberId}
            disabled={pending}
            onChange={(e) => setPhoneNumberId(e.target.value)}
            hint="Meta → ваше приложение → Сценарии использования → Связь в WhatsApp → Шаг 1. Попробуйте, под номером в поле «От кого»"
          />
          <Button type="submit" variant="aqua" disabled={pending || !phoneNumberId.trim()}>
            {pending ? "Проверяем в Meta" : "Подключить номер"}
          </Button>
        </form>

        <FormErrors messages={errors} />
      </Card>

      <Card variant="cloud" className="flex flex-col gap-8">
        <Text variant="body-large">Вебхук в Meta</Text>
        <Text tone="slate">
          В приложении Meta: WhatsApp → Конфигурация → Webhook. URL обратного вызова — публичный HTTPS-адрес сервера и путь ниже, токен
          подтверждения — тот же verify token, что задан на сервере. Затем подпишитесь на поле messages.
        </Text>
        <p className="break-all rounded-xl border border-steel bg-paper p-12 font-mono text-technical-label text-ink">
          https://&lt;публичный адрес&gt;{channels.webhookPath}
        </p>
        <Text variant="small" tone="slate">
          Локально сервер доступен по {API_URL}, Meta туда не достучится — нужен HTTPS-туннель на этот адрес.
        </Text>
      </Card>
    </>
  );
}

function AccountRow({ account, onDisconnect, children }: { account: ChannelAccount; onDisconnect: (a: ChannelAccount) => Promise<void>; children: ReactNode }) {
  return (
    <li className="flex flex-wrap items-center gap-16 py-12">
      <div className="flex min-w-0 flex-1 flex-col gap-4">
        <Text>{account.displayName ?? account.externalId}</Text>
        <Text variant="small" tone="slate">
          {children}
        </Text>
      </div>
      <Button variant="graphite" onClick={() => void onDisconnect(account)}>
        Отключить
      </Button>
    </li>
  );
}
