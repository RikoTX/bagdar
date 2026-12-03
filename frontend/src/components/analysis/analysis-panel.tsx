"use client";

import { useEffect, useState, type ReactNode } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, Card, Text, TextAreaField, buttonClasses } from "@/components/ui";
import { API_URL, apiGet, apiPost } from "@/lib/api";
import {
  analysisErrorText,
  checklistItems,
  metricText,
  numberText,
  statusLabel,
  type Analysis,
  type AnalysisCell,
  type AnalysisTable,
  type AnalysisTool,
  type Metric,
  type ReviewChecklist,
} from "@/lib/analysis";
import { cn } from "@/lib/cn";

type AnalysisPanelProps = {
  tool: AnalysisTool;
  /** Что делает кнопка запуска: «Сделать выводы», «Посчитать» */
  runLabel: string;
  /** Параметры запуска инструмента */
  parameters?: Record<string, unknown>;
  /** Показывать таблицы результата (если их нет на экране выше) */
  showTables?: boolean;
  /** Меняется, когда изменились исходные данные: панель перечитывает статус актуальности */
  dataVersion?: number;
  /** Пустое состояние: что нужно, чтобы запустить */
  emptyHint: ReactNode;
};

const emptyChecklist: ReviewChecklist = {
  periodCorrect: false,
  totalsMatchSource: false,
  noDuplicatesOrGaps: false,
  assumptionsRecorded: false,
  conclusionsFollowFromNumbers: false,
};

/**
 * Результат анализа по разделу 5.1: выводы ИИ с пометкой «Черновик», допущения и предупреждения,
 * клик по цифре, отправка на проверку, чек-лист из пяти пунктов, подтверждение и скачивание только после него.
 */
export function AnalysisPanel({ tool, runLabel, parameters, showTables, dataVersion, emptyHint }: AnalysisPanelProps) {
  const [analysis, setAnalysis] = useState<Analysis | null | undefined>(undefined);
  const [errors, setErrors] = useState<string[]>([]);
  const [pending, setPending] = useState(false);

  useEffect(() => {
    let active = true;
    apiGet<Analysis | undefined>(`/api/v1/analyses/latest?tool=${tool}`)
      .then((data) => {
        if (active) setAnalysis(data ?? null);
      })
      .catch((e: unknown) => {
        if (active) setErrors(analysisErrorText(e, "Не удалось загрузить анализ"));
      });
    return () => {
      active = false;
    };
  }, [tool, dataVersion]);

  async function act(action: () => Promise<Analysis>, fallback: string) {
    setPending(true);
    setErrors([]);
    try {
      setAnalysis(await action());
    } catch (e) {
      setErrors(analysisErrorText(e, fallback));
    } finally {
      setPending(false);
    }
  }

  const run = () =>
    act(
      () => apiPost<Analysis>("/api/v1/analyses", { tool, parameters: parameters ?? {}, previousId: analysis?.id ?? null }),
      "Не удалось запустить анализ",
    );

  if (analysis === undefined) {
    return errors.length > 0 ? <FormErrors messages={errors} /> : <Text tone="slate">Загружаем анализ</Text>;
  }

  if (analysis === null) {
    return (
      <Card variant="cloud" className="flex flex-col gap-16">
        <Text tone="slate">{emptyHint}</Text>
        <div>
          <Button variant="aqua" onClick={() => void run()} disabled={pending}>
            {pending ? "Считаем и пишем выводы" : runLabel}
          </Button>
        </div>
        <FormErrors messages={errors} />
      </Card>
    );
  }

  const metrics = new Map(analysis.output.metrics.map((m) => [m.id, m]));
  const exportBlocked = analysis.status !== "approved"
    ? "Скачать можно после проверки специалистом"
    : !analysis.isCurrent
      ? "Данные изменились после подтверждения: пересчитайте и проверьте новую версию"
      : null;

  return (
    <div className="flex flex-col gap-16">
      <div className="flex flex-wrap items-center gap-12">
        <span
          className={cn(
            "rounded-lg px-8 py-4 text-small",
            analysis.status === "approved" ? "bg-aqua-relay text-ink" : "border border-steel bg-cloud text-charcoal",
          )}
        >
          {statusLabel[analysis.status]}
        </span>
        <Text as="span" variant="small" tone="slate" className="font-mono tabular-nums">
          версия {analysis.version} · {new Date(analysis.createdAt).toLocaleString("ru-RU", { dateStyle: "short", timeStyle: "short" })}
        </Text>
        <div className="ml-auto flex flex-wrap gap-8">
          <Button variant="graphite" onClick={() => void run()} disabled={pending}>
            {pending ? "Считаем" : "Пересчитать"}
          </Button>
          {exportBlocked ? (
            <>
              <Button variant="graphite" disabled title={exportBlocked}>
                Скачать Excel
              </Button>
              <Button variant="graphite" disabled title={exportBlocked}>
                Скачать CSV
              </Button>
            </>
          ) : (
            <>
              <a className={buttonClasses("graphite")} href={`${API_URL}/api/v1/analyses/${analysis.id}/export?format=xlsx`}>
                Скачать Excel
              </a>
              <a className={buttonClasses("graphite")} href={`${API_URL}/api/v1/analyses/${analysis.id}/export?format=csv`}>
                Скачать CSV
              </a>
            </>
          )}
        </div>
      </div>

      {exportBlocked && (
        <Text variant="small" tone="slate">
          {exportBlocked}
        </Text>
      )}

      {!analysis.isCurrent && (
        <Card variant="cloud">
          <Text tone="charcoal">Данные изменились после этого расчёта. Нажмите «Пересчитать» — новая версия проходит проверку заново.</Text>
        </Card>
      )}

      <Insights analysis={analysis} />

      {showTables && analysis.output.tables.map((t) => <ResultTable key={t.title} table={t} metrics={metrics} />)}

      {(analysis.output.warnings.length > 0 || analysis.output.assumptions.length > 0) && (
        <div className="grid gap-16 md:grid-cols-2">
          {analysis.output.warnings.length > 0 && <NoteList title="Предупреждения" items={analysis.output.warnings} />}
          {analysis.output.assumptions.length > 0 && <NoteList title="Допущения" items={analysis.output.assumptions} />}
        </div>
      )}

      <Review analysis={analysis} pending={pending} act={act} />
      <FormErrors messages={errors} />
    </div>
  );
}

