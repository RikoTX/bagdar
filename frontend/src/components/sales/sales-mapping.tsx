"use client";

import { useEffect, useState } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, Card, SelectField, Text, fieldClass } from "@/components/ui";
import { ApiError, apiUpload } from "@/lib/api";
import { cn } from "@/lib/cn";
import {
  formatNumber,
  salesFieldLabel,
  salesFields,
  salesForm,
  type SalesField,
  type SalesFixes,
  type SalesMapping,
  type SalesPreview,
} from "@/lib/sales";

const shownErrors = 30;

export function salesErrorText(e: unknown, fallback: string): string[] {
  if (e instanceof ApiError) {
    if (e.code === "validation_failed") return Object.values(e.errors).flat();
    if (e.code === "invalid_file") return [e.message];
    if (e.code === "forbidden_role") return ["Загружать продажи могут предприниматель, маркетолог и таргетолог"];
  }
  return [fallback];
}

type SalesMappingStepProps = {
  file: File;
  /** Загрузка прошла: итог загрузки от сервера */
  onUploaded: (result: unknown) => void;
  onCancel: () => void;
};

/**
 * Шаг перед загрузкой (FR-502, FR-504, SCR-07): система предлагает, какой столбец чем считать, человек подтверждает
 * или меняет. Строки с ошибками можно исправить или исключить. Без подтверждения продажи не сохраняются
 */
