"use client";

import { useState } from "react";
import { ExpensesSection } from "@/components/journal/expenses-section";
import { JournalSection, UsageSection } from "@/components/journal/journal-section";

/** Экран «Журнал и расходы» (SCR-15): расходы, счётчик ИИ и сообщений, журнал действий. */
export function JournalView() {
  // Новый или удалённый расход сразу появляется в журнале
  const [version, setVersion] = useState(0);

  return (
    <div className="flex flex-col gap-48">
      <ExpensesSection onChanged={() => setVersion((v) => v + 1)} />
      <UsageSection version={version} />
      <JournalSection version={version} />
    </div>
  );
}
