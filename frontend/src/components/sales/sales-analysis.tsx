"use client";

import { useState } from "react";
import { AnalysisPanel } from "@/components/analysis/analysis-panel";
import { Heading, InputField, SelectField, Text } from "@/components/ui";

const periods = [7, 30, 90, 365] as const;

/** Число из поля или null, если поле пустое; NaN — ввели не число */
function parseOptional(value: string): number | null {
  const trimmed = value.replace(/\s/g, "").replace(",", ".");
  return trimmed === "" ? null : Number(trimmed);
}

/**
 * Анализ продаж (FR-505–FR-507): параметры периода и маркетинга, расчёт кодом, выводы ИИ со ссылками на цифры,
 * проверка специалистом и Excel только после подтверждения
 */
export function SalesAnalysis({ dataVersion }: { dataVersion: number }) {
  const [days, setDays] = useState<number>(30);
  const [spend, setSpend] = useState("");
  const [leads, setLeads] = useState("");

  const spendValue = parseOptional(spend);
  const leadsValue = parseOptional(leads);
  const spendInvalid = spendValue !== null && (!Number.isFinite(spendValue) || spendValue < 0);
  const leadsInvalid = leadsValue !== null && (!Number.isInteger(leadsValue) || leadsValue < 0);

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Анализ продаж
        </Heading>
        <Text tone="slate">
          Выручка, заказы, средний чек, прибыль, RFM-группы клиентов, CPL, CPA и ROMI. Считает код, ИИ объясняет цифры. Скачать можно после
          проверки специалистом
        </Text>
      </div>

      <div className="grid gap-12 sm:grid-cols-3">
        <SelectField label="Период" value={days} onChange={(e) => setDays(Number(e.target.value))}>
          {periods.map((d) => (
            <option key={d} value={d}>
              {d} дней от последней продажи
            </option>
          ))}
        </SelectField>
        <InputField
          label="Расходы на маркетинг за период, ₸"
          hint={spendInvalid ? "Нужно число от нуля" : "Пусто — CPL, CPA и ROMI не считаются"}
          aria-invalid={spendInvalid}
          inputMode="numeric"
          value={spend}
          onChange={(e) => setSpend(e.target.value)}
        />
        <InputField
          label="Заявки за период"
          hint={leadsInvalid ? "Нужно целое число от нуля" : "Пусто — возьмём заявки из мини-CRM"}
          aria-invalid={leadsInvalid}
          inputMode="numeric"
          value={leads}
          onChange={(e) => setLeads(e.target.value)}
        />
      </div>
      <Text variant="small" tone="slate">
        Параметры применяются при нажатии «Посчитать» или «Пересчитать»
      </Text>

      <AnalysisPanel
        tool="sales"
        runLabel="Посчитать"
        showTables
        dataVersion={dataVersion}
        parameters={{
          days,
          marketingSpend: spendInvalid ? spend : spendValue,
          leads: leadsInvalid ? leads : leadsValue,
        }}
        emptyHint="Анализа ещё нет. Загрузите продажи и подтвердите столбцы, укажите период и расходы, потом нажмите «Посчитать»"
      />
    </section>
  );
}
