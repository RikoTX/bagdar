"use client";

import { AnalysisPanel } from "@/components/analysis/analysis-panel";
import { Heading, Text } from "@/components/ui";
import { can } from "@/lib/auth";
import { useSession } from "@/lib/session";

/**
 * Выгрузка списка лидов (FR-308): снимок лидов идёт на проверку как любой результат (раздел 5),
 * Excel и CSV открываются только после подтверждения. Готовит и скачивает предприниматель (у менеджера и продавца нет прав на анализы).
 */
export function LeadsExport() {
  const { session } = useSession();
  const role = session.kind === "user" ? session.me.role : null;
  if (!role || !can(role, "approveAnalysis")) return null;

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Выгрузка лидов
        </Heading>
        <Text tone="slate">
          Снимок всех лидов с полями карточки. Скачать Excel или CSV можно после проверки: отметьте чек-лист и подтвердите. Если лиды
          изменятся, подготовьте выгрузку заново.
        </Text>
      </div>
      <AnalysisPanel
        tool="leads"
        runLabel="Подготовить выгрузку"
        showTables
        emptyHint="Выгрузки ещё нет. Нажмите «Подготовить выгрузку», проверьте таблицу и подтвердите."
      />
    </section>
  );
}
