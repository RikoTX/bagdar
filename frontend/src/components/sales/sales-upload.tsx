"use client";

import { useEffect, useState, type ChangeEvent } from "react";
import { Button, buttonClasses, Card, Text } from "@/components/ui";
import { API_URL, ApiError, apiDelete, apiGet } from "@/lib/api";
import { formatDate, formatNumber, type SalesDataset } from "@/lib/sales";
import { SalesAnalysis } from "./sales-analysis";
import { SalesMappingStep } from "./sales-mapping";
import { SalesRows } from "./sales-rows";
import { SalesSummaryView } from "./sales-summary";

type UploadResult = {
  dataset: SalesDataset | null;
  fileName: string;
  loaded: number;
  periodStart: string | null;
  periodEnd: string | null;
  alreadyLoaded: number;
  columns: { field: keyof typeof fieldLabel; header: string }[];
  ignoredColumns: string[];
  errors: { row: number; message: string }[];
  cancelled: number;
  matchedToCatalog: number;
  withoutCost: number;
};

const fieldLabel = {
  date: "Дата",
  orderNumber: "Номер заказа",
  customer: "Клиент",
  product: "Товар",
  variant: "Вариант",
  quantity: "Количество",
  amount: "Сумма",
  unitPrice: "Цена",
  cost: "Себестоимость",
  channel: "Канал",
  status: "Статус",
} as const;

const shownErrors = 30;

function errorText(e: unknown, fallback: string) {
  if (e instanceof ApiError) {
    if (e.code === "invalid_file") return e.message;
    if (e.code === "forbidden_role") return "Загружать продажи могут предприниматель, маркетолог и таргетолог";
  }
  return fallback;
}

/**
 * Загрузка продаж (SCR-07): файл → сопоставление столбцов и исправление строк → загрузка → список загрузок с правкой строк →
 * сводка и анализ продаж с проверкой (FR-501–FR-507)
 */
export function SalesUpload() {
  const [datasets, setDatasets] = useState<SalesDataset[] | null>(null);
  const [version, setVersion] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [result, setResult] = useState<UploadResult | null>(null);
  const [file, setFile] = useState<File | null>(null);
  const [rowsFor, setRowsFor] = useState<SalesDataset | null>(null);

  useEffect(() => {
    let active = true;
    apiGet<SalesDataset[]>("/api/v1/datasets")
      .then((data) => {
        if (active) setDatasets(data);
      })
      .catch((e: unknown) => {
        if (active) setError(errorText(e, "Не удалось загрузить список файлов"));
      });
    return () => {
      active = false;
    };
  }, [version]);

  function handleFile(event: ChangeEvent<HTMLInputElement>) {
    const chosen = event.target.files?.[0];
    event.target.value = "";
    if (!chosen) return;
    setError(null);
    setResult(null);
    setFile(chosen);
  }

  async function remove(dataset: SalesDataset) {
    if (!window.confirm(`Удалить «${dataset.fileName}» и ${dataset.rowCount} продаж из него? Сводка пересчитается без них.`)) return;
    try {
      await apiDelete(`/api/v1/datasets/${dataset.id}`);
      setResult(null);
      if (rowsFor?.id === dataset.id) setRowsFor(null);
      setVersion((v) => v + 1);
    } catch (e) {
      setError(errorText(e, "Не удалось удалить загрузку"));
    }
  }

  return (
    <div className="flex flex-col gap-32">
      <section className="flex flex-col gap-16">
        <Card variant="cloud" className="flex flex-col gap-16">
          <div className="flex flex-col gap-4">
            <Text variant="body-large">Загрузить продажи</Text>
            <Text variant="small" tone="slate">
              Одна строка — один товар в заказе. Обязательны дата, товар и сумма; номер заказа, клиент и канал — для среднего чека,
              повторных покупок и каналов. Себестоимость подтянется из каталога. Файл .xlsx или .csv до 10 МБ.
            </Text>
          </div>
          <div className="flex flex-wrap items-center gap-8">
            <label className={buttonClasses("aqua", file ? "pointer-events-none opacity-50" : "cursor-pointer")}>
              Выбрать файл .xlsx или .csv
              <input
                type="file"
                accept=".xlsx,.csv,text/csv,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
                className="sr-only"
                disabled={file !== null}
                onChange={handleFile}
              />
            </label>
            <a className={buttonClasses("graphite")} href={`${API_URL}/api/v1/datasets/template?format=xlsx`}>
              Скачать пример Excel
            </a>
            <a className={buttonClasses("graphite")} href={`${API_URL}/api/v1/datasets/template?format=csv`}>
              Скачать пример CSV
            </a>
          </div>

          {error && (
            <div role="alert">
              <Text variant="small" tone="danger">
                {error}
              </Text>
            </div>
          )}

          {file && (
            <SalesMappingStep
              key={`${file.name}-${file.lastModified}`}
              file={file}
              onCancel={() => setFile(null)}
              onUploaded={(uploaded) => {
                setResult(uploaded as UploadResult);
                setFile(null);
                setVersion((v) => v + 1);
              }}
            />
          )}

          {result && <UploadSummary result={result} />}
        </Card>

        {datasets && datasets.length > 0 && (
          <Card variant="paper" className="flex flex-col gap-8">
            <Text variant="small" tone="slate">
              Загруженные файлы
            </Text>
            <ul className="flex flex-col divide-y divide-steel">
              {datasets.map((d) => (
                <li key={d.id} className="flex flex-col gap-8 py-8 sm:flex-row sm:items-center sm:gap-16">
                  <div className="flex min-w-0 flex-1 flex-col">
                    <Text>{d.fileName}</Text>
                    <Text variant="small" tone="slate">
                      {formatNumber(d.rowCount)} продаж
                      {d.periodStart && d.periodEnd && ` · ${formatDate(d.periodStart)}–${formatDate(d.periodEnd)}`}
                      {d.skippedCount > 0 && ` · пропущено строк: ${d.skippedCount}`}
                    </Text>
                  </div>
                  <div className="flex gap-8">
                    <Button variant="graphite" onClick={() => setRowsFor(d)}>
                      Строки
                    </Button>
                    <Button variant="graphite" onClick={() => void remove(d)}>
                      Удалить
                    </Button>
                  </div>
                </li>
              ))}
            </ul>
          </Card>
        )}

        {rowsFor && (
          <SalesRows key={rowsFor.id} dataset={rowsFor} onClose={() => setRowsFor(null)} onChanged={() => setVersion((v) => v + 1)} />
        )}
      </section>

      <SalesSummaryView refreshKey={version} />

      <SalesAnalysis dataVersion={version} />
    </div>
  );
}

