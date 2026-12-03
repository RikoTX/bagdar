import { Text } from "@/components/ui";
import { metricText, numberText, type AnalysisCell, type AnalysisTable, type Metric } from "@/lib/analysis";
import { cn } from "@/lib/cn";

type ResultTableProps = {
  table: AnalysisTable;
  metrics: Map<string, Metric>;
  /** Клик по цифре-метрике: id метрики и подпись строки */
  onOpen: (metricId: string, title: string | null) => void;
};

/** Таблица результата. Числа-метрики кликабельны и открывают расчёт (HR-5.1.7) */
export function ResultTable({ table, metrics, onOpen }: ResultTableProps) {
  return (
    <div className="flex flex-col gap-8">
      <Text variant="small" tone="slate">
        {table.title}
      </Text>
      <div className="overflow-x-auto rounded-2xl border border-steel bg-paper">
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
            {table.rows.map((row, i) => {
              const rowTitle = row[0]?.text ?? null;
              return (
                <tr key={i} className="border-t border-steel">
                  {row.map((cell, j) => (
                    <td key={j} className={cn("px-12 py-8 align-top", cell.text === null && "tabular-nums")}>
                      <CellValue
                        cell={cell}
                        metrics={metrics}
                        onOpen={(id) => onOpen(id, [rowTitle, table.columns[j]].filter(Boolean).join(" · ") || null)}
                      />
                    </td>
                  ))}
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </div>
  );
}

function CellValue({ cell, metrics, onOpen }: { cell: AnalysisCell; metrics: Map<string, Metric>; onOpen: (metricId: string) => void }) {
  if (cell.metricId) {
    const metric = metrics.get(cell.metricId);
    if (!metric) return <span className="text-slate">нет данных</span>;
    return <MetricButton metric={metric} onClick={() => onOpen(metric.id)} />;
  }

  if (cell.number !== null) return <span className="text-ink">{numberText(cell.number)}</span>;
  return <span className={cell.text === "нет данных" ? "text-slate" : "text-charcoal"}>{cell.text}</span>;
}

/** Цифра метрики-кнопка: подчёркнута, по клику открывает расчёт */
export function MetricButton({ metric, onClick }: { metric: Metric; onClick: () => void }) {
  return (
    <button
      type="button"
      onClick={onClick}
      className={cn(
        "tabular-nums underline decoration-steel underline-offset-4 transition-colors duration-150 ease-standard hover:decoration-ink",
        metric.displayValue === null ? "text-slate" : "text-ink",
      )}
      title="Как посчитано"
    >
      {metricText(metric)}
    </button>
  );
}
