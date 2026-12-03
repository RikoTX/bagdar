"use client";

import Link from "next/link";
import { useState } from "react";
import { Text } from "@/components/ui";
import { cn } from "@/lib/cn";
import { dateTime, type IncidentAssist, type ReputationCounters } from "@/lib/crisis";
import { formatNumber } from "@/lib/sales";

type StepAssistProps = {
  number: number;
  assist: IncidentAssist;
};

/** Что агент даёт на шаге (FR-1303): чек-лист, готовый текст, пострадавшие (шаг 6), счётчики репутации (шаг 9). */
export function StepAssistBlock({ number, assist }: StepAssistProps) {
  const step = assist.steps.find((s) => s.number === number);

  if (number === 4) {
    return (
      <Box>
        <Text variant="small">Предложение агента — в блоке «Уровень» вверху карточки</Text>
      </Box>
    );
  }

  if (number === 5) {
    return (
      <Box>
        <Text variant="small">Черновик на русском и казахском готовится в блоке «Заявления» ниже</Text>
      </Box>
    );
  }

  if (number === 6) return <Affected assist={assist} />;
  if (number === 9) return <Reputation assist={assist} />;
  if (!step) return null;

  return (
    <Box>
      {step.checks.length > 0 && (
        <ul className="flex flex-col gap-4">
          {step.checks.map((c) => (
            <li key={c.text} className="flex gap-8 text-small">
              <span aria-hidden className={cn("shrink-0 font-mono", c.done ? "text-ink" : "text-slate")}>
                {c.done === true ? "✓" : c.done === false ? "○" : "·"}
              </span>
              <span className={c.done ? "text-slate" : "text-ink"}>{c.text}</span>
            </li>
          ))}
        </ul>
      )}
      {step.text && <CopyText text={step.text} />}
    </Box>
  );
}

function Affected({ assist }: { assist: IncidentAssist }) {
  if (assist.affected.length === 0) {
    return (
      <Box>
        <Text variant="small" tone="slate">
          Жалоб в диалогах с суток до инцидента нет. Если пострадавшие писали в другие каналы, добавьте их в поле «Кто пострадал»
        </Text>
      </Box>
    );
  }

  return (
    <Box>
      <Text variant="small" tone="slate">
        Клиенты, которые жаловались: {formatNumber(assist.affected.length)}. Текст можно поправить перед отправкой
      </Text>
      <ul className="flex flex-col gap-8">
        {assist.affected.map((a) => (
          <li key={a.conversationId} className="flex flex-col gap-4 border-t border-steel pt-8 first:border-t-0 first:pt-0">
            <div className="flex flex-wrap items-baseline justify-between gap-8">
              <Link href={`/inbox?conversation=${a.conversationId}`} className="text-small text-ink underline underline-offset-4">
                {a.customerName}
              </Link>
              <Text as="span" variant="small" tone="slate">
                {dateTime(a.at)}
              </Text>
            </div>
            {a.complaint && (
              <Text variant="small" tone="charcoal" className="line-clamp-2">
                «{a.complaint}»
              </Text>
            )}
            <CopyText text={a.text} />
          </li>
        ))}
      </ul>
    </Box>
  );
}

function Reputation({ assist }: { assist: IncidentAssist }) {
  const r = assist.reputation;
  if (!r) {
    return (
      <Box>
        <Text variant="small" tone="slate">
          Счётчики появятся, когда инцидент откроют
        </Text>
      </Box>
    );
  }

  return (
    <Box>
      <Text variant="small" tone="slate">
        С {dateTime(r.from)} по {dateTime(r.to)} и столько же дней до инцидента
      </Text>
      <dl className="grid grid-cols-2 gap-x-16 gap-y-4 text-small md:grid-cols-4">
        <Counter label="Жалобы" during={r.during.complaints} before={r.before.complaints} />
        <Counter label="Недовольные клиенты" during={r.during.unhappyCustomers} before={r.before.unhappyCustomers} />
        <Counter label="Ответ, мин (медиана)" during={r.during.medianReplyMinutes} before={r.before.medianReplyMinutes} />
        <div className="flex flex-col">
          <dt className="text-slate">Новые инциденты</dt>
          <dd className="tabular-nums text-ink">{formatNumber(r.repeatIncidents)}</dd>
        </div>
      </dl>
    </Box>
  );
}

function Counter({ label, during, before }: { label: string; during: ReputationCounters[keyof ReputationCounters]; before: ReputationCounters[keyof ReputationCounters] }) {
  const show = (v: number | null) => (v === null ? "—" : formatNumber(v));
  return (
    <div className="flex flex-col">
      <dt className="text-slate">{label}</dt>
      <dd className="tabular-nums text-ink">
        {show(during)} <span className="text-slate">· до: {show(before)}</span>
      </dd>
    </div>
  );
}

function CopyText({ text }: { text: string }) {
  const [copied, setCopied] = useState(false);
  return (
    <div className="flex flex-col gap-4">
      <Text variant="small" className="whitespace-pre-line rounded-md bg-paper p-8">
        {text}
      </Text>
      <button
        type="button"
        className="self-start text-small text-slate underline underline-offset-4 hover:text-ink"
        onClick={() => void navigator.clipboard.writeText(text).then(() => setCopied(true))}
      >
        {copied ? "Скопировано" : "Скопировать"}
      </button>
    </div>
  );
}

function Box({ children }: { children: React.ReactNode }) {
  return <div className="flex flex-col gap-8 rounded-lg bg-cloud p-12">{children}</div>;
}
