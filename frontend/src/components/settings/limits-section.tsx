"use client";

import { useEffect, useState, type FormEvent } from "react";
import { Button, Card, Heading, InputField, Text } from "@/components/ui";
import { FormErrors } from "@/components/business/form-messages";
import { apiGet, apiPut } from "@/lib/api";
import { formatNumber } from "@/lib/sales";
import { settingsErrorText, type Limits } from "@/lib/settings";

type Form = Record<
  | "aiRequestsLimitMonthly"
  | "paidMessagesLimitMonthly"
  | "minSales"
  | "stopCycles"
  | "scaleCycles",
  string
>;

const toForm = (l: Limits): Form => ({
  aiRequestsLimitMonthly: l.aiRequestsLimitMonthly?.toString() ?? "",
  paidMessagesLimitMonthly: l.paidMessagesLimitMonthly?.toString() ?? "",
  minSales: l.minSales?.toString() ?? "",
  stopCycles: l.stopCycles?.toString() ?? "",
  scaleCycles: l.scaleCycles?.toString() ?? "",
});

const toNumber = (v: string) => (v.trim() === "" ? null : Number(v));

/**
 * Лимиты расходов (NFR-12) и параметры правил решений (8.3.3). Лимит исчерпан — агент сам не отвечает,
 * диалоги идут людям, владелец видит предупреждение на главной. Только владелец.
 */
export function LimitsSection() {
  const [limits, setLimits] = useState<Limits | null>(null);
  const [form, setForm] = useState<Form | null>(null);
  const [errors, setErrors] = useState<string[]>([]);
  const [busy, setBusy] = useState(false);
  const [saved, setSaved] = useState(false);

  useEffect(() => {
    let active = true;
    apiGet<Limits>("/api/v1/business/limits")
      .then((l) => {
        if (!active) return;
        setLimits(l);
        setForm(toForm(l));
      })
      .catch((e: unknown) => {
        if (active)
          setErrors(settingsErrorText(e, "Не удалось загрузить лимиты"));
      });
    return () => {
      active = false;
    };
  }, []);

  function edit(field: keyof Form, value: string) {
    setForm((f) => (f ? { ...f, [field]: value.replace(/\D/g, "") } : f));
    setSaved(false);
  }

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!form) return;
    setBusy(true);
    try {
      const l = await apiPut<Limits>("/api/v1/business/limits", {
        aiRequestsLimitMonthly: toNumber(form.aiRequestsLimitMonthly),
        paidMessagesLimitMonthly: toNumber(form.paidMessagesLimitMonthly),
        minSales: toNumber(form.minSales),
        stopCycles: toNumber(form.stopCycles),
        scaleCycles: toNumber(form.scaleCycles),
      });
      setLimits(l);
      setForm(toForm(l));
      setErrors([]);
      setSaved(true);
    } catch (err) {
      setErrors(settingsErrorText(err, "Не удалось сохранить лимиты"));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Лимиты и правила
        </Heading>
        <Text tone="slate">
          Когда лимит на месяц исчерпан, агент перестаёт отвечать сам и передаёт
          диалоги людям, а вы видите предупреждение на главной. Пустое поле —
          без лимита.
        </Text>
      </div>

      <FormErrors messages={errors} />

      {limits && form && (
        <form onSubmit={submit} className="flex flex-col gap-16">
          {limits.limitReached && (
            <Card variant="cloud">
              <Text>
                Лимит этого месяца исчерпан — агент сейчас не отвечает клиентам
                сам. Поднимите лимит или уберите его.
              </Text>
            </Card>
          )}

          <Card variant="paper" className="flex flex-col gap-16">
            <Text variant="body-compact">Расходы в месяц</Text>
            <div className="grid gap-16 md:grid-cols-2">
              <InputField
                label="Запросы к ИИ"
                inputMode="numeric"
                value={form.aiRequestsLimitMonthly}
                onChange={(e) => edit("aiRequestsLimitMonthly", e.target.value)}
                hint={`С ${new Date(limits.monthStart).toLocaleDateString("ru-RU")}: ${formatNumber(limits.aiRequestsThisMonth)}`}
              />
              <InputField
                label="Платные сообщения (WhatsApp)"
                inputMode="numeric"
                value={form.paidMessagesLimitMonthly}
                onChange={(e) =>
                  edit("paidMessagesLimitMonthly", e.target.value)
                }
                hint={`С ${new Date(limits.monthStart).toLocaleDateString("ru-RU")}: ${formatNumber(limits.paidMessagesThisMonth)}. Telegram бесплатный`}
              />
            </div>
          </Card>

          <Card variant="paper" padding="none">
            <details className="group">
              <summary className="flex cursor-pointer list-none flex-col gap-4 p-16">
                <Text variant="body-compact">
                  Дополнительно: когда советовать «остановить» или
                  «масштабировать» публикацию
                  <span className="ml-8 text-small text-slate group-open:hidden">
                    показать
                  </span>
                </Text>
                <Text variant="small" tone="slate">
                  Менять не обязательно — уже стоят значения из ТЗ. Нужно,
                  только если советы в недельном отчёте кажутся слишком ранними
                  или поздними.
                </Text>
              </summary>
              <div className="grid gap-16 px-16 pb-16 md:grid-cols-3">
                <InputField
                  label="Минимум продаж для вывода"
                  hint="Пока продаж меньше — совета нет, пишем «мало данных». По умолчанию 3"
                  inputMode="numeric"
                  value={form.minSales}
                  onChange={(e) => edit("minSales", e.target.value)}
                />
                <InputField
                  label="Недель подряд до «остановить»"
                  hint="Сколько недель подряд публикация должна быть в минус. По умолчанию 3"
                  inputMode="numeric"
                  value={form.stopCycles}
                  onChange={(e) => edit("stopCycles", e.target.value)}
                />
                <InputField
                  label="Недель подряд до «масштабировать»"
                  hint="Сколько недель подряд публикация должна быть выгодной. По умолчанию 2"
                  inputMode="numeric"
                  value={form.scaleCycles}
                  onChange={(e) => edit("scaleCycles", e.target.value)}
                />
              </div>
            </details>
          </Card>

          <div className="flex flex-wrap items-center gap-8">
            <Button type="submit" variant="aqua" disabled={busy}>
              Сохранить
            </Button>
            {saved && (
              <Text as="span" variant="small" tone="slate">
                Сохранено, изменение записано в журнал
              </Text>
            )}
          </div>
        </form>
      )}
    </section>
  );
}
