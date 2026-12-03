"use client";

import { useEffect, useRef, useState } from "react";
import { Button, Text } from "@/components/ui";
import { apiGet } from "@/lib/api";
import { analysisErrorText, metricText, numberText, type Metric } from "@/lib/analysis";

type MetricDialogProps = {
  analysisId: string;
  metricId: string;
  /** Подпись цифры, если она известна экрану: строка таблицы или ссылка вывода ИИ */
  title: string | null;
  onClose: () => void;
};

/**
 * Клик по цифре (HR-5.1.7): расчёт берётся с сервера, GET /analyses/{id}/explain/{metricId}.
 * Показывает значение, формулу, входные данные с источниками и предупреждения
 */
export function MetricDialog({ analysisId, metricId, title, onClose }: MetricDialogProps) {
  const ref = useRef<HTMLDialogElement>(null);
  const [metric, setMetric] = useState<Metric | null>(null);
  const [errors, setErrors] = useState<string[]>([]);

  useEffect(() => {
    ref.current?.showModal();
  }, []);

  useEffect(() => {
    let active = true;
    apiGet<Metric>(`/api/v1/analyses/${analysisId}/explain/${encodeURIComponent(metricId)}`)
      .then((data) => {
        if (active) setMetric(data);
      })
      .catch((e: unknown) => {
        if (active) setErrors(analysisErrorText(e, "Не удалось загрузить расчёт"));
      });
    return () => {
      active = false;
    };
  }, [analysisId, metricId]);

  return (
    <dialog
      ref={ref}
      onClose={onClose}
      aria-label="Как посчитано"
      className="m-auto w-full max-w-lg rounded-2xl border border-steel bg-paper p-0 text-ink shadow-card-white backdrop:bg-ink/40"
    >
      <div className="flex flex-col gap-16 p-16">
        <div className="flex items-start justify-between gap-16">
          <div className="flex flex-col gap-4">
            <Text variant="small" tone="slate">
              {title ?? "Как посчитано"}
            </Text>
            {metric && (
              <Text variant="body-large" className="tabular-nums">
                {metricText(metric)}
              </Text>
            )}
          </div>
          <Button variant="graphite" onClick={() => ref.current?.close()}>
            Закрыть
          </Button>
        </div>

        {!metric && errors.length === 0 && <Text tone="slate">Загружаем расчёт</Text>}
        {errors.map((e) => (
          <Text key={e} variant="small" tone="danger">
            {e}
          </Text>
        ))}

        {metric && (
          <>
            <div className="flex flex-col gap-4">
              <Text variant="small" tone="slate">
                Формула
              </Text>
              <Text as="span" className="font-mono text-technical-label text-charcoal">
                {metric.formula}
              </Text>
            </div>
            {metric.inputs.length > 0 && (
              <div className="flex flex-col gap-4">
                <Text variant="small" tone="slate">
                  Исходные данные
                </Text>
                <ul className="flex flex-col gap-4">
                  {metric.inputs.map((input) => (
                    <li key={`${input.name}-${input.source}`} className="flex flex-wrap items-baseline gap-x-8">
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
              </div>
            )}
            {metric.warnings.length > 0 && (
              <div className="flex flex-col gap-4">
                <Text variant="small" tone="slate">
                  Предупреждения
                </Text>
                {metric.warnings.map((w) => (
                  <Text key={w} tone="charcoal">
                    {w}
                  </Text>
                ))}
              </div>
            )}
          </>
        )}
      </div>
    </dialog>
  );
}
