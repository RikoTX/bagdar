"use client";

import { Fragment, useState } from "react";
import { Button, Card, Text, fieldClass } from "@/components/ui";
import { FormErrors } from "@/components/business/form-messages";
import { apiPost } from "@/lib/api";
import { cn } from "@/lib/cn";
import {
  crisisErrorText,
  dateTime,
  placeholderPattern,
  statementStatusLabel,
  type CrisisGuide,
  type Incident,
  type Statement,
  type StatementTemplate,
} from "@/lib/crisis";

type IncidentStatementsProps = {
  incident: Incident;
  guide: CrisisGuide;
  isOwner: boolean;
  /** В карточке есть несохранённые факты — черновик возьмёт старые */
  dirty: boolean;
  onChanged: () => void;
};

/**
 * Заявления (FR-1305, FR-1306): черновик по шаблону из фактов карточки, пустые поля подсвечены.
 * Утверждает только владелец; система заявление не публикует — это делает человек.
 */
export function IncidentStatements({ incident, guide, isOwner, dirty, onChanged }: IncidentStatementsProps) {
  const [busy, setBusy] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);
  const recommended = guide.strategies.find((s) => s.faultType === incident.faultType)?.recommendedTemplate ?? null;
  const open = incident.status === "open";

  async function draft(template: StatementTemplate) {
    setBusy(true);
    try {
      await apiPost(`/api/v1/incidents/${incident.id}/statements`, { template });
      setErrors([]);
      onChanged();
    } catch (e) {
      setErrors(crisisErrorText(e, "Не удалось подготовить черновик"));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Card variant="paper" className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Text variant="body-compact">Заявления</Text>
        <Text variant="small" tone="slate">
          Черновик собирается из фактов карточки. Утверждает только владелец, публикуете вы сами — система ничего не отправляет
        </Text>
      </div>

      {open && (
        <div className="flex flex-col gap-8">
          <div className="flex flex-wrap gap-8">
            {guide.templates.map((t) => (
              <Button key={t.template} variant="graphite" disabled={busy || dirty} onClick={() => void draft(t.template)}>
                {t.title}
                {t.template === recommended && <span className="text-paper/60">· по типу вины</span>}
              </Button>
            ))}
          </div>
          <Text variant="small" tone="slate">
            {dirty
              ? "Сначала сохраните факты — черновик берёт их из карточки"
              : recommended
                ? "Шаблон «по типу вины» соответствует стратегии из таблицы. Смешивать опровержение и извинение нельзя"
                : "Выберите тип вины в фактах — подскажем подходящий шаблон"}
          </Text>
        </div>
      )}

      <FormErrors messages={errors} />

      {incident.statements.length === 0 ? (
        <Text tone="slate">Черновиков пока нет</Text>
      ) : (
        <ul className="flex flex-col gap-12">
          {incident.statements.map((s) => (
            <StatementItem
              key={s.id}
              statement={s}
              title={guide.templates.find((t) => t.template === s.template)?.title ?? ""}
              isOwner={isOwner}
              onChanged={onChanged}
            />
          ))}
        </ul>
      )}
    </Card>
  );
}

type StatementItemProps = { statement: Statement; title: string; isOwner: boolean; onChanged: () => void };

function StatementItem({ statement, title, isOwner, onChanged }: StatementItemProps) {
  const [text, setText] = useState(statement.draftText);
  const [editing, setEditing] = useState(false);
  const [busy, setBusy] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);
  const [copied, setCopied] = useState(false);

  const pending = statement.status === "proposed";
  const shown = pending ? text : (statement.finalText ?? statement.draftText);
  const unfilled = Array.from(new Set(shown.split(placeholderPattern).filter((p) => /^\[[^[\]]+\]$/.test(p))));

  async function decide(action: "approve" | "reject") {
    setBusy(true);
    try {
      await apiPost(`/api/v1/actions/${statement.id}/${action}`, action === "approve" ? { text } : undefined);
      setErrors([]);
      onChanged();
    } catch (e) {
      setErrors(crisisErrorText(e, action === "approve" ? "Не удалось утвердить заявление" : "Не удалось отклонить заявление"));
    } finally {
      setBusy(false);
    }
  }

  async function copy() {
    await navigator.clipboard.writeText(shown);
    setCopied(true);
  }

  return (
    <li className={cn("flex flex-col gap-8 rounded-lg p-12", pending ? "border border-dashed border-steel" : "bg-cloud")}>
      <div className="flex flex-wrap items-baseline justify-between gap-8">
        <Text variant="small">
          {pending && <span className="mr-8 rounded-md bg-cloud px-4 py-2 text-slate">Черновик</span>}
          {title}
        </Text>
        <Text as="span" variant="small" tone="slate" className="tabular-nums">
          {statementStatusLabel[statement.status]}
          {statement.decidedByName && ` · ${statement.decidedByName}`}
          {` · ${dateTime(statement.decidedAt ?? statement.createdAt)}`}
        </Text>
      </div>

      {editing && pending ? (
        <textarea
          aria-label="Текст заявления"
          rows={6}
          className={cn(fieldClass, "py-8")}
          value={text}
          maxLength={4096}
          onChange={(e) => setText(e.target.value)}
        />
      ) : (
        <Text variant="body" className="whitespace-pre-line">
          <StatementText text={shown} />
        </Text>
      )}

      {pending && unfilled.length > 0 && (
        <Text variant="small" tone="danger">
          Не заполнено: {unfilled.join(", ")}. Добавьте факты в карточку и подготовьте черновик заново — утвердить с пустыми полями нельзя
        </Text>
      )}

      <FormErrors messages={errors} />

      {pending && isOwner && (
        <div className="flex flex-wrap items-center gap-8">
          <Button variant="aqua" disabled={busy || unfilled.length > 0} onClick={() => void decide("approve")}>
            Утвердить
          </Button>
          <Button variant="graphite" disabled={busy} onClick={() => setEditing((v) => !v)}>
            {editing ? "Готово" : "Править текст"}
          </Button>
          <Button variant="graphite" disabled={busy} onClick={() => void decide("reject")}>
            Отклонить
          </Button>
        </div>
      )}
      {pending && !isOwner && (
        <Text variant="small" tone="slate">
          Утверждает только владелец
        </Text>
      )}
      {statement.status === "approved" && (
        <div className="flex flex-wrap items-center gap-8">
          <Button variant="graphite" onClick={() => void copy()}>
            {copied ? "Скопировано" : "Скопировать текст"}
          </Button>
          <Text as="span" variant="small" tone="slate">
            Опубликуйте сами там, где была жалоба
          </Text>
        </div>
      )}
    </li>
  );
}

/** Текст с пустыми полями: [поле] видно в рамке цвета ошибки */
function StatementText({ text }: { text: string }) {
  return (
    <>
      {text.split(placeholderPattern).map((part, i) =>
        /^\[[^[\]]+\]$/.test(part) ? (
          <span key={i} className="rounded-md border border-danger px-4 text-danger">
            {part}
          </span>
        ) : (
          <Fragment key={i}>{part}</Fragment>
        ),
      )}
    </>
  );
}
