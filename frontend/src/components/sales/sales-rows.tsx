"use client";

import { useEffect, useState } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, Text, fieldClass } from "@/components/ui";
import { apiGet, apiPatch } from "@/lib/api";
import { cn } from "@/lib/cn";
import { formatDate, formatNumber, type SaleRow, type SaleRows, type SalesDataset } from "@/lib/sales";
import { salesErrorText } from "./sales-mapping";

const pageSize = 50;

type Draft = {
  soldOn: string;
  orderNumber: string;
  customer: string;
  productName: string;
  variant: string;
  quantity: string;
  amount: string;
  cost: string;
  channel: string;
};

function toDraft(r: SaleRow): Draft {
  return {
    soldOn: r.soldOn,
    orderNumber: r.orderNumber ?? "",
    customer: r.customer ?? "",
    productName: r.productName,
    variant: r.variant ?? "",
    quantity: String(r.quantity),
    amount: String(r.amount),
    cost: r.cost === null ? "" : String(r.cost),
    channel: r.channel ?? "",
  };
}

const columns: { key: keyof Draft; label: string; type: "date" | "text" | "number" }[] = [
  { key: "soldOn", label: "Дата", type: "date" },
  { key: "productName", label: "Товар", type: "text" },
  { key: "variant", label: "Вариант", type: "text" },
  { key: "quantity", label: "Кол-во", type: "number" },
  { key: "amount", label: "Сумма, ₸", type: "number" },
  { key: "cost", label: "Себестоимость, ₸", type: "number" },
  { key: "orderNumber", label: "Заказ", type: "text" },
  { key: "customer", label: "Клиент", type: "text" },
  { key: "channel", label: "Канал", type: "text" },
];

type SalesRowsProps = {
  dataset: SalesDataset;
  onChanged: () => void;
  onClose: () => void;
};

/**
 * Строки загрузки (FR-504): исправить значения или исключить строку. Правка меняет данные анализа продаж —
 * подтверждённая версия становится неактуальной и проходит проверку заново после пересчёта
 */