function UploadSummary({ result }: { result: UploadResult }) {
  const hidden = result.errors.length - shownErrors;
  return (
    <div className="flex flex-col gap-12 rounded-xl border border-steel bg-paper p-16" aria-live="polite">
      <Text>
        {result.loaded > 0
          ? `«${result.fileName}»: загружено новых продаж ${formatNumber(result.loaded)}`
          : `«${result.fileName}»: новых продаж в файле нет`}
        {result.periodStart && result.periodEnd && ` за ${formatDate(result.periodStart)}–${formatDate(result.periodEnd)}`}.
      </Text>
      {result.alreadyLoaded > 0 && (
        <Text variant="small" tone="slate">
          Уже были загружены раньше и не удвоены: {formatNumber(result.alreadyLoaded)} строк.
        </Text>
      )}
      {result.cancelled > 0 && (
        <Text variant="small" tone="slate">
          Отменённые и возвращённые заказы не учтены: {formatNumber(result.cancelled)} строк.
        </Text>
      )}
      <Text variant="small" tone="slate">
        {result.loaded > 0 && `Нашли в каталоге: ${formatNumber(result.matchedToCatalog)} из ${formatNumber(result.loaded)}.`}
        {result.withoutCost > 0 &&
          ` У ${formatNumber(result.withoutCost)} продаж нет себестоимости — добавьте эти товары в каталог, чтобы считалась прибыль.`}
      </Text>
      <Text variant="small" tone="slate">
        Узнали столбцы: {result.columns.map((c) => `${fieldLabel[c.field]} ← «${c.header}»`).join(", ")}
        {result.ignoredColumns.length > 0 && `. Не использовали: ${result.ignoredColumns.map((h) => `«${h}»`).join(", ")}`}
      </Text>
      {result.errors.length > 0 && (
        <div className="flex flex-col gap-4">
          <Text variant="small" tone="danger">
            Эти строки не загружены. Чтобы добавить их, исправьте файл и загрузите снова — уже загруженные строки не удвоятся
          </Text>
          <ul className="flex flex-col gap-2">
            {result.errors.slice(0, shownErrors).map((e) => (
              <li key={`${e.row}-${e.message}`}>
                <Text variant="small">
                  Строка {e.row}: {e.message}
                </Text>
              </li>
            ))}
          </ul>
          {hidden > 0 && (
            <Text variant="small" tone="slate">
              …и ещё {hidden}
            </Text>
          )}
        </div>
      )}
    </div>
  );
}
