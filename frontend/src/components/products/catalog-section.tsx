"use client";

import { useCallback, useEffect, useState, type ChangeEvent } from "react";
import { Button, buttonClasses, Card, Heading, Text } from "@/components/ui";
import { API_URL, ApiError, apiGet, apiUpload } from "@/lib/api";

type Product = {
  id: string;
  name: string;
  variant: string | null;
  price: number;
  directCost: number;
  margin: number;
  marginPercent: number | null;
  inStock: boolean;
  description: string | null;
  updatedAt: string;
};

type ImportResult = {
  created: number;
  updated: number;
  skipped: number;
  columns: { field: keyof typeof fieldLabel; header: string }[];
  ignoredColumns: string[];
  errors: { row: number; message: string }[];
};

const fieldLabel = {
  name: "Название",
  variant: "Вариант",
  price: "Цена",
  directCost: "Себестоимость",
  inStock: "В наличии",
  description: "Описание",
} as const;

const shownErrors = 30;

const money = new Intl.NumberFormat("ru-RU");

function tenge(value: number) {
  return `${money.format(value)} ₸`;
}

function errorText(e: unknown, fallback: string) {
  if (e instanceof ApiError) {
    if (e.code === "invalid_file") return e.message;
    if (e.code === "forbidden_role") return "Загружать каталог может только владелец";
  }
  return fallback;
}

/** Каталог товаров (FR-102, FR-103): пример файла, загрузка из Excel или CSV и список с маржой. */
export function CatalogSection() {
  const [products, setProducts] = useState<Product[] | null>(null);
  const [listError, setListError] = useState<string | null>(null);
  const [version, setVersion] = useState(0);
  const [pending, setPending] = useState(false);
  const [uploadError, setUploadError] = useState<string | null>(null);
  const [result, setResult] = useState<{ fileName: string; data: ImportResult } | null>(null);

  const reload = useCallback(() => setVersion((v) => v + 1), []);

  useEffect(() => {
    let active = true;
    apiGet<Product[]>("/api/v1/products")
      .then((data) => {
        if (!active) return;
        setProducts(data);
        setListError(null);
      })
      .catch((e: unknown) => {
        if (active) setListError(errorText(e, "Не удалось загрузить каталог"));
      });
    return () => {
      active = false;
    };
  }, [version]);

  async function handleFile(event: ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0];
    event.target.value = "";
    if (!file) return;

    setPending(true);
    setUploadError(null);
    setResult(null);
    const form = new FormData();
    form.append("file", file);
    try {
      const data = await apiUpload<ImportResult>("/api/v1/products/import", form);
      setResult({ fileName: file.name, data });
      reload();
    } catch (e) {
      setUploadError(errorText(e, "Не удалось загрузить файл. Проверьте, что сервер запущен"));
    } finally {
      setPending(false);
    }
  }

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Товары и услуги
        </Heading>
        <Text tone="slate">
          Загрузите каталог из Excel или CSV — например, выгрузку из Kaspi, 1С или МойСклад. Вручную каждый товар вводить не нужно.
        </Text>
      </div>

      <Card variant="cloud" className="flex flex-col gap-16">
        <div className="flex flex-col gap-4">
          <Text variant="body-large">Загрузить каталог</Text>
          <Text variant="small" tone="slate">
            Обязательны столбцы «Название» и «Цена», остальные — по желанию: вариант, себестоимость, наличие, описание. Товар с тем же
            названием и вариантом обновится, новые добавятся.
          </Text>
        </div>
        <div className="flex flex-wrap items-center gap-8">
          <label className={buttonClasses("aqua", pending ? "pointer-events-none opacity-50" : "cursor-pointer")}>
            {pending ? "Загружаем…" : "Загрузить файл .xlsx или .csv"}
            <input
              type="file"
              accept=".xlsx,.csv,text/csv,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
              className="sr-only"
              disabled={pending}
              onChange={(e) => void handleFile(e)}
            />
          </label>
          <a className={buttonClasses("graphite")} href={`${API_URL}/api/v1/products/import/template?format=xlsx`}>
            Скачать пример Excel
          </a>
          <a className={buttonClasses("graphite")} href={`${API_URL}/api/v1/products/import/template?format=csv`}>
            Скачать пример CSV
          </a>
        </div>

        {uploadError && (
          <div role="alert">
            <Text variant="small" tone="danger">
              {uploadError}
            </Text>
          </div>
        )}

        {result && <ImportSummary fileName={result.fileName} result={result.data} />}
      </Card>

      <Card variant="paper" padding="none" className="overflow-hidden">
        {products === null && !listError && (
          <Text tone="slate" className="p-16">
            Загружаем каталог
          </Text>
        )}
        {listError && (
          <div role="alert" className="p-16">
            <Text tone="danger">{listError}</Text>
          </div>
        )}
        {products && products.length === 0 && (
          <Text tone="slate" className="p-16">
            Каталог пуст. Скачайте пример, заполните своими товарами и загрузите.
          </Text>
        )}
        {products && products.length > 0 && <ProductsTable products={products} />}
      </Card>
    </section>
  );
}

