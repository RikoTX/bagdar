"use client";

import { Fragment, useEffect, useState, type ReactNode } from "react";
import { Card, Text } from "@/components/ui";
import { FormErrors } from "@/components/business/form-messages";
import { apiGet } from "@/lib/api";
import { cn } from "@/lib/cn";
import {
  customerTitle,
  handoffKindLabel,
  inboxErrorText,
  messageTime,
  stageLabel,
  temperatureLabel,
  type ConversationHints,
  type HintPhrase,
  type SalesSituation,
  type SituationHint,
} from "@/lib/inbox";

type HintsPanelProps = {
  conversationId: string;
  version: number;
  /** Вставить фразу в поле ответа: продавец правит её и отправляет сам */
  onInsert: (text: string) => void;
};

/**
 * Панель продавца рядом с диалогом (6.4): сводка — кто клиент, что хочет, что ответил агент, статус лида, следующий шаг (FR-402);
 * подсказка по ситуации с вставкой фразы одним кликом (FR-404, FR-405). Поля без значения в базе остаются пустыми (FR-406).
 */
export function HintsPanel({ conversationId, version, onInsert }: HintsPanelProps) {
  const [hints, setHints] = useState<ConversationHints | null>(null);
  const [errors, setErrors] = useState<string[]>([]);
  const [chosen, setChosen] = useState<SalesSituation | null>(null);

  useEffect(() => {
    let active = true;
    apiGet<ConversationHints>(`/api/v1/conversations/${conversationId}/hints`)
      .then((data) => {
        if (!active) return;
        setHints(data);
        setErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setErrors(inboxErrorText(e, "Не удалось загрузить подсказки"));
      });
    return () => {
      active = false;
    };
  }, [conversationId, version]);

  if (!hints) {
    return (
      <Card variant="paper" className="flex flex-col gap-8">
        {errors.length === 0 && <Text tone="slate">Загружаем подсказки</Text>}
        <FormErrors messages={errors} />
      </Card>
    );
  }

  const { summary } = hints;
  const shown = hints.all.find((h) => h.situation === chosen) ?? hints.current;

  return (
    <div className="flex flex-col gap-16">
      <Card variant="paper" className="flex flex-col gap-12">
        <Text variant="body-compact">Сводка для продавца</Text>
        {summary.handedOff && summary.handoffKind && (
          <div className="flex flex-col gap-4 rounded-lg bg-cloud p-12">
            <Text variant="small">
              Передан продавцу: {handoffKindLabel[summary.handoffKind]}
              {summary.handedOffAt && <span className="text-slate tabular-nums"> · {messageTime(summary.handedOffAt)}</span>}
            </Text>
            {summary.handoffReason && (
              <Text variant="small" tone="slate">
                {summary.handoffReason}
              </Text>
            )}
          </div>
        )}
        <dl className="flex flex-col gap-8">
          <Row label="Клиент">
            {customerTitle(summary.customer)}
            {summary.customer.phone && summary.customer.name && ` · ${summary.customer.phone}`}
          </Row>
          <Row label="Что хочет">{summary.need ?? "Агент ещё не определил"}</Row>
          <Row label="Лид">
            {summary.leadStage ? stageLabel[summary.leadStage] : "Нет лида"}
            {summary.leadTemperature && ` · ${temperatureLabel[summary.leadTemperature]}`}
            {summary.leadTemperatureReason && <span className="block text-slate">{summary.leadTemperatureReason}</span>}
          </Row>
          <Row label="Следующий шаг">{summary.nextStep ?? "Нет рекомендации"}</Row>
        </dl>
        <div className="flex flex-col gap-4">
          <Text variant="small" tone="slate">
            Что уже ответил агент
          </Text>
          {summary.agentAnswers.length === 0 ? (
            <Text variant="small">Агент клиенту не писал</Text>
          ) : (
            <ul className="flex flex-col gap-4">
              {summary.agentAnswers.map((answer, i) => (
                <li key={i} className="rounded-lg border border-steel px-8 py-4 text-small whitespace-pre-line text-charcoal">
                  {answer}
                </li>
              ))}
            </ul>
          )}
        </div>
      </Card>

      <Card variant="paper" className="flex flex-col gap-12">
        <div className="flex flex-col gap-4">
          <Text variant="body-compact">Подсказка</Text>
          <Text variant="small" tone="slate">
            {hints.current ? "Ситуацию определил агент по последнему сообщению" : "Агент не узнал ситуацию — выберите сами"}
          </Text>
        </div>
        <div className="flex flex-wrap gap-4" role="group" aria-label="Ситуация">
          {hints.all.map((h) => {
            const active = h.situation === shown?.situation;
            return (
              <button
                key={h.situation}
                type="button"
                aria-pressed={active}
                onClick={() => setChosen(h.situation)}
                className={cn(
                  "rounded-lg border px-8 py-4 text-small transition-colors duration-150 ease-standard",
                  active ? "border-ink bg-ink text-paper" : "border-steel text-charcoal hover:bg-cloud",
                )}
              >
                {h.title}
                {h.situation === hints.current?.situation && !active && " · сейчас"}
              </button>
            );
          })}
        </div>
        {shown ? <HintBody hint={shown} onInsert={onInsert} /> : <Text tone="slate">Выберите ситуацию, чтобы увидеть совет и фразу</Text>}
      </Card>

      {hints.salesPlaybook && (
        <Card variant="paper" padding="none">
          <details className="group">
            <summary className="cursor-pointer list-none p-16 text-body-compact text-ink">
              Инструкция продаж · версия {hints.salesPlaybook.version}
              <span className="ml-8 text-small text-slate group-open:hidden">показать</span>
            </summary>
            <ol className="flex flex-col gap-4 px-16 pb-16">
              {hints.salesPlaybook.items.map((item, i) => (
                <li key={i} className="flex gap-8 text-small text-charcoal">
                  <span className="shrink-0 font-mono text-slate tabular-nums">{i + 1}.</span>
                  {item}
                </li>
              ))}
            </ol>
          </details>
        </Card>
      )}
    </div>
  );
}

