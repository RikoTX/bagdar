"use client";

import { useSession } from "@/lib/session";
import { SalesSummaryView } from "./sales-summary";

/** Сводка продаж на главной: видят владелец и маркетолог (как «Анализ продаж»), продавцу блок не показываем. */
export function HomeSales() {
  const { session } = useSession();
  if (session.kind !== "user" || session.me.role === "seller") {
    return null;
  }

  return <SalesSummaryView uploadHref="/tools/sales" />;
}