export function SalesRows({ dataset, onChanged, onClose }: SalesRowsProps) {
  const [page, setPage] = useState(0);
  const [data, setData] = useState<SaleRows | null>(null);
  const [drafts, setDrafts] = useState<Record<string, Draft>>({});
  const [excluded, setExcluded] = useState<string[]>([]);
  const [errors, setErrors] = useState<string[]>([]);
  const [pending, setPending] = useState(false);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    let active = true;
    apiGet<SaleRows>(`/api/v1/datasets/${dataset.id}/rows?offset=${page * pageSize}&limit=${pageSize}`)
      .then((rows) => {
        if (active) setData(rows);
      })
      .catch((e: unknown) => {
        if (active) setErrors(salesErrorText(e, "Не удалось загрузить строки"));
      });
    return () => {
      active = false;
    };
  }, [dataset.id, page, version]);

  const changed = Object.keys(drafts).length + excluded.length;

  async function save() {
    if (!data) return;
    setPending(true);
    setErrors([]);
    const updates = Object.entries(drafts).map(([id, d]) => ({
      id,
      soldOn: d.soldOn,
      orderNumber: d.orderNumber.trim() || null,
      customer: d.customer.trim() || null,
      productName: d.productName,
      variant: d.variant.trim() || null,
      quantity: Number(d.quantity.replace(",", ".")),
      amount: Math.round(Number(d.amount.replace(",", "."))),
      cost: d.cost.trim() === "" ? null : Math.round(Number(d.cost.replace(",", "."))),
      channel: d.channel.trim() || null,
    }));
    if (updates.some((u) => !Number.isFinite(u.quantity) || !Number.isFinite(u.amount) || (u.cost !== null && !Number.isFinite(u.cost)))) {
      setErrors(["Количество, сумма и себестоимость — числа"]);
      setPending(false);
      return;
    }
    try {
      await apiPatch(`/api/v1/datasets/${dataset.id}/rows`, { updates, excluded });
      setDrafts({});
      setExcluded([]);
      setVersion((v) => v + 1);
      onChanged();
    } catch (e) {
      setErrors(salesErrorText(e, "Не удалось сохранить строки"));
    } finally {
      setPending(false);
    }
  }

  function edit(row: SaleRow, key: keyof Draft, value: string) {
    setDrafts({ ...drafts, [row.id]: { ...(drafts[row.id] ?? toDraft(row)), [key]: value } });
  }

  const pages = data ? Math.max(1, Math.ceil(data.total / pageSize)) : 1;

  return (
    <div className="flex flex-col gap-12 rounded-xl border border-steel bg-paper p-16">
      <div className="flex flex-wrap items-baseline justify-between gap-8">
        <div className="flex flex-col gap-4">
          <Text variant="body-large">Строки «{dataset.fileName}»</Text>
          <Text variant="small" tone="slate">
            Исправьте значение в строке или исключите строку. После сохранения анализ продаж нужно пересчитать: подтверждение снимается
          </Text>
        </div>
        <Button variant="graphite" onClick={onClose} disabled={pending}>
          Закрыть
        </Button>
      </div>

      {!data && errors.length === 0 && <Text tone="slate">Загружаем строки</Text>}
      {data && data.total === 0 && <Text tone="slate">В загрузке не осталось строк</Text>}

      {data && data.total > 0 && (
        <div className="overflow-x-auto rounded-xl border border-steel">
          <table className="w-full border-collapse text-body-compact">
            <thead>
              <tr className="bg-cloud text-left text-slate">
                <th scope="col" className="px-8 py-8 font-regular">
                  Строка
                </th>
                {columns.map((c) => (
                  <th key={c.key} scope="col" className="px-8 py-8 font-regular whitespace-nowrap">
                    {c.label}
                  </th>
                ))}
                <th scope="col" className="px-8 py-8 font-regular">
                  Исключить
                </th>
              </tr>
            </thead>
            <tbody>
              {data.rows.map((row) => {
                const draft = drafts[row.id] ?? toDraft(row);
                const isExcluded = excluded.includes(row.id);
                return (
                  <tr key={row.id} className={cn("border-t border-steel", isExcluded && "bg-cloud text-slate", drafts[row.id] && "bg-cloud")}>
                    <td className="px-8 py-4 font-mono text-small text-slate tabular-nums">{row.rowNumber}</td>
                    {columns.map((c) => (
                      <td key={c.key} className="px-4 py-4">
                        <input
                          type={c.type === "number" ? "text" : c.type}
                          inputMode={c.type === "number" ? "decimal" : undefined}
                          aria-label={`${c.label}, строка ${row.rowNumber}`}
                          className={cn(fieldClass, "h-40 min-w-0 tabular-nums", c.key === "productName" ? "w-120" : "w-88")}
                          value={draft[c.key]}
                          disabled={pending || isExcluded}
                          onChange={(e) => edit(row, c.key, e.target.value)}
                        />
                      </td>
                    ))}
                    <td className="px-8 py-4 text-center">
                      <input
                        type="checkbox"
                        aria-label={`Исключить строку ${row.rowNumber}`}
                        className="size-16 accent-ink"
                        checked={isExcluded}
                        disabled={pending || Boolean(drafts[row.id])}
                        onChange={(e) => setExcluded(e.target.checked ? [...excluded, row.id] : excluded.filter((id) => id !== row.id))}
                      />
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      {data && data.total > pageSize && (
        <div className="flex flex-wrap items-center gap-8">
          <Button variant="graphite" disabled={pending || page === 0 || changed > 0} onClick={() => setPage(page - 1)}>
            Назад
          </Button>
          <Text as="span" variant="small" tone="slate" className="tabular-nums">
            страница {page + 1} из {pages} · всего строк {formatNumber(data.total)}
            {dataset.periodStart && dataset.periodEnd && ` · ${formatDate(dataset.periodStart)}–${formatDate(dataset.periodEnd)}`}
          </Text>
          <Button variant="graphite" disabled={pending || page + 1 >= pages || changed > 0} onClick={() => setPage(page + 1)}>
            Дальше
          </Button>
          {changed > 0 && (
            <Text variant="small" tone="slate">
              Сохраните или отмените изменения, чтобы перейти на другую страницу
            </Text>
          )}
        </div>
      )}

      <div className="flex flex-wrap items-center gap-8">
        <Button variant="aqua" disabled={pending || changed === 0} onClick={() => void save()}>
          {pending ? "Сохраняем" : `Сохранить изменения${changed > 0 ? ` · ${changed}` : ""}`}
        </Button>
        <Button
          variant="graphite"
          disabled={pending || changed === 0}
          onClick={() => {
            setDrafts({});
            setExcluded([]);
          }}
        >
          Отменить изменения
        </Button>
        {changed === 0 && (
          <Text variant="small" tone="slate">
            Сохранять нечего: строки не менялись
          </Text>
        )}
      </div>
      <FormErrors messages={errors} />
    </div>
  );
}
