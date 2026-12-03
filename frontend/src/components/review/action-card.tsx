"use client";

import Link from "next/link";
import { useState } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, Card, Text, fieldClass } from "@/components/ui";
import { apiPost } from "@/lib/api";
import { cn } from "@/lib/cn";
import { actionTypeLabel, reviewErrorText, type ActionRequest } from "@/lib/review";

/**
 * Действие агента на подтверждение (5.2, HR-5.2.1): текст можно поправить перед утверждением,
 * сервер сохраняет пару «черновик ИИ → итог». Пока не утверждено — помечено «Черновик»
 */
export function ActionCard({ action, onDone }: { action: ActionRequest; onDone: () => void }) {
  const [text, setText] = useState(action.draftText);
  const [errors, setErrors] = useState<string[]>([]);
  const [pending, setPending] = useState(false);
  const edited = text !== action.draftText;
  const crisis = action.type === "crisisStatement";

  async function decide(kind: "approve" | "reject") {
    setPending(true);
    setErrors([]);
    try {
      await apiPost(`/api/v1/actions/${action.id}/${kind}`, kind === "approve" ? { text: edited ? text : null } : undefined);
      onDone();
    } catch (e) {
      setErrors(reviewErrorText(e, kind === "approve" ? "Не удалось утвердить" : "Не удалось отклонить"));
    } finally {
      setPending(false);
    }
  }

  return (
    <Card variant="paper" className="flex flex-col gap-12 border border-dashed border-slate">
      <div className="flex flex-wrap items-center gap-8">
        <span className="rounded-md bg-cloud px-8 py-2 font-mono text-annotation text-charcoal">Черновик</span>
        <Text as="span" variant="body-compact">
          {actionTypeLabel[action.type]}
        </Text>
        <Text as="span" variant="small" tone="slate" className="tabular-nums">
          {new Date(action.createdAt).toLocaleString("ru-RU", { dateStyle: "short", timeStyle: "short" })}
        </Text>
        {action.conversationId && (
          <Link href={`/inbox?conversation=${action.conversationId}`} className="ml-auto text-small text-ink underline underline-offset-4">
            Открыть диалог
          </Link>
        )}
        {crisis && (
          <Link href="/crisis" className="ml-auto text-small text-ink underline underline-offset-4">
            Кризисный центр
          </Link>
        )}
      </div>
      {action.reason && (
        <Text variant="small" tone="slate">
          {action.reason}
        </Text>
      )}
      <textarea
        rows={crisis ? 8 : 4}
        value={text}
        maxLength={4096}
        disabled={pending}
        onChange={(e) => setText(e.target.value)}
        aria-label="Текст действия"
        className={cn(fieldClass, "py-8")}
      />
      <div className="flex flex-wrap items-center gap-8">
        <Button variant="aqua" disabled={pending || !text.trim()} onClick={() => void decide("approve")}>
          {edited ? "Утвердить с правкой" : "Утвердить"}
        </Button>
        <Button variant="graphite" disabled={pending} onClick={() => void decide("reject")}>
          Отклонить
        </Button>
        {edited && (
          <Button variant="graphite" disabled={pending} onClick={() => setText(action.draftText)}>
            Вернуть текст ИИ
          </Button>
        )}
        {!text.trim() && (
          <Text variant="small" tone="slate">
            Утвердить нельзя: текст пустой
          </Text>
        )}
      </div>
      <Text variant="small" tone="slate">
        {crisis
          ? "Утверждённое заявление публикует человек сам: Bagdar его не отправляет"
          : "После утверждения ответ уйдёт клиенту в канал диалога"}
      </Text>
      <FormErrors messages={errors} />
    </Card>
  );
}