function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-2">
      <dt className="text-small text-slate">{label}</dt>
      <dd className="text-body-compact text-ink">{children}</dd>
    </div>
  );
}

function HintBody({ hint, onInsert }: { hint: SituationHint; onInsert: (text: string) => void }) {
  return (
    <div className="flex flex-col gap-8">
      <Text variant="small">
        <span className="text-slate">Совет: </span>
        {hint.advice}
      </Text>
      {hint.phrases.map((phrase) => (
        <div key={phrase.template} className="flex flex-col gap-8 rounded-lg bg-cloud p-12">
          <Text variant="body">
            <PhraseText phrase={phrase} />
          </Text>
          <div className="flex flex-wrap items-center gap-8">
            <button
              type="button"
              onClick={() => onInsert(phrase.text)}
              className="rounded-lg bg-paper px-8 py-4 text-small text-ink shadow-card-white transition-colors duration-150 ease-standard hover:bg-steel"
            >
              Вставить в ответ
            </button>
            {phrase.fields.some((f) => f.value === null) && (
              <Text as="span" variant="small" tone="slate">
                Пустые поля дополните сами: в базе их нет
              </Text>
            )}
          </div>
        </div>
      ))}
    </div>
  );
}

/** Фраза с полями: значение из базы подчёркнуто, пустое поле видно как [имя] в рамке */
function PhraseText({ phrase }: { phrase: HintPhrase }) {
  const parts = phrase.template.split(/(\[[^[\]]+\])/);
  let field = 0;
  return (
    <>
      {parts.map((part, i) => {
        if (!/^\[[^[\]]+\]$/.test(part)) return <Fragment key={i}>{part}</Fragment>;
        const f = phrase.fields[field++];
        return f?.value ? (
          <span key={i} className="underline decoration-steel underline-offset-4">
            {f.value}
          </span>
        ) : (
          <span key={i} className="rounded-md border border-dashed border-slate px-4 text-slate">
            {part}
          </span>
        );
      })}
    </>
  );
}
