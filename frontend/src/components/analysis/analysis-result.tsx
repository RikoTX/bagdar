"use client";

import { useState, type ReactNode } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, Text, buttonClasses } from "@/components/ui";
import { API_URL } from "@/lib/api";
import { analysisErrorText, statusLabel, type Analysis, type AnalysisSource, type Metric } from "@/lib/analysis";
import { cn } from "@/lib/cn";
import { AnalysisReview } from "./analysis-review";
import { MetricDialog } from "./metric-dialog";
import { MetricButton, ResultTable } from "./result-table";

type AnalysisResultProps = {
  analysis: Analysis;
  onChange: (analysis: Analysis) => void;
  /** Показывать таблицы результата (если их нет на экране выше) */
  showTables?: boolean;
  /** Действия экрана рядом со скачиванием: «Пересчитать» или ссылка на инструмент */
  actions?: ReactNode;
};

/**
 * Экран результата анализа (раздел 12, SCR-06): статус и пометка «Черновик» до подтверждения,
 * выводы ИИ, таблицы с кликом по цифре, предупреждения, допущения, исходные данные,
 * проверка с чек-листом и «Скачать» только после подтверждения
 */
export function AnalysisResult({ analysis, onChange, showTables, actions }: AnalysisResultProps) {
  const [errors, setErrors] = useState<string[]>([]);
  const [pending, setPending] = useState(false);
  const [open, setOpen] = useState<{ id: string; title: string | null } | null>(null);

  async function act(action: () => Promise<Analysis>, fallback: string) {
    setPending(true);
    setErrors([]);
    try {
      onChange(await action());
    } catch (e) {
      setErrors(analysisErrorText(e, fallback));
    } finally {
      setPending(false);
    }
  }

  const metrics = new Map(analysis.output.metrics.map((m) => [m.id, m]));
  const exportBlocked =
    analysis.status !== "approved"
      ? "Скачать можно после проверки специалистом"
      : !analysis.isCurrent
        ? "Данные изменились после подтверждения: пересчитайте и проверьте новую версию"
        : null;

  return (
    <div className="flex flex-col gap-16">
      <div className="flex flex-wrap items-center gap-12">
        {analysis.isDraft && <span className="rounded-lg border border-dashed border-slate bg-paper px-8 py-4 text-small text-ink">Черновик</span>}
        {analysis.status !== "draft" && (
          <span
            className={cn(
              "rounded-lg px-8 py-4 text-small",
              analysis.status === "approved" ? "bg-aqua-relay text-ink" : "border border-steel bg-cloud text-charcoal",
            )}
          >
            {statusLabel[analysis.status]}
          </span>
        )}
        <Text as="span" variant="small" tone="slate" className="font-mono tabular-nums">
          версия {analysis.version} · {new Date(analysis.createdAt).toLocaleString("ru-RU", { dateStyle: "short", timeStyle: "short" })}
        </Text>
        <div className="ml-auto flex flex-wrap gap-8">
          {actions}
          {exportBlocked ? (
            <>
              <Button variant="graphite" disabled>
                Скачать Excel
              </Button>
              <Button variant="graphite" disabled>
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

      {!analysis.isCurrent && analysis.status !== "approved" && (
        <Text tone="charcoal">Данные изменились после этого расчёта или есть более новая версия. Пересчитайте анализ: новая версия проходит проверку заново</Text>
      )}

      <div
        className={cn(
          "relative flex flex-col gap-16 overflow-hidden rounded-2xl p-16",
          analysis.isDraft ? "border border-dashed border-slate" : "border border-steel",
        )}
      >
        {analysis.isDraft && (
          <div aria-hidden className="pointer-events-none absolute inset-0 z-10 flex items-center justify-center select-none">
            <span className="-rotate-12 font-display text-display-hero text-ink/10">Черновик</span>
          </div>
        )}

        <Insights analysis={analysis} metrics={metrics} onOpen={(id, title) => setOpen({ id, title })} />

        {showTables &&
          analysis.output.tables.map((t) => (
            <ResultTable key={t.title} table={t} metrics={metrics} onOpen={(id, title) => setOpen({ id, title })} />
          ))}

        {(analysis.output.warnings.length > 0 || analysis.output.assumptions.length > 0) && (
          <div className="grid gap-16 md:grid-cols-2">
            {analysis.output.warnings.length > 0 && <NoteList title="Предупреждения" items={analysis.output.warnings} />}
            {analysis.output.assumptions.length > 0 && <NoteList title="Допущения" items={analysis.output.assumptions} />}
          </div>
        )}

        <SourceData sources={analysis.sources} parameters={analysis.parameters} formulaVersion={analysis.formulaVersion} />
      </div>

      <AnalysisReview key={`${analysis.id}-${analysis.status}`} analysis={analysis} pending={pending} act={act} />
      <FormErrors messages={errors} />

      {open && <MetricDialog analysisId={analysis.id} metricId={open.id} title={open.title} onClose={() => setOpen(null)} />}
    </div>
  );
}

type InsightsProps = {
  analysis: Analysis;
  metrics: Map<string, Metric>;
  onOpen: (metricId: string, title: string | null) => void;
};

/** Выводы ИИ. Пока результат не подтверждён, блок помечен как черновик и обведён пунктиром (раздел 12) */
function Insights({ analysis, metrics, onOpen }: InsightsProps) {
  const explanation = analysis.explanation;
  if (!explanation) return null;
  const confirmed = analysis.status === "approved";
  const kinds = Object.keys(explanation.kindTitles);

  return (
    <section
      className={cn("flex flex-col gap-16 rounded-2xl p-16", confirmed ? "border border-steel bg-paper" : "border border-dashed border-slate bg-cloud")}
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
                  <Text tone={confirmed ? "ink" : "charcoal"}>{item.text}</Text>
                  {item.refs.some(isQuote) && (
                    <ul className="flex flex-col gap-4 border-l border-steel pl-12">
                      {item.refs.filter(isQuote).map((r) => (
                        <li key={r}>
                          <Text variant="small" tone="slate">
                            {explanation.refTitles[r] ?? r}
                          </Text>
                        </li>
                      ))}
                    </ul>
                  )}
                  {item.refs.some((r) => !isQuote(r)) && (
                    <p className="flex flex-wrap items-baseline gap-x-8 gap-y-4 font-mono text-small text-slate">
                      <span>по данным:</span>
                      {item.refs
                        .filter((r) => !isQuote(r))
                        .map((r) => {
                          const title = explanation.refTitles[r] ?? r;
                          const metric = metrics.get(r);
                          if (!metric) return <span key={r}>{title}</span>;
                          return (
                            <span key={r} className="flex items-baseline gap-4">
                              {title}
                              <MetricButton metric={metric} onClick={() => onOpen(r, title)} />
                            </span>
                          );
                        })}
                    </p>
                  )}
                </li>
              ))}
            </ul>
          </div>
        );
      })}
    </section>
  );
}

