"use client";

import { useState } from "react";
import { AnalysisPanel } from "@/components/analysis/analysis-panel";
import { Heading, Text } from "@/components/ui";
import { CompetitorsSection } from "./competitors-section";
import { PartnersSection } from "./partners-section";

/** Экран «Конкуренты и партнёры» (SCR-11): таблица сравнения, выводы ИИ с проверкой, партнёры */
export function CompetitorsPage() {
  const [dataVersion, setDataVersion] = useState(0);

  return (
    <div className="flex flex-col gap-48">
      <CompetitorsSection onChanged={() => setDataVersion((v) => v + 1)} />

      <section className="flex flex-col gap-16">
        <div className="flex flex-col gap-4">
          <Heading level="feature" as="h2">
            Выводы по сравнению
          </Heading>
          <Text tone="slate">
            ИИ смотрит только на таблицу выше: где вы сильнее, где слабее и какая позиция свободна. Числа в выводах сервер сверяет с таблицей.
            Скачать можно после проверки специалистом.
          </Text>
        </div>
        <AnalysisPanel
          tool="competitors"
          runLabel="Сделать выводы"
          dataVersion={dataVersion}
          emptyHint="Выводов ещё нет. Заполните строку «Наш бизнес» и добавьте хотя бы трёх конкурентов, потом нажмите «Сделать выводы»."
        />
      </section>

      <PartnersSection />
    </div>
  );
}
