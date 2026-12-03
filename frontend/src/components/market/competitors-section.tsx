"use client";

import { useEffect, useState, type FormEvent } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, Card, Heading, InputField, Text, fieldClass } from "@/components/ui";
import { apiDelete, apiGet, apiPost, apiPut } from "@/lib/api";
import { analysisErrorText } from "@/lib/analysis";
import { cn } from "@/lib/cn";
import {
  criteria,
  dayText,
  sourceLabel,
  todayIso,
  valueText,
  type Competitor,
  type CompetitorValue,
  type Criterion,
  type DataSource,
} from "@/lib/market";

const maxCompetitors = 10;
const minCompetitors = 3;

type Editing = { kind: "new" } | { kind: "self" } | { kind: "edit"; competitor: Competitor } | null;

/**
 * Таблица сравнения с конкурентами (FR-701, FR-702): критерии строками, компании столбцами.
 * Под каждым значением — источник и дата проверки (FR-704). Данные вводятся вручную, парсинга нет (FR-706).
 */
export function CompetitorsSection({ onChanged }: { onChanged: () => void }) {
  const [rows, setRows] = useState<Competitor[] | null>(null);
  const [errors, setErrors] = useState<string[]>([]);
  const [editing, setEditing] = useState<Editing>(null);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    let active = true;
    apiGet<Competitor[]>("/api/v1/competitors")
      .then((data) => {
        if (!active) return;
        setRows(data);
        setErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setErrors(analysisErrorText(e, "Не удалось загрузить конкурентов"));
      });
    return () => {
      active = false;
    };
  }, [version]);

  function saved() {
    setEditing(null);
    setVersion((v) => v + 1);
    onChanged();
  }

  async function remove(c: Competitor) {
    if (!window.confirm(`Убрать «${c.name}» из сравнения?`)) return;
    try {
      await apiDelete(`/api/v1/competitors/${c.id}`);
      saved();
    } catch (e) {
      setErrors(analysisErrorText(e, "Не удалось удалить"));
    }
  }

  const self = rows?.find((r) => r.isSelf) ?? null;
  const competitors = rows?.filter((r) => !r.isSelf) ?? [];

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Сравнение с конкурентами
        </Heading>
        <Text tone="slate">
          Данные из открытых источников: страница в Instagram, 2ГИС, тайный покупатель. У каждого значения — откуда оно и когда проверено. Продажи и
          прибыль конкурентов не оцениваем.
        </Text>
      </div>

      {rows === null && errors.length === 0 && <Text tone="slate">Загружаем таблицу</Text>}

      {rows !== null && (
        <>
          <div className="flex flex-wrap items-center gap-8">
            <Button variant="graphite" onClick={() => setEditing({ kind: "self" })}>
              {self ? "Изменить наш бизнес" : "Заполнить наш бизнес"}
            </Button>
            <Button
              variant="graphite"
              onClick={() => setEditing({ kind: "new" })}
              disabled={competitors.length >= maxCompetitors}
              title={competitors.length >= maxCompetitors ? `В сравнении уже ${maxCompetitors} конкурентов` : undefined}
            >
              Добавить конкурента
            </Button>
            <Text as="span" variant="small" tone="slate" className="tabular-nums">
              конкурентов {competitors.length} из {maxCompetitors}
              {competitors.length < minCompetitors && ` · для выводов нужно хотя бы ${minCompetitors}`}
            </Text>
          </div>

          {editing && (
            <Card variant="cloud">
              <CompetitorForm editing={editing} onDone={saved} onCancel={() => setEditing(null)} />
            </Card>
          )}

          {rows.length === 0 ? (
            <Card variant="cloud">
              <Text tone="slate">
                Таблица пустая. Заполните строку «Наш бизнес», потом добавьте от {minCompetitors} до {maxCompetitors} конкурентов.
              </Text>
            </Card>
          ) : (
            <ComparisonTable rows={rows} onEdit={(c) => setEditing(c.isSelf ? { kind: "self" } : { kind: "edit", competitor: c })} onRemove={remove} />
          )}
        </>
      )}

      <FormErrors messages={errors} />
    </section>
  );
}