export function SalesMappingStep({ file, onUploaded, onCancel }: SalesMappingStepProps) {
  const [preview, setPreview] = useState<SalesPreview | null>(null);
  const [mapping, setMapping] = useState<SalesMapping | null>(null);
  const [fixes, setFixes] = useState<SalesFixes>({});
  const [excluded, setExcluded] = useState<number[]>([]);
  const [errors, setErrors] = useState<string[]>([]);
  const [pending, setPending] = useState(true);
  const [dirty, setDirty] = useState(false);

  // Первое предложение сопоставления — от сервера по названиям столбцов
  useEffect(() => {
    let active = true;
    apiUpload<SalesPreview>("/api/v1/datasets/preview", salesForm(file, null, {}, []))
      .then((data) => {
        if (!active) return;
        setPreview(data);
        setMapping(Object.fromEntries(data.mapping.map((m) => [m.field, m.header])));
      })
      .catch((e: unknown) => {
        if (active) setErrors(salesErrorText(e, "Не удалось прочитать файл"));
      })
      .finally(() => {
        if (active) setPending(false);
      });
    return () => {
      active = false;
    };
  }, [file]);

  async function check() {
    setPending(true);
    setErrors([]);
    try {
      setPreview(await apiUpload<SalesPreview>("/api/v1/datasets/preview", salesForm(file, mapping ?? {}, fixes, excluded)));
      setDirty(false);
    } catch (e) {
      setErrors(salesErrorText(e, "Не удалось проверить файл"));
    } finally {
      setPending(false);
    }
  }

  async function upload() {
    setPending(true);
    setErrors([]);
    try {
      onUploaded(await apiUpload<unknown>("/api/v1/datasets", salesForm(file, mapping ?? {}, fixes, excluded)));
    } catch (e) {
      setErrors(salesErrorText(e, "Не удалось загрузить файл. Проверьте, что сервер запущен"));
      setPending(false);
    }
  }

  function choose(field: SalesField, header: string) {
    const next = { ...mapping };
    if (header) next[field] = header;
    else delete next[field];
    setMapping(next);
    setDirty(true);
  }

  function fix(row: number, field: SalesField, value: string) {
    setFixes({ ...fixes, [row]: { ...fixes[row], [field]: value } });
    setDirty(true);
  }

  function toggleExcluded(row: number, value: boolean) {
    setExcluded(value ? [...excluded, row] : excluded.filter((r) => r !== row));
    setDirty(true);
  }

  if (!preview) {
    return (
      <div className="flex flex-col gap-8">
        {pending && <Text tone="slate">Читаем столбцы файла</Text>}
        <FormErrors messages={errors} />
        {!pending && (
          <div>
            <Button variant="graphite" onClick={onCancel}>
              Выбрать другой файл
            </Button>
          </div>
        )}
      </div>
    );
  }

  const chosen = new Set(Object.values(mapping ?? {}));
  const mappedFields = salesFields.filter((f) => mapping?.[f.field]).map((f) => f.field);
  const blocked = dirty
    ? "Сначала нажмите «Проверить»: сопоставление или строки изменились"
    : preview.missingRequired.length > 0
      ? `Выберите столбцы для полей: ${preview.missingRequired.join(", ")}`
      : preview.accepted === 0
        ? "В файле нет строк, которые можно загрузить"
        : null;
  const hidden = preview.errors.length - shownErrors;

  return (
    <div className="flex flex-col gap-16 rounded-xl border border-steel bg-paper p-16">
      <div className="flex flex-col gap-4">
        <Text variant="body-large">Какой столбец чем считать</Text>
        <Text variant="small" tone="slate">
          «{preview.fileName}». Мы предложили столбцы по их названиям — проверьте и поправьте. Нужны дата, товар и сумма или цена
        </Text>
      </div>

      <div className="grid gap-12 sm:grid-cols-2 lg:grid-cols-3">
        {salesFields.map((f) => (
          <SelectField
            key={f.field}
            label={f.required ? `${f.label} · обязательно` : f.label}
            value={mapping?.[f.field] ?? ""}
            disabled={pending}
            onChange={(e) => choose(f.field, e.target.value)}
          >
            <option value="">Не использовать</option>
            {preview.headers.map((h) => (
              <option key={h} value={h} disabled={chosen.has(h) && mapping?.[f.field] !== h}>
                {h}
              </option>
            ))}
          </SelectField>
        ))}
      </div>

      {preview.missingRequired.length === 0 && (
        <Text variant="small" tone="slate">
          Будет загружено продаж: {formatNumber(preview.accepted)}
          {preview.alreadyLoaded > 0 && ` · уже загружены раньше и не удвоятся: ${formatNumber(preview.alreadyLoaded)}`}
          {preview.cancelled > 0 && ` · отменённые и возвраты не учтены: ${formatNumber(preview.cancelled)}`}
          {preview.excluded > 0 && ` · исключено вами: ${formatNumber(preview.excluded)}`}
          {preview.errors.length > 0 && ` · строк с ошибками: ${formatNumber(preview.errors.length)}`}
        </Text>
      )}

      {preview.errors.length > 0 && (
        <div className="flex flex-col gap-8">
          <Text variant="small" tone="danger">
            Строки с ошибками не загрузятся. Исправьте значение или исключите строку, потом нажмите «Проверить»
          </Text>
          <div className="flex flex-col gap-8">
            {preview.errors.slice(0, shownErrors).map((e) => {
              const isExcluded = excluded.includes(e.row);
              return (
                <Card key={`${e.row}-${e.message}`} variant="cloud" className="flex flex-col gap-8">
                  <div className="flex flex-wrap items-center justify-between gap-8">
                    <Text variant="small">
                      Строка {e.row}: {e.message}
                    </Text>
                    <label className="flex items-center gap-8 text-small text-charcoal">
                      <input
                        type="checkbox"
                        className="size-16 accent-ink"
                        checked={isExcluded}
                        disabled={pending}
                        onChange={(ev) => toggleExcluded(e.row, ev.target.checked)}
                      />
                      Исключить строку
                    </label>
                  </div>
                  {!isExcluded && (
                    <div className="grid gap-8 sm:grid-cols-2 lg:grid-cols-4">
                      {mappedFields.map((field) => (
                        <label key={field} className="flex flex-col gap-4">
                          <span className="text-small text-slate">{salesFieldLabel[field]}</span>
                          <input
                            className={cn(fieldClass, "h-40")}
                            value={fixes[e.row]?.[field] ?? e.values[field] ?? ""}
                            disabled={pending}
                            onChange={(ev) => fix(e.row, field, ev.target.value)}
                          />
                        </label>
                      ))}
                    </div>
                  )}
                </Card>
              );
            })}
          </div>
          {hidden > 0 && (
            <Text variant="small" tone="slate">
              …и ещё {hidden}. Исправьте показанные строки, остальные появятся после проверки
            </Text>
          )}
        </div>
      )}

      <div className="flex flex-wrap items-center gap-8">
        <Button variant="aqua" disabled={pending || blocked !== null} onClick={() => void upload()}>
          {pending ? "Загружаем" : "Подтвердить столбцы и загрузить"}
        </Button>
        <Button variant="graphite" disabled={pending} onClick={() => void check()}>
          Проверить
        </Button>
        <Button variant="graphite" disabled={pending} onClick={onCancel}>
          Отменить
        </Button>
      </div>
      {blocked && (
        <Text variant="small" tone="slate">
          {blocked}
        </Text>
      )}
      <FormErrors messages={errors} />
    </div>
  );
}
