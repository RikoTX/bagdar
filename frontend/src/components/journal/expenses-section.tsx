"use client";

import { useEffect, useMemo, useState, type FormEvent } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, Card, Heading, InputField, SelectField, Text } from "@/components/ui";
import { analysisErrorText } from "@/lib/analysis";
import { apiDelete, apiGet, apiPost } from "@/lib/api";
import {
  expenseKindLabels,
  monthStartIso,
  todayIso,
  type Expense,
  type ExpenseKind,
  type ExpensePostOption,
} from "@/lib/journal";
import { formatDate, formatMoney } from "@/lib/sales";

const kinds = Object.keys(expenseKindLabels) as ExpenseKind[];

/**
 * Расходы на публикации и кампании (6.12, FR-1203). Из них считаются недельный отчёт и CPA.
 * Расход привязан к публикации (по кодовому слову) или к кампании. Ошибочную запись можно удалить —
 * журнал сохранит, что было.
 */
export function ExpensesSection({ onChanged }: { onChanged: () => void }) {
  const [from, setFrom] = useState(monthStartIso);
  const [to, setTo] = useState(todayIso);
  const [rows, setRows] = useState<Expense[] | null>(null);
  const [posts, setPosts] = useState<ExpensePostOption[]>([]);
  const [errors, setErrors] = useState<string[]>([]);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    let active = true;
    const query = new URLSearchParams();
    if (from) query.set("from", from);
    if (to) query.set("to", to);
    Promise.all([apiGet<Expense[]>(`/api/v1/expenses?${query}`), apiGet<ExpensePostOption[]>("/api/v1/expenses/posts")])
      .then(([expenses, options]) => {
        if (!active) return;
        setRows(expenses);
        setPosts(options);
        setErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setErrors(analysisErrorText(e, "Не удалось загрузить расходы"));
      });
    return () => {
      active = false;
    };
  }, [from, to, version]);

  const byKind = useMemo(() => {
    const sums = new Map<ExpenseKind, number>();
    for (const e of rows ?? []) sums.set(e.kind, (sums.get(e.kind) ?? 0) + e.amount);
    return kinds.filter((k) => sums.has(k)).map((k) => ({ kind: k, amount: sums.get(k) ?? 0 }));
  }, [rows]);
  const total = byKind.reduce((sum, k) => sum + k.amount, 0);

  function changed() {
    setVersion((v) => v + 1);
    onChanged();
  }

  async function remove(e: Expense) {
    if (!window.confirm(`Удалить расход ${formatMoney(e.amount)} от ${formatDate(e.spentOn)}? В журнале останется запись.`)) return;
    try {
      await apiDelete(`/api/v1/expenses/${e.id}`);
      changed();
    } catch (err) {
      setErrors(analysisErrorText(err, "Не удалось удалить расход"));
    }
  }

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Расходы
        </Heading>
        <Text tone="slate">
          Сколько потрачено на съёмку, рекламу, блогеров и другое. Привяжите расход к публикации — тогда CPA посчитается по её кодовому слову. Общие
          траты записывайте на кампанию.
        </Text>
      </div>

      <ExpenseForm posts={posts} onSaved={changed} />

      <div className="flex flex-wrap items-end gap-16">
        <InputField label="С" type="date" value={from} max={to || undefined} onChange={(e) => setFrom(e.target.value)} />
        <InputField label="По" type="date" value={to} min={from || undefined} onChange={(e) => setTo(e.target.value)} />
        <div className="flex flex-col gap-4 pb-8">
          <Text variant="small" tone="slate">
            Итого за период
          </Text>
          <Text variant="body-large" className="tabular-nums">
            {formatMoney(total)}
          </Text>
        </div>
      </div>

      {byKind.length > 0 && (
        <div className="flex flex-wrap gap-8">
          {byKind.map((k) => (
            <span key={k.kind} className="rounded-full bg-cloud px-12 py-4 text-small tabular-nums text-charcoal">
              {expenseKindLabels[k.kind]}: {formatMoney(k.amount)}
            </span>
          ))}
        </div>
      )}

      <FormErrors messages={errors} />

      {rows === null ? (
        <Text tone="slate">Загрузка…</Text>
      ) : rows.length === 0 ? (
        <Card variant="cloud">
          <Text tone="slate">За период расходов нет.</Text>
        </Card>
      ) : (
        <Card variant="paper" padding="none" className="overflow-hidden border border-steel">
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-left">
              <thead className="bg-cloud">
                <tr className="text-small text-slate">
                  <th className="px-16 py-8 font-normal">Дата</th>
                  <th className="px-16 py-8 font-normal">Тип</th>
                  <th className="px-16 py-8 font-normal">На что</th>
                  <th className="px-16 py-8 text-right font-normal">Сумма</th>
                  <th className="px-16 py-8 font-normal">Внёс</th>
                  <th className="px-16 py-8 font-normal">
                    <span className="sr-only">Действия</span>
                  </th>
                </tr>
              </thead>
              <tbody className="text-body-compact text-ink">
                {rows.map((e) => (
                  <tr key={e.id} className="border-t border-steel align-top">
                    <td className="px-16 py-8 whitespace-nowrap tabular-nums">{formatDate(e.spentOn)}</td>
                    <td className="px-16 py-8">{expenseKindLabels[e.kind]}</td>
                    <td className="px-16 py-8">
                      {e.postCodeWord ? (
                        <>
                          {e.postCodeWord}
                          <span className="text-slate"> · {e.postTopic}</span>
                        </>
                      ) : (
                        <>
                          <span className="text-slate">Кампания: </span>
                          {e.campaign}
                        </>
                      )}
                      {e.note && <div className="text-small text-slate">{e.note}</div>}
                    </td>
                    <td className="px-16 py-8 whitespace-nowrap text-right tabular-nums">{formatMoney(e.amount)}</td>
                    <td className="px-16 py-8 text-slate">{e.enteredBy ?? "—"}</td>
                    <td className="px-16 py-8 text-right">
                      <button type="button" className="text-small text-slate underline hover:text-ink" onClick={() => remove(e)}>
                        Удалить
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Card>
      )}
    </section>
  );
}

type Target = "post" | "campaign";

function ExpenseForm({ posts, onSaved }: { posts: ExpensePostOption[]; onSaved: () => void }) {
  const [kind, setKind] = useState<ExpenseKind>("ads");
  const [amount, setAmount] = useState("");
  const [spentOn, setSpentOn] = useState(todayIso);
  const [chosen, setChosen] = useState<Target | null>(null);
  // Пока пользователь не выбрал сам: есть публикации — расход на публикацию, нет — на кампанию
  const target = chosen ?? (posts.length > 0 ? "post" : "campaign");
  const [postId, setPostId] = useState("");
  const [campaign, setCampaign] = useState("");
  const [note, setNote] = useState("");
  const [errors, setErrors] = useState<string[]>([]);
  const [saving, setSaving] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    const value = Number(amount.replace(/\s/g, ""));
    if (!Number.isInteger(value) || value <= 0) {
      setErrors(["Сумма — целое число тенге больше нуля"]);
      return;
    }
    setSaving(true);
    try {
      await apiPost<Expense>("/api/v1/expenses", {
        kind,
        amount: value,
        spentOn,
        postId: target === "post" && postId ? postId : null,
        campaign: target === "campaign" ? campaign : null,
        note: note || null,
      });
      setAmount("");
      setNote("");
      setErrors([]);
      onSaved();
    } catch (err) {
      setErrors(analysisErrorText(err, "Не удалось сохранить расход"));
    } finally {
      setSaving(false);
    }
  }

  return (
    <Card variant="cloud">
      <form className="flex flex-col gap-16" onSubmit={submit}>
        <div className="grid gap-16 sm:grid-cols-3">
          <SelectField label="Тип" value={kind} onChange={(e) => setKind(e.target.value as ExpenseKind)}>
            {kinds.map((k) => (
              <option key={k} value={k}>
                {expenseKindLabels[k]}
              </option>
            ))}
          </SelectField>
          <InputField label="Сумма, ₸" inputMode="numeric" required value={amount} onChange={(e) => setAmount(e.target.value)} />
          <InputField label="Дата" type="date" required value={spentOn} onChange={(e) => setSpentOn(e.target.value)} />
        </div>

        <div className="grid gap-16 sm:grid-cols-3">
          <SelectField label="На что" value={target} onChange={(e) => setChosen(e.target.value as Target)}>
            <option value="post">Публикация</option>
            <option value="campaign">Кампания</option>
          </SelectField>
          {target === "post" ? (
            <SelectField
              label="Публикация"
              className="sm:col-span-2"
              required
              value={postId}
              onChange={(e) => setPostId(e.target.value)}
              hint={posts.length === 0 ? "Публикаций пока нет — запишите расход на кампанию" : undefined}
            >
              <option value="">Выберите публикацию</option>
              {posts.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.codeWord} — {p.topic} ({formatDate(p.publishOn)})
                </option>
              ))}
            </SelectField>
          ) : (
            <InputField
              label="Кампания"
              className="sm:col-span-2"
              required
              maxLength={200}
              placeholder="Например: Новогодняя распродажа"
              value={campaign}
              onChange={(e) => setCampaign(e.target.value)}
            />
          )}
        </div>

        <InputField label="Комментарий" maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} />

        <FormErrors messages={errors} />
        <div>
          <Button type="submit" variant="graphite" disabled={saving}>
            {saving ? "Сохраняю…" : "Добавить расход"}
          </Button>
        </div>
      </form>
    </Card>
  );
}