/** Выводы ИИ. Пока результат не подтверждён, блок помечен как черновик и обведён пунктиром (раздел 12) */
function Insights({ analysis }: { analysis: Analysis }) {
  const explanation = analysis.explanation;
  if (!explanation) return null;
  const confirmed = analysis.status === "approved";
  const kinds = Object.keys(explanation.kindTitles);

  return (
    <section
      className={cn("flex flex-col gap-16 rounded-2xl p-16", confirmed ? "border border-steel bg-paper" : "border border-dashed border-slate bg-paper")}
    >
      <div className="flex flex-wrap items-baseline justify-between gap-8">
        <Text variant="body-large">Выводы ИИ</Text>
        <Text as="span" variant="small" tone="slate">
          {confirmed ? "проверены специалистом" : "черновик, ещё не проверен человеком"}
        </Text>
      </div>

      {explanation.failure && <Text tone="slate">{explanation.failure}</Text>}

      {kinds.map((kind) => {
        const items = explanation.insights.filter((i) => i.kind === kind);
        if (items.length === 0) return null;
        return (
          <div key={kind} className="flex flex-col gap-8">
            <Text variant="small" tone="slate">
              {explanation.kindTitles[kind]}
            </Text>
            <ul className="flex flex-col gap-12">
              {items.map((item) => (
                <li key={item.text} className="flex flex-col gap-4">
                  <Text tone="ink">{item.text}</Text>
                  <Text as="span" variant="small" tone="slate" className="font-mono">
                    по данным: {item.refs.map((r) => explanation.refTitles[r] ?? r).join(", ")}
                  </Text>
                </li>
              ))}
            </ul>
          </div>
        );
      })}
    </section>
  );
}

function NoteList({ title, items }: { title: string; items: string[] }) {
  return (
    <div className="flex flex-col gap-8">
      <Text variant="small" tone="slate">
        {title}
      </Text>
      <ul className="flex flex-col gap-4">
        {items.map((item) => (
          <li key={item}>
            <Text tone="charcoal">{item}</Text>
          </li>
        ))}
      </ul>
    </div>
  );
}

