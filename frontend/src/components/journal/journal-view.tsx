"use client";

import { useState } from "react";
import { ExpensesSection } from "@/components/journal/expenses-section";
import { JournalSection, UsageSection } from "@/components/journal/journal-section";
import { can } from "@/lib/auth";
import { useSession } from "@/lib/session";

/**
 * Экран «Журнал и расходы» (SCR-15): расходы, счётчик ИИ и сообщений, журнал действий.
 * Маркетолог и таргетолог ведут здесь расходы на публикации и рекламу; журнал и счётчик — только предпринимателю.
 */
export function JournalView() {
  const { session } = useSession();
  const seesJournal = session.kind === "user" && can(session.me.role, "viewAuditLog");
  // Новый или удалённый расход сразу появляется в журнале
  const [version, setVersion] = useState(0);

  return (
    <div className="flex flex-col gap-48">
      <ExpensesSection onChanged={() => setVersion((v) => v + 1)} />
      {seesJournal && <UsageSection version={version} />}
      {seesJournal && <JournalSection version={version} />}
    </div>
  );
}
