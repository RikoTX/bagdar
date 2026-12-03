"use client";

import { useEffect, useState } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, Card, Heading, SelectField, Text } from "@/components/ui";
import { analysisErrorText } from "@/lib/analysis";
import { apiGet } from "@/lib/api";
import { cn } from "@/lib/cn";
import {
  actionLabel,
  actorName,
  formatDateTime,
  objectTypeLabels,
  prettyJson,
  type AuditEntry,
  type AuditPage,
  type Usage,
} from "@/lib/journal";
import { formatDate, formatNumber } from "@/lib/sales";

const pageSize = 50;

/** Счётчик за текущий месяц: запросы к ИИ и исходящие сообщения (NFR-12). */
export function UsageSection({ version }: { version: number }) {
  const [usage, setUsage] = useState<Usage | null>(null);
  const [errors, setErrors] = useState<string[]>([]);

  useEffect(() => {
    let active = true;
    apiGet<Usage>("/api/v1/usage")
      .then((data) => {
        if (active) setUsage(data);
      })
      .catch((e: unknown) => {
        if (active) setErrors(analysisErrorText(e, "Не удалось загрузить счётчик"));
      });
    return () => {
      active = false;
    };
  }, [version]);

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          ИИ и сообщения
        </Heading>
        <Text tone="slate">
          {usage ? `С ${formatDate(usage.from)} по ${formatDate(usage.to)}.` : "Текущий месяц."} Каждый запрос агента к ИИ и каждое сообщение,
          отправленное клиенту.
        </Text>
      </div>
      <FormErrors messages={errors} />
      {usage && (
        <div className="grid gap-16 sm:grid-cols-3">
          <Tile label="Запросов к ИИ" value={formatNumber(usage.aiRequests)} hint={`не прошли проверку: ${formatNumber(usage.aiRejected)}`} />
          <Tile
            label="Токены"
            value={formatNumber(usage.inputTokens + usage.outputTokens)}
            hint={`на вход ${formatNumber(usage.inputTokens)} · ответ ${formatNumber(usage.outputTokens)}`}
          />
          <Tile label="Отправлено сообщений" value={formatNumber(usage.messagesSent)} hint={`не доставлено: ${formatNumber(usage.messagesFailed)}`} />
        </div>
      )}
    </section>
  );
}

function Tile({ label, value, hint }: { label: string; value: string; hint: string }) {
  return (
    <Card variant="cloud" className="flex flex-col gap-4">
      <Text variant="small" tone="slate">
        {label}
      </Text>
      <Text variant="testimonial" className="tabular-nums">
        {value}
      </Text>
      <Text variant="small" tone="slate">
        {hint}
      </Text>
    </Card>
  );
}

/**
 * Журнал действий (NFR-11): кто что сделал, что предложил ИИ, что было до и после.
 * Только просмотр — записи нельзя изменить или удалить.
 */
export function JournalSection({ version }: { version: number }) {
  const [objectType, setObjectType] = useState("");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<AuditPage | null>(null);
  const [errors, setErrors] = useState<string[]>([]);

  useEffect(() => {
    let active = true;
    const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (objectType) query.set("objectType", objectType);
    apiGet<AuditPage>(`/api/v1/audit-log?${query}`)
      .then((result) => {
        if (!active) return;
        setData(result);
        setErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setErrors(analysisErrorText(e, "Не удалось загрузить журнал"));
      });
    return () => {
      active = false;
    };
  }, [objectType, page, version]);

  const pages = data ? Math.max(1, Math.ceil(data.total / pageSize)) : 1;

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Журнал действий
        </Heading>
        <Text tone="slate">Кто и что сделал: люди, агент и система. Записи нельзя изменить или удалить. Нажмите на запись, чтобы увидеть подробности.</Text>
      </div>

      <SelectField
        label="Раздел"
        className="sm:w-1/3"
        value={objectType}
        onChange={(e) => {
          setObjectType(e.target.value);
          setPage(1);
        }}
      >
        <option value="">Все</option>
        {Object.entries(objectTypeLabels).map(([value, label]) => (
          <option key={value} value={value}>
            {label}
          </option>
        ))}
      </SelectField>

      <FormErrors messages={errors} />

      {data === null ? (
        <Text tone="slate">Загрузка…</Text>
      ) : data.items.length === 0 ? (
        <Card variant="cloud">
          <Text tone="slate">Записей нет.</Text>
        </Card>
      ) : (
        <ul className="flex flex-col overflow-hidden rounded-2xl border border-steel">
          {data.items.map((entry) => (
            <JournalRow key={entry.id} entry={entry} />
          ))}
        </ul>
      )}

      {data && data.total > pageSize && (
        <div className="flex items-center gap-16">
          <Button variant="translucent" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
            Назад
          </Button>
          <Text variant="small" tone="slate" className="tabular-nums">
            {page} из {pages} · записей {formatNumber(data.total)}
          </Text>
          <Button variant="translucent" disabled={page >= pages} onClick={() => setPage((p) => p + 1)}>
            Дальше
          </Button>
        </div>
      )}
    </section>
  );
}

function JournalRow({ entry }: { entry: AuditEntry }) {
  const [open, setOpen] = useState(false);
  const details = [
    { label: "Предложение ИИ", value: prettyJson(entry.aiProposal) },
    { label: "Было", value: prettyJson(entry.before) },
    { label: "Стало", value: prettyJson(entry.after) },
  ].filter((d) => d.value);

  return (
    <li className="border-t border-steel first:border-t-0">
      <button
        type="button"
        className={cn(
          "flex w-full flex-col gap-4 px-16 py-12 text-left transition-colors hover:bg-cloud sm:flex-row sm:items-center sm:gap-16",
          open && "bg-cloud",
        )}
        aria-expanded={open}
        disabled={details.length === 0}
        onClick={() => setOpen((o) => !o)}
      >
        <span className="shrink-0 sm:w-120 text-small tabular-nums text-slate">{formatDateTime(entry.at)}</span>
        <span className="min-w-0 flex-1 text-body-compact text-ink">{actionLabel(entry.action)}</span>
        <span className={cn("text-small", entry.actorType === "user" ? "text-charcoal" : "text-slate")}>{actorName(entry)}</span>
      </button>
      {open && (
        <div className="flex flex-col gap-12 bg-cloud px-16 pb-16">
          {details.map((d) => (
            <div key={d.label} className="flex flex-col gap-4">
              <Text variant="small" tone="slate">
                {d.label}
              </Text>
              <pre className="overflow-x-auto rounded-lg bg-paper p-12 font-code text-code text-charcoal">{d.value}</pre>
            </div>
          ))}
        </div>
      )}
    </li>
  );
}
