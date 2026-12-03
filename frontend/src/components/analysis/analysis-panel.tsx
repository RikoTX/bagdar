"use client";

import { useEffect, useState, type ReactNode } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, Card, Text } from "@/components/ui";
import { apiGet, apiPost } from "@/lib/api";
import { analysisErrorText, type Analysis, type AnalysisTool } from "@/lib/analysis";
import { AnalysisResult } from "./analysis-result";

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
  /** Почему запуск сейчас невозможен (например, параметры заполнены не полностью); null — можно */
  blocked?: string | null;
};

/** Последний результат инструмента с запуском и пересчётом. Сам результат и его проверка — AnalysisResult */
export function AnalysisPanel({ tool, runLabel, parameters, showTables, dataVersion, emptyHint, blocked = null }: AnalysisPanelProps) {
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

  async function run() {
    setPending(true);
    setErrors([]);
    try {
      setAnalysis(await apiPost<Analysis>("/api/v1/analyses", { tool, parameters: parameters ?? {}, previousId: analysis?.id ?? null }));
    } catch (e) {
      setErrors(analysisErrorText(e, "Не удалось запустить анализ"));
    } finally {
      setPending(false);
    }
  }

  if (analysis === undefined) {
    return errors.length > 0 ? <FormErrors messages={errors} /> : <Text tone="slate">Загружаем анализ</Text>;
  }

  if (analysis === null) {
    return (
      <Card variant="cloud" className="flex flex-col gap-16">
        <Text tone="slate">{emptyHint}</Text>
        <div>
          <Button variant="aqua" onClick={() => void run()} disabled={pending || blocked !== null}>
            {pending ? "Считаем и пишем выводы" : runLabel}
          </Button>
        </div>
        {blocked && (
          <Text variant="small" tone="slate">
            {blocked}
          </Text>
        )}
        <FormErrors messages={errors} />
      </Card>
    );
  }

  return (
    <div className="flex flex-col gap-8">
      <AnalysisResult
        analysis={analysis}
        onChange={setAnalysis}
        showTables={showTables}
        actions={
          <Button variant="graphite" onClick={() => void run()} disabled={pending || blocked !== null}>
            {pending ? "Считаем" : "Пересчитать"}
          </Button>
        }
      />
      {blocked && (
        <Text variant="small" tone="slate">
          {blocked}
        </Text>
      )}
      <FormErrors messages={errors} />
    </div>
  );
}