/** Ссылка вывода на цитату клиента (FR-901): показывается текстом цитаты, а не подписью */
function isQuote(ref: string) {
  return ref.startsWith("quote.");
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

type SourceDataProps = {
  sources: AnalysisSource[];
  parameters: Record<string, unknown>;
  formulaVersion: string;
};

/** Исходные данные рядом с результатом (HR-5.1.7): откуда взяты данные и с какими параметрами считали */
function SourceData({ sources, parameters, formulaVersion }: SourceDataProps) {
  const entries = Object.entries(parameters ?? {}).filter(([, v]) => v !== null && v !== undefined && v !== "");
  return (
    <details className="group flex flex-col gap-8">
      <summary className="cursor-pointer text-small text-slate transition-colors duration-150 ease-standard hover:text-ink">
        Исходные данные и параметры
      </summary>
      <div className="mt-8 grid gap-16 md:grid-cols-2">
        <div className="flex flex-col gap-4">
          <Text variant="small" tone="slate">
            Источники
          </Text>
          {sources.length === 0 ? (
            <Text tone="slate">Источники не записаны</Text>
          ) : (
            <ul className="flex flex-col gap-4">
              {sources.map((s, i) => (
                <li key={`${s.type}-${s.id ?? i}`}>
                  <Text tone="charcoal">{s.description}</Text>
                </li>
              ))}
            </ul>
          )}
        </div>
        <div className="flex flex-col gap-4">
          <Text variant="small" tone="slate">
            Параметры расчёта
          </Text>
          {entries.length === 0 ? (
            <Text tone="slate">Без параметров</Text>
          ) : (
            <ul className="flex flex-col gap-4">
              {entries.map(([key, value]) => (
                <li key={key} className="flex flex-wrap gap-x-8 font-mono text-technical-label">
                  <span className="text-slate">{key}</span>
                  <span className="text-charcoal">{typeof value === "object" ? JSON.stringify(value) : String(value)}</span>
                </li>
              ))}
            </ul>
          )}
          <Text as="span" variant="small" tone="slate" className="font-mono">
            версия формул {formulaVersion}
          </Text>
        </div>
      </div>
    </details>
  );
}
