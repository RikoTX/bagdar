"use client";

import { useState } from "react";
import { AnalysisPanel } from "@/components/analysis/analysis-panel";
import { ButtonLink, Heading, SelectField, Text } from "@/components/ui";

const periods = [30, 90, 365] as const;

/**
 * Аудитория и сегменты (FR-901–FR-903): RFM-группы по загруженным продажам считает код, ИИ по обезличенным сообщениям
 * клиентов пишет боли, возражения и портреты с цитатами и что предложить каждой группе. Проверяет специалист
 */
export function SegmentsPage() {
  const [days, setDays] = useState<number>(90);

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Аудитория и сегменты
        </Heading>
        <Text tone="slate">
          RFM-группы — постоянные, новые и уходящие клиенты — считает код по загруженным продажам. ИИ читает сообщения клиентов
          без имён и телефонов и пишет боли, возражения и портреты, к каждому — 2–3 цитаты. Выводы — черновик, пока их не проверит
          специалист
        </Text>
        <div>
          <ButtonLink variant="graphite" href="/tools/sales">
            Загрузить продажи
          </ButtonLink>
        </div>
      </div>

      <div className="grid gap-12 sm:grid-cols-3">
        <SelectField label="Сообщения клиентов за" value={days} onChange={(e) => setDays(Number(e.target.value))}>
          {periods.map((d) => (
            <option key={d} value={d}>
              {d} дней
            </option>
          ))}
        </SelectField>
      </div>
      <Text variant="small" tone="slate">
        Период применяется при нажатии «Посчитать» или «Пересчитать»
      </Text>

      <AnalysisPanel
        tool="segments"
        runLabel="Посчитать"
        showTables
        parameters={{ days }}
        emptyHint="Анализа ещё нет. Нужны продажи со столбцом «Клиент» и сообщения клиентов во «Входящих». Выберите период и нажмите «Посчитать»"
      />
    </section>
  );
}