function ComparisonTable({ rows, onEdit, onRemove }: { rows: Competitor[]; onEdit: (c: Competitor) => void; onRemove: (c: Competitor) => void }) {
  return (
    <div className="overflow-x-auto rounded-2xl border border-steel">
      <table className="w-full border-collapse text-body-compact">
        <thead>
          <tr className="bg-cloud text-left align-bottom">
            <th scope="col" className="w-0 px-12 py-8 font-regular whitespace-nowrap text-slate">
              Критерий
            </th>
            {rows.map((r) => (
              <th key={r.id} scope="col" className="px-12 py-8 font-regular">
                <div className="flex flex-col gap-4">
                  <span className={cn("text-ink", r.isSelf && "font-medium")}>{r.isSelf ? "Наш бизнес" : r.name}</span>
                  {r.account && <span className="truncate font-mono text-small text-slate">{r.account}</span>}
                  <span className="flex gap-12 text-small">
                    <button type="button" className="text-slate transition-colors duration-150 ease-standard hover:text-ink" onClick={() => onEdit(r)}>
                      Изменить
                    </button>
                    {!r.isSelf && (
                      <button type="button" className="text-slate transition-colors duration-150 ease-standard hover:text-ink" onClick={() => onRemove(r)}>
                        Убрать
                      </button>
                    )}
                  </span>
                </div>
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {criteria.map((c) => (
            <tr key={c.key} className="border-t border-steel align-top">
              <th scope="row" className="px-12 py-8 text-left font-regular whitespace-nowrap text-slate">
                {c.label}
              </th>
              {rows.map((r) => {
                const value = r.values.find((v) => v.criterion === c.key);
                return (
                  <td key={r.id} className={cn("px-12 py-8", r.isSelf && "bg-cloud/60")}>
                    {value ? (
                      <div className="flex flex-col gap-4">
                        <span className={cn("text-ink", c.numeric && "tabular-nums")}>{valueText(value)}</span>
                        <span className="font-mono text-small text-slate">
                          {sourceLabel[value.source]} · {dayText(value.checkedOn)}
                        </span>
                      </div>
                    ) : (
                      <span className="text-slate">нет данных</span>
                    )}
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

type Draft = Record<Criterion, { value: string; source: DataSource; checkedOn: string }>;

function toDraft(values: CompetitorValue[]): Draft {
  const today = todayIso();
  return Object.fromEntries(
    criteria.map((c) => {
      const v = values.find((x) => x.criterion === c.key);
      const shown = v ? (v.number !== null ? String(v.number).replace(".", ",") : (v.text ?? "")) : "";
      return [c.key, { value: shown, source: v?.source ?? "manual", checkedOn: v?.checkedOn ?? today }];
    }),
  ) as Draft;
}

function CompetitorForm({ editing, onDone, onCancel }: { editing: NonNullable<Editing>; onDone: () => void; onCancel: () => void }) {
  const existing = editing.kind === "edit" ? editing.competitor : null;
  const [name, setName] = useState(existing?.name ?? "");
  const [account, setAccount] = useState(existing?.account ?? "");
  const [draft, setDraft] = useState<Draft>(() => toDraft(existing?.values ?? []));
  const [loadedSelf, setLoadedSelf] = useState(editing.kind !== "self");
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);

  // Строку «наш бизнес» берём с сервера: её может ещё не быть, тогда название — из профиля
  useEffect(() => {
    if (editing.kind !== "self") return;
    let active = true;
    Promise.all([apiGet<Competitor[]>("/api/v1/competitors"), apiGet<{ name: string; instagram: string | null }>("/api/v1/business")])
      .then(([rows, business]) => {
        if (!active) return;
        const self = rows.find((r) => r.isSelf);
        setName(self?.name ?? business.name);
        setAccount(self?.account ?? (business.instagram ? `@${business.instagram}` : ""));
        setDraft(toDraft(self?.values ?? []));
        setLoadedSelf(true);
      })
      .catch((e: unknown) => {
        if (active) setErrors(analysisErrorText(e, "Не удалось загрузить данные бизнеса"));
      });
    return () => {
      active = false;
    };
  }, [editing.kind]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const problems: string[] = [];
    const values = criteria
      .filter((c) => draft[c.key].value.trim().length > 0)
      .map((c) => {
        const d = draft[c.key];
        if (!c.numeric) return { criterion: c.key, number: null, text: d.value.trim(), source: d.source, checkedOn: d.checkedOn };
        const n = Number(d.value.trim().replace(/\s/g, "").replace(",", "."));
        if (!Number.isFinite(n)) problems.push(`${c.label}: нужно число`);
        return { criterion: c.key, number: n, text: null, source: d.source, checkedOn: d.checkedOn };
      });
    if (problems.length > 0) {
      setErrors(problems);
      return;
    }

    setPending(true);
    setErrors([]);
    const body = { name: name.trim(), account: account.trim() || null, values };
    try {
      if (editing.kind === "self") await apiPut("/api/v1/competitors/self", body);
      else if (editing.kind === "edit") await apiPut(`/api/v1/competitors/${editing.competitor.id}`, body);
      else await apiPost("/api/v1/competitors", body);
      onDone();
    } catch (e) {
      setErrors(analysisErrorText(e, "Не удалось сохранить"));
    } finally {
      setPending(false);
    }
  }

  if (!loadedSelf) return errors.length > 0 ? <FormErrors messages={errors} /> : <Text tone="slate">Загружаем</Text>;

  const title = editing.kind === "self" ? "Наш бизнес" : editing.kind === "edit" ? `Изменить «${editing.competitor.name}»` : "Новый конкурент";

  return (
    <form onSubmit={submit} className="flex flex-col gap-16">
      <Text variant="body-large">{title}</Text>
      <div className="grid gap-16 md:grid-cols-2">
        <InputField label="Название" required maxLength={200} value={name} onChange={(e) => setName(e.target.value)} />
        <InputField
          label="Аккаунт или ссылка"
          maxLength={300}
          placeholder="@аккаунт, ссылка на 2ГИС или сайт"
          value={account}
          onChange={(e) => setAccount(e.target.value)}
        />
      </div>

      <div className="flex flex-col gap-8">
        <Text variant="small" tone="slate">
          Пустые критерии останутся «нет данных». Источник и дата проверки — у каждого значения
        </Text>
        <div className="flex flex-col divide-y divide-steel rounded-2xl border border-steel bg-paper">
          {criteria.map((c) => {
            const d = draft[c.key];
            const set = (patch: Partial<Draft[Criterion]>) => setDraft({ ...draft, [c.key]: { ...d, ...patch } });
            return (
              <div key={c.key} className="grid items-center gap-8 px-12 py-8 md:grid-cols-12">
                <label htmlFor={`v-${c.key}`} className="text-body text-charcoal md:col-span-3">
                  {c.label}
                  {c.unit && <span className="text-slate">, {c.unit}</span>}
                </label>
                <input
                  id={`v-${c.key}`}
                  className={cn(fieldClass, "h-40 md:col-span-5", c.numeric && "tabular-nums")}
                  inputMode={c.numeric ? "decimal" : undefined}
                  maxLength={500}
                  placeholder={c.placeholder}
                  value={d.value}
                  onChange={(e) => set({ value: e.target.value })}
                />
                <select
                  aria-label={`${c.label}: источник`}
                  className={cn(fieldClass, "h-40 md:col-span-2")}
                  value={d.source}
                  onChange={(e) => set({ source: e.target.value as DataSource })}
                >
                  {(Object.keys(sourceLabel) as DataSource[]).map((s) => (
                    <option key={s} value={s}>
                      {sourceLabel[s]}
                    </option>
                  ))}
                </select>
                <input
                  type="date"
                  aria-label={`${c.label}: дата проверки`}
                  className={cn(fieldClass, "h-40 md:col-span-2")}
                  max={todayIso()}
                  value={d.checkedOn}
                  onChange={(e) => set({ checkedOn: e.target.value })}
                />
              </div>
            );
          })}
        </div>
      </div>

      <div className="flex flex-wrap gap-8">
        <Button type="submit" variant="aqua" disabled={pending}>
          {pending ? "Сохраняем" : "Сохранить"}
        </Button>
        <Button variant="graphite" onClick={onCancel} disabled={pending}>
          Отмена
        </Button>
      </div>
      <FormErrors messages={errors} />
    </form>
  );
}
