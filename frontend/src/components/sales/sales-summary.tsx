"use client";

import { useEffect, useState } from "react";
import { ButtonLink, Card, Heading, Text } from "@/components/ui";
import { ApiError, apiGet } from "@/lib/api";
import { cn } from "@/lib/cn";
import { ChannelsChart, DailyRevenueChart } from "./sales-charts";
import { formatDate, formatMetric, formatMoney, formatNumber, type Kpi, type SalesSummary } from "@/lib/sales";

const periods = [
  { days: 7, label: "7 дней" },
  { days: 30, label: "30 дней" },
  { days: 90, label: "90 дней" },
  { days: 365, label: "Год" },
];

/** Доли (маржа, повторные) сравниваются в процентных пунктах, остальное — в процентах. */
const pointKpis = new Set(["gross_margin", "repeat_share"]);

type Props = {
  /** Ссылка на загрузку продаж в пустом состоянии. Нет — кнопку не показываем. */
  uploadHref?: string;
  /** Меняется после загрузки файла — сводка перечитывается. */
  refreshKey?: number;
};

/** Сводка продаж (FR-505): KPI с изменением к прошлому периоду, клик по цифре, выручка по дням, товары и каналы. */
export function SalesSummaryView({ uploadHref, refreshKey = 0 }: Props) {
  const [days, setDays] = useState(30);
  const [summary, setSummary] = useState<SalesSummary | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [selected, setSelected] = useState<string | null>(null);

  useEffect(() => {
    let active = true;
    apiGet<SalesSummary>(`/api/v1/datasets/summary?days=${days}`)
      .then((data) => {
        if (!active) return;
        setSummary(data);
        setError(null);
      })
      .catch((e: unknown) => {
        if (!active) return;
        setError(
          e instanceof ApiError && e.code === "forbidden_role"
            ? "Сводка продаж доступна предпринимателю, маркетологу и таргетологу"
            : "Не удалось загрузить сводку продаж",
        );
      });
    return () => {
      active = false;
    };
  }, [days, refreshKey]);

  if (error) {
    return (
      <div role="alert">
        <Text tone="danger">{error}</Text>
      </div>
    );
  }

  if (!summary) {
    return <Text tone="slate">Считаем продажи</Text>;
  }

  if (!summary.hasData || !summary.period || !summary.previousPeriod) {
    return (
      <Card variant="cloud" className="flex flex-col gap-16">
        <div className="flex flex-col gap-4">
          <Text variant="body-large">Продаж пока нет</Text>
          <Text tone="slate">
            Загрузите выгрузку заказов из Kaspi, 1С, МойСклад или свою таблицу — здесь появятся выручка, средний чек, прибыль, лучшие
            товары и каналы.
          </Text>
        </div>
        {uploadHref && (
          <div>
            <ButtonLink variant="aqua" href={uploadHref}>
              Загрузить продажи
            </ButtonLink>
          </div>
        )}
      </Card>
    );
  }

  const { period, previousPeriod } = summary;
  const selectedKpi = summary.kpis.find((k) => k.id === selected) ?? null;

  return (
    <section className="flex flex-col gap-16" aria-label="Сводка продаж">
      <div className="flex flex-col gap-12 sm:flex-row sm:items-end sm:justify-between">
        <div className="flex flex-col gap-4">
          <Heading level="feature" as="h2">
            Продажи
          </Heading>
          <Text variant="small" tone="slate">
            {formatDate(period.start)}–{formatDate(period.end)} · сравнение с {formatDate(previousPeriod.start)}–
            {formatDate(previousPeriod.end)}. Период заканчивается последней датой в загруженных данных.
          </Text>
        </div>
        <div className="flex gap-4 rounded-xl bg-cloud p-4" role="group" aria-label="Период">
          {periods.map((p) => (
            <button
              key={p.days}
              type="button"
              aria-pressed={days === p.days}
              onClick={() => setDays(p.days)}
              className={cn(
                "whitespace-nowrap rounded-lg px-12 py-8 text-small transition duration-150 ease-standard",
                days === p.days ? "bg-paper text-ink shadow-subtle" : "text-slate hover:text-ink",
              )}
            >
              {p.label}
            </button>
          ))}
        </div>
      </div>

      <div className="grid gap-12 sm:grid-cols-2 lg:grid-cols-3">
        {summary.kpis.map((kpi) => (
          <KpiCard key={kpi.id} kpi={kpi} active={kpi.id === selected} onSelect={() => setSelected(kpi.id === selected ? null : kpi.id)} />
        ))}
      </div>

      {selectedKpi ? (
        <Explanation kpi={selectedKpi} />
      ) : (
        <Text variant="small" tone="slate">
          Нажмите на показатель, чтобы увидеть формулу и откуда взяты цифры.
        </Text>
      )}

      <DailyRevenueChart daily={summary.daily} />

      <div className="grid gap-16 lg:grid-cols-2">
        <TopProducts summary={summary} />
        <ChannelsChart channels={summary.channels} />
      </div>

      {summary.decliningProducts.length > 0 && <Declining summary={summary} />}
    </section>
  );
}