/** Таблица результата. Числа-метрики кликабельны: показывают формулу и входы */
export function ResultTable({ table, metrics }: { table: AnalysisTable; metrics: Map<string, Metric> }) {
  const [open, setOpen] = useState<Metric | null>(null);
  return (
    <div className="flex flex-col gap-8">
      <Text variant="small" tone="slate">
        {table.title}
      </Text>
      <div className="overflow-x-auto rounded-2xl border border-steel">
        <table className="w-full border-collapse text-body-compact">
          <thead>
            <tr className="bg-cloud text-left text-slate">
              {table.columns.map((c) => (
                <th key={c} scope="col" className="px-12 py-8 font-regular whitespace-nowrap">
                  {c}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {table.rows.map((row, i) => (
              <tr key={i} className="border-t border-steel">
                {row.map((cell, j) => (
                  <td key={j} className={cn("px-12 py-8 align-top", cell.text === null && "tabular-nums")}>
                    <CellValue cell={cell} metrics={metrics} onOpen={setOpen} />
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {open && <MetricDetails metric={open} onClose={() => setOpen(null)} />}
    </div>
  );
}

function CellValue({ cell, metrics, onOpen }: { cell: AnalysisCell; metrics: Map<string, Metric>; onOpen: (m: Metric) => void }) {
  if (cell.metricId) {
    const metric = metrics.get(cell.metricId);
    if (!metric) return <span className="text-slate">нет данных</span>;
    return (
      <button
        type="button"
        onClick={() => onOpen(metric)}
        className="text-ink tabular-nums underline decoration-steel underline-offset-4 transition-colors duration-150 ease-standard hover:decoration-ink"
        title="Как посчитано"
      >
        {metricText(metric)}
      </button>
    );
  }

  if (cell.number !== null) return <span className="text-ink">{numberText(cell.number)}</span>;
  return <span className={cell.text === "нет данных" ? "text-slate" : "text-charcoal"}>{cell.text}</span>;
}

/** Расчёт конкретной цифры: формула, входы с источниками, предупреждения (HR-5.1.7) */
export function MetricDetails({ metric, onClose }: { metric: Metric; onClose: () => void }) {
  return (
    <Card variant="cloud" className="flex flex-col gap-8">
      <div className="flex items-start justify-between gap-16">
        <div className="flex flex-col gap-4">
          <Text variant="body-large" className="tabular-nums">
            {metricText(metric)}
          </Text>
          <Text as="span" className="font-mono text-technical-label text-charcoal">
            {metric.formula}
          </Text>
        </div>
        <Button variant="graphite" onClick={onClose}>
          Закрыть
        </Button>
      </div>
      <ul className="flex flex-col gap-4">
        {metric.inputs.map((input) => (
          <li key={`${input.name}-${input.source}`} className="flex flex-wrap gap-x-8">
            <Text as="span">{input.name}</Text>
            <Text as="span" className="tabular-nums">
              {input.value === null ? "нет данных" : numberText(input.value)}
            </Text>
            <Text as="span" variant="small" tone="slate" className="font-mono">
              {input.source}
            </Text>
          </li>
        ))}
      </ul>
      {metric.warnings.map((w) => (
        <Text key={w} variant="small" tone="slate">
          {w}
        </Text>
      ))}
    </Card>
  );
}

type ReviewProps = {
  analysis: Analysis;
  pending: boolean;
  act: (action: () => Promise<Analysis>, fallback: string) => Promise<void>;
};

/** Проверка человеком (5.1): на проверку → чек-лист → подтвердить или вернуть с комментарием */
function Review({ analysis, pending, act }: ReviewProps) {
  const [checklist, setChecklist] = useState<ReviewChecklist>(emptyChecklist);
  const [comment, setComment] = useState("");
  const complete = checklistItems.every((i) => checklist[i.key]);

  if (analysis.status === "approved" && analysis.approval) {
    const a = analysis.approval;
    return (
      <Text variant="small" tone="slate">
        Подтвердил {a.userName} {new Date(a.approvedAt).toLocaleString("ru-RU", { dateStyle: "short", timeStyle: "short" })}, версия {a.version}
        {a.comment ? ` · ${a.comment}` : ""}
      </Text>
    );
  }

  if (analysis.status === "draft" || analysis.status === "needsFix") {
    return (
      <div className="flex flex-col gap-8">
        {analysis.status === "needsFix" && analysis.reviewComment && (
          <Text tone="charcoal">Что исправить: {analysis.reviewComment}. Исправьте данные и нажмите «Пересчитать»</Text>
        )}
        {analysis.status === "draft" && (
          <div>
            <Button
              variant="aqua"
              disabled={pending || !analysis.isCurrent}
              title={analysis.isCurrent ? undefined : "Сначала пересчитайте: данные изменились"}
              onClick={() => void act(() => apiPost<Analysis>(`/api/v1/analyses/${analysis.id}/submit-review`), "Не удалось отправить на проверку")}
            >
              Отправить на проверку
            </Button>
          </div>
        )}
      </div>
    );
  }

  return (
    <Card variant="cloud" className="flex flex-col gap-16">
      <Text variant="body-large">Проверка специалистом</Text>
      <fieldset className="flex flex-col gap-8">
        <legend className="sr-only">Чек-лист</legend>
        {checklistItems.map((item) => (
          <label key={item.key} className="flex items-center gap-8 text-body text-ink">
            <input
              type="checkbox"
              className="size-16 accent-ink"
              checked={checklist[item.key]}
              onChange={(e) => setChecklist({ ...checklist, [item.key]: e.target.checked })}
            />
            {item.label}
          </label>
        ))}
      </fieldset>
      <TextAreaField
        label="Комментарий"
        hint="Обязателен, если возвращаете на исправление"
        rows={2}
        maxLength={1000}
        value={comment}
        onChange={(e) => setComment(e.target.value)}
      />
      <div className="flex flex-wrap gap-8">
        <Button
          variant="aqua"
          disabled={pending || !complete}
          title={complete ? undefined : "Отметьте все пять пунктов"}
          onClick={() =>
            void act(
              () => apiPost<Analysis>(`/api/v1/analyses/${analysis.id}/approve`, { checklist, comment: comment.trim() || null }),
              "Не удалось подтвердить",
            )
          }
        >
          Подтвердить
        </Button>
        <Button
          variant="graphite"
          disabled={pending || comment.trim().length === 0}
          title={comment.trim().length === 0 ? "Напишите, что исправить" : undefined}
          onClick={() =>
            void act(() => apiPost<Analysis>(`/api/v1/analyses/${analysis.id}/request-changes`, { comment: comment.trim() }), "Не удалось вернуть на исправление")
          }
        >
          Вернуть на исправление
        </Button>
      </div>
    </Card>
  );
}
