"use client";

import { useState } from "react";
import { MetricDetails } from "@/components/analysis/analysis-panel";
import { Card, Text } from "@/components/ui";
import type { CpaRow, CpaTableData } from "@/lib/reports";
import { formatMetric, formatMoney, formatNumber, type Metric } from "@/lib/sales";

const columns = [
  { key: "cpl", label: "CPL" },
  { key: "cpa", label: "CPA" },
  { key: "conversion", label: "Конверсия" },
  { key: "resultAfterMarketing", label: "Итог после маркетинга" },
  { key: "romi", label: "ROMI" },
] as const;

/** Таблица CPA со строкой «Итого» (FR-1203). Клик по расчётной цифре — формула и откуда числа. */
export function CpaTable({ table }: { table: CpaTableData }) {
  const [open, setOpen] = useState<Metric | null>(null);

  function row(r: CpaRow, key: string, strong = false) {
    return (
      <tr key={key} className={strong ? "border-t border-ink" : "border-t border-steel"}>
        <td className="px-12 py-8">
          {r.codeWord ?? r.title}
          {r.codeWord && <div className="text-small text-slate">{r.title}</div>}
        </td>
        <td className="px-12 py-8 whitespace-nowrap text-right tabular-nums">{formatMoney(r.spend)}</td>
        <td className="px-12 py-8 text-right tabular-nums">{formatNumber(r.leads)}</td>
        <td className="px-12 py-8 text-right tabular-nums">{formatNumber(r.sales)}</td>
        <td className="px-12 py-8 whitespace-nowrap text-right tabular-nums">{formatMoney(r.revenue)}</td>
        {columns.map((c) => (
          <td key={c.key} className="px-12 py-8 whitespace-nowrap text-right tabular-nums">
            <button
              type="button"
              title="Как посчитано"
              className="tabular-nums underline decoration-steel underline-offset-4 hover:decoration-ink"
              onClick={() => setOpen(r[c.key])}
            >
              {formatMetric(r[c.key])}
            </button>
          </td>
        ))}
      </tr>
    );
  }

  return (
    <div className="flex flex-col gap-8">
      <Card variant="paper" padding="none" className="overflow-hidden border border-steel">
        <div className="overflow-x-auto">
          <table className="w-full border-collapse text-left">
            <thead className="bg-cloud">
              <tr className="text-small text-slate">
                <th className="px-12 py-8 font-regular">Публикация</th>
                {["Расходы", "Заявки", "Продажи", "Выручка", ...columns.map((c) => c.label)].map((label) => (
                  <th key={label} className="px-12 py-8 text-right font-regular">
                    {label}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody className="text-body-compact text-ink">
              {table.rows.map((r) => row(r, r.postId ?? r.title))}
              {row(table.total, "total", true)}
            </tbody>
          </table>
        </div>
      </Card>
      {open && <MetricDetails metric={open} onClose={() => setOpen(null)} />}
      {table.warnings.map((w) => (
        <Text key={w} variant="small" tone="slate">
          {w}
        </Text>
      ))}
    </div>
  );
}
