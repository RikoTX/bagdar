"use client";

import { Button, Card, Text } from "@/components/ui";
import { metricText, numberText, type Metric } from "@/lib/analysis";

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
