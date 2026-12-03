"use client";

import Link from "next/link";
import { useState } from "react";
import { X } from "lucide-react";
import { Text } from "@/components/ui";
import { apiGet } from "@/lib/api";
import { customerTitle, handoffKindLabel, useInboxEvents, type ConversationHints } from "@/lib/inbox";
import { useSession } from "@/lib/session";

type Notice = { conversationId: string; hints: ConversationHints };

/** Сколько уведомлений держать на экране: старые уходят, диалоги остаются во «Входящих» с пометкой «нужен человек» */
const maxNotices = 3;

/**
 * Уведомление продавцу о передаче диалога (FR-402): на любой странице CRM, со сводкой — кто клиент, почему передан,
 * следующий шаг — и ссылкой на диалог. Сервер отдаёт сводку только тем, кому диалог виден (продавцу — свои и неназначенные).
 */
export function HandoffNotices() {
  const { session } = useSession();
  // Подписка на события только после входа: хаб пускает только пользователей бизнеса
  return session.kind === "user" ? <Notices /> : null;
}

function Notices() {
  const [notices, setNotices] = useState<Notice[]>([]);

  useInboxEvents((event, payload) => {
    const id = payload.conversationId;
    if (event !== "conversation.handed_off" || !id) return;
    apiGet<ConversationHints>(`/api/v1/conversations/${id}/hints`)
      .then((hints) => {
        setNotices((current) => [{ conversationId: id, hints }, ...current.filter((n) => n.conversationId !== id)].slice(0, maxNotices));
      })
      .catch(() => {
        // Диалог не виден этому пользователю (404) или сервер недоступен — уведомление не для него
      });
  });

  if (notices.length === 0) return null;

  const dismiss = (id: string) => setNotices((current) => current.filter((n) => n.conversationId !== id));

  return (
    <div aria-live="polite" className="fixed right-16 bottom-16 z-50 flex w-sm max-w-full flex-col gap-8">
      {notices.map(({ conversationId, hints: { summary } }) => (
        <div key={conversationId} role="status" className="flex flex-col gap-8 rounded-2xl border border-steel bg-paper p-16 shadow-card-white">
          <div className="flex items-start gap-8">
            <span className="mt-4 size-8 shrink-0 rounded-md bg-aqua-relay" aria-hidden />
            <div className="flex min-w-0 flex-1 flex-col gap-4">
              <Text variant="body-compact">
                Агент передал диалог: {summary.handoffKind ? handoffKindLabel[summary.handoffKind].toLowerCase() : "нужен человек"}
              </Text>
              <Text variant="small" tone="slate" className="truncate">
                {customerTitle(summary.customer)}
                {summary.need && ` · ${summary.need}`}
              </Text>
            </div>
            <button
              type="button"
              aria-label="Скрыть уведомление"
              onClick={() => dismiss(conversationId)}
              className="flex size-24 items-center justify-center rounded-md text-slate hover:bg-cloud hover:text-ink"
            >
              <X size={16} strokeWidth={1.5} aria-hidden />
            </button>
          </div>
          {summary.nextStep && (
            <Text variant="small">
              <span className="text-slate">Следующий шаг: </span>
              {summary.nextStep}
            </Text>
          )}
          <Link
            href={`/inbox?conversation=${conversationId}`}
            onClick={() => dismiss(conversationId)}
            className="self-start text-small text-ink underline underline-offset-4"
          >
            Открыть диалог
          </Link>
        </div>
      ))}
    </div>
  );
}