function changeText(kpi: Kpi) {
  const value = kpi.change.displayValue;
  if (value === null) return { text: kpi.change.emptyLabel ?? "нет данных", tone: "slate" as const };
  const unit = pointKpis.has(kpi.id) ? " п.п." : "%";
  const sign = value > 0 ? "▲ +" : value < 0 ? "▼ " : "";
  return { text: `${sign}${formatNumber(value)}${unit} к прошлому периоду`, tone: value < 0 ? ("danger" as const) : ("ink" as const) };
}

function KpiCard({ kpi, active, onSelect }: { kpi: Kpi; active: boolean; onSelect: () => void }) {
  const change = changeText(kpi);
  return (
    <button
      type="button"
      onClick={onSelect}
      aria-expanded={active}
      className={cn(
        "flex flex-col gap-8 rounded-2xl border bg-paper p-16 text-left transition duration-150 ease-standard hover:border-ink",
        active ? "border-ink" : "border-steel",
      )}
    >
      <Text variant="small" tone="slate">
        {kpi.title}
      </Text>
      <span className={cn("font-display text-feature-heading", kpi.current.displayValue === null ? "text-slate" : "text-ink")}>
        {formatMetric(kpi.current)}
      </span>
      <Text variant="small" tone={change.tone}>
        {change.text}
      </Text>
    </button>
  );
}

function Explanation({ kpi }: { kpi: Kpi }) {
  return (
    <Card variant="cloud" className="flex flex-col gap-12" aria-live="polite">
      <div className="flex flex-col gap-4">
        <Text variant="body-large">{kpi.title}: как посчитано</Text>
        <p className="font-mono text-technical-label text-charcoal">{kpi.current.formula}</p>
      </div>
      <ul className="flex flex-col gap-8">
        {kpi.current.inputs.map((input) => (
          <li key={input.name} className="flex flex-col">
            <Text variant="small">
              {input.name}: {input.value === null ? "нет данных" : formatNumber(input.value)}
            </Text>
            <Text variant="small" tone="slate">
              Источник: {input.source}
            </Text>
          </li>
        ))}
      </ul>
      <Text variant="small" tone="slate">
        Прошлый период: {formatMetric(kpi.previous)}. {kpi.change.formula}.
      </Text>
      {kpi.current.warnings.map((w) => (
        <Text key={w} variant="small" tone="danger">
          {w}
        </Text>
      ))}
    </Card>
  );
}

function productLabel(p: { name: string; variant: string | null }) {
  return p.variant ? `${p.name} · ${p.variant}` : p.name;
}

function TopProducts({ summary }: { summary: SalesSummary }) {
  return (
    <Card variant="paper" className="flex flex-col gap-12">
      <Text variant="small" tone="slate">
        Лучшие товары по выручке
      </Text>
      {summary.topProducts.length === 0 ? (
        <Text tone="slate">За период продаж нет</Text>
      ) : (
        <ul className="flex flex-col divide-y divide-steel">
          {summary.topProducts.map((p) => (
            <li key={productLabel(p)} className="flex items-baseline justify-between gap-12 py-8">
              <div className="flex min-w-0 flex-col">
                <Text>{productLabel(p)}</Text>
                <Text variant="small" tone="slate">
                  {formatNumber(p.units)} шт{p.profit !== null && ` · прибыль ${formatMoney(p.profit)}`}
                </Text>
              </div>
              <div className="flex shrink-0 flex-col items-end">
                <span className="whitespace-nowrap text-body tabular-nums text-ink">{formatMoney(p.revenue)}</span>
                {p.changePercent !== null && (
                  <Text variant="small" tone={p.changePercent < 0 ? "danger" : "slate"}>
                    {p.changePercent > 0 ? "+" : ""}
                    {formatNumber(p.changePercent)}%
                  </Text>
                )}
              </div>
            </li>
          ))}
        </ul>
      )}
    </Card>
  );
}

function Declining({ summary }: { summary: SalesSummary }) {
  return (
    <Card variant="paper" className="flex flex-col gap-12">
      <div className="flex flex-col gap-4">
        <Text variant="body-large">Продажи упали</Text>
        <Text variant="small" tone="slate">
          Товары, у которых выручка упала больше чем на 30% к прошлому периоду
        </Text>
      </div>
      <ul className="flex flex-col divide-y divide-steel">
        {summary.decliningProducts.map((p) => (
          <li key={productLabel(p)} className="flex items-baseline justify-between gap-12 py-8">
            <Text>{productLabel(p)}</Text>
            <span className="whitespace-nowrap text-small tabular-nums text-charcoal">
              {formatMoney(p.previousRevenue)} → {formatMoney(p.revenue)}
              {p.changePercent !== null && <span className="text-danger"> · {formatNumber(p.changePercent)}%</span>}
            </span>
          </li>
        ))}
      </ul>
    </Card>
  );
}