function ImportSummary({ fileName, result }: { fileName: string; result: ImportResult }) {
  const hidden = result.errors.length - shownErrors;
  return (
    <div className="flex flex-col gap-12 rounded-xl border border-steel bg-paper p-16" aria-live="polite">
      <Text>
        «{fileName}»: добавлено {result.created}, обновлено {result.updated}
        {result.skipped > 0 && `, пропущено строк с ошибками: ${result.skipped}`}.
      </Text>
      <Text variant="small" tone="slate">
        Узнали столбцы: {result.columns.map((c) => `${fieldLabel[c.field]} ← «${c.header}»`).join(", ")}
        {result.ignoredColumns.length > 0 && `. Не использовали: ${result.ignoredColumns.map((h) => `«${h}»`).join(", ")}`}
      </Text>
      {result.errors.length > 0 && (
        <div className="flex flex-col gap-4">
          <Text variant="small" tone="danger">
            Эти строки не загружены — исправьте их в файле и загрузите его снова:
          </Text>
          <ul className="flex flex-col gap-2">
            {result.errors.slice(0, shownErrors).map((e) => (
              <li key={e.row}>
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

const pageSize = 50;

function ProductsTable({ products }: { products: Product[] }) {
  const [showAll, setShowAll] = useState(false);
  const visible = showAll ? products : products.slice(0, pageSize);
  return (
    <div className="flex flex-col">
      <div className="border-b border-steel px-16 py-12">
        <Text variant="small" tone="slate">
          В каталоге: {products.length}
        </Text>
      </div>
      <div className="overflow-x-auto">
        <table className="w-full border-collapse text-left">
          <thead className="bg-cloud">
            <tr className="text-small text-slate">
              <th className="px-16 py-8 font-normal">Название</th>
              <th className="px-16 py-8 text-right font-normal">Цена</th>
              <th className="px-16 py-8 text-right font-normal">Себестоимость</th>
              <th className="px-16 py-8 text-right font-normal">Маржа</th>
              <th className="px-16 py-8 font-normal">Наличие</th>
            </tr>
          </thead>
          <tbody className="text-body-compact text-ink">
            {visible.map((p) => (
              <tr key={p.id} className="border-t border-steel">
                <td className="px-16 py-8">
                  {p.name}
                  {p.variant && <span className="text-slate"> · {p.variant}</span>}
                </td>
                <td className="px-16 py-8 whitespace-nowrap text-right tabular-nums">{tenge(p.price)}</td>
                <td className="px-16 py-8 whitespace-nowrap text-right tabular-nums">{p.directCost > 0 ? tenge(p.directCost) : "—"}</td>
                <td className={`px-16 py-8 whitespace-nowrap text-right tabular-nums ${p.margin < 0 ? "text-danger" : ""}`}>
                  {tenge(p.margin)}
                  {p.marginPercent !== null && <span className="text-slate"> · {p.marginPercent}%</span>}
                </td>
                <td className="px-16 py-8">{p.inStock ? "есть" : <span className="text-slate">нет</span>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {products.length > pageSize && (
        <div className="border-t border-steel px-16 py-12">
          <Button variant="graphite" onClick={() => setShowAll((v) => !v)}>
            {showAll ? "Свернуть" : `Показать все (${products.length})`}
          </Button>
        </div>
      )}
    </div>
  );
}
