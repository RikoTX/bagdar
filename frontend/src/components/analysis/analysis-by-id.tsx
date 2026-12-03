"use client";

import { useEffect, useState } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { ButtonLink, Heading, Text } from "@/components/ui";
import { apiGet } from "@/lib/api";
import { analysisErrorText, toolHref, toolLabel, type Analysis } from "@/lib/analysis";
import { AnalysisResult } from "./analysis-result";

/** Результат анализа по id: открывается из очереди проверки, там же чек-лист и подтверждение */
export function AnalysisById({ id }: { id: string }) {
  const [analysis, setAnalysis] = useState<Analysis | null>(null);
  const [errors, setErrors] = useState<string[]>([]);

  useEffect(() => {
    let active = true;
    apiGet<Analysis>(`/api/v1/analyses/${id}`)
      .then((data) => {
        if (active) setAnalysis(data);
      })
      .catch((e: unknown) => {
        if (active) setErrors(analysisErrorText(e, "Не удалось загрузить анализ"));
      });
    return () => {
      active = false;
    };
  }, [id]);

  if (!analysis) {
    return errors.length > 0 ? <FormErrors messages={errors} /> : <Text tone="slate">Загружаем анализ</Text>;
  }

  const href = toolHref[analysis.tool];

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-wrap items-baseline justify-between gap-8">
        <Heading level="feature" as="h2">
          {toolLabel[analysis.tool]}
        </Heading>
        <ButtonLink variant="graphite" href="/review">
          К очереди проверки
        </ButtonLink>
      </div>
      <AnalysisResult
        analysis={analysis}
        onChange={setAnalysis}
        showTables
        actions={
          href ? (
            <ButtonLink variant="graphite" href={href}>
              Открыть инструмент
            </ButtonLink>
          ) : undefined
        }
      />
    </section>
  );
}
