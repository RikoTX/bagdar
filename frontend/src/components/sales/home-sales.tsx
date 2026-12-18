"use client";

import { canSee, getModule } from "@/config/modules";
import { useSession } from "@/lib/session";
import { SalesSummaryView } from "./sales-summary";

/** Сводка продаж на главной: видят те, кому открыт «Анализ продаж» (предприниматель и маркетолог). */
export function HomeSales() {
  const { session } = useSession();
  if (session.kind !== "user" || !canSee(getModule("tools-sales"), session.me.role)) {
    return null;
  }

  return <SalesSummaryView uploadHref="/tools/sales" />;
}
