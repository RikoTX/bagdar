"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useEffect, useState, type FormEvent } from "react";
import { Button, Card, InputField, SelectField, Text, TextAreaField } from "@/components/ui";
import { FormErrors } from "@/components/business/form-messages";
import { LeadSourceField } from "@/components/crm/lead-source";
import { apiGet, apiPatch, apiPost } from "@/lib/api";
import { cn } from "@/lib/cn";
import {
  channelLabel,
  leadSourceLabel,
  customerTitle,
  inboxErrorText,
  messageTime,
  stageLabel,
  stages,
  temperatureLabel,
  tenge,
  useInboxEvents,
  type Lead,
  type LeadStage,
  type LeadTemperature,
} from "@/lib/inbox";

type View = "board" | "list";

/** Мини-CRM (6.3): канбан по этапам и список, фильтр, поиск, карточка лида, отметка оплаты. */
export function LeadsView() {
  const searchParams = useSearchParams();
  const [leads, setLeads] = useState<Lead[] | null>(null);
  const [errors, setErrors] = useState<string[]>([]);
  const [view, setView] = useState<View>("board");
  const [stage, setStage] = useState<LeadStage | "">("");
  const [search, setSearch] = useState("");
  const [query, setQuery] = useState("");
  const [selectedId, setSelectedId] = useState<string | null>(() => searchParams.get("lead"));
  const [version, setVersion] = useState(0);

  useInboxEvents((event) => {
    if (event === "lead.updated" || event === "message.created") setVersion((v) => v + 1);
  });

  // Поиск — после паузы в наборе, чтобы не дёргать сервер на каждую букву
  useEffect(() => {
    const timer = window.setTimeout(() => setQuery(search.trim()), 300);
    return () => window.clearTimeout(timer);
  }, [search]);

  useEffect(() => {
    let active = true;
    const params = new URLSearchParams();
    if (stage) params.set("stage", stage);
    if (query) params.set("search", query);
    apiGet<Lead[]>(`/api/v1/leads?${params.toString()}`)
      .then((data) => {
        if (!active) return;
        setLeads(data);
        setErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setErrors(inboxErrorText(e, "Не удалось загрузить лиды. Проверьте, что сервер запущен"));
      });
    return () => {
      active = false;
    };
  }, [stage, query, version]);

  const selected = leads?.find((l) => l.id === selectedId) ?? null;

  return (
    <div className="flex flex-col gap-16">
      <div className="flex flex-wrap items-end gap-16">
        <InputField
          label="Поиск"
          placeholder="Имя или телефон"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          className="w-xs"
        />
        <SelectField label="Этап" value={stage} onChange={(e) => setStage(e.target.value as LeadStage | "")}>
          <option value="">Все этапы</option>
          {stages.map((s) => (
            <option key={s.key} value={s.key}>
              {s.label}
            </option>
          ))}
        </SelectField>
        <div role="group" aria-label="Вид" className="flex rounded-xl bg-cloud p-4">
          {(
            [
              ["board", "Канбан"],
              ["list", "Список"],
            ] as const
          ).map(([key, label]) => (
            <button
              key={key}
              type="button"
              aria-pressed={view === key}
              onClick={() => setView(key)}
              className={cn(
                "rounded-lg px-16 py-8 text-button-label transition-colors duration-150 ease-standard",
                view === key ? "bg-paper text-ink shadow-card-white" : "text-slate hover:text-ink",
              )}
            >
              {label}
            </button>
          ))}
        </div>
      </div>

      <FormErrors messages={errors} />
      {leads === null && errors.length === 0 && <Text tone="slate">Загружаем лиды</Text>}
      {leads?.length === 0 && (
        <Card variant="cloud">
          <Text tone="slate">
            {stage || query
              ? "Лидов с такими условиями нет."
              : "Лидов пока нет. Лид создаётся сам, когда клиент впервые пишет боту Telegram бизнеса, подключённому в Настройках."}
          </Text>
        </Card>
      )}

      {leads && leads.length > 0 && (view === "board" ? <Board leads={leads} onOpen={setSelectedId} /> : <List leads={leads} onOpen={setSelectedId} />)}

      {selected && (
        <LeadPanel
          key={`${selected.id}-${selected.updatedAt}`}
          lead={selected}
          onClose={() => setSelectedId(null)}
          onChanged={() => setVersion((v) => v + 1)}
        />
      )}
    </div>
  );
}

function Board({ leads, onOpen }: { leads: Lead[]; onOpen: (id: string) => void }) {
  return (
    <div className="flex gap-16 overflow-x-auto pb-8">
      {stages.map((s) => {
        const column = leads.filter((l) => l.stage === s.key);
        return (
          <section key={s.key} className="flex w-3xs shrink-0 flex-col gap-8" aria-label={s.label}>
            <Text variant="small" tone="slate">
              {s.label} · <span className="tabular-nums">{column.length}</span>
            </Text>
            {column.map((l) => (
              <button
                key={l.id}
                type="button"
                onClick={() => onOpen(l.id)}
                className="flex flex-col gap-4 rounded-2xl border border-steel bg-paper p-12 text-left shadow-card-white transition-colors duration-150 ease-standard hover:bg-cloud"
              >
                <Text as="span" variant="body-compact">
                  {customerTitle(l.customer)}
                </Text>
                {l.need && (
                  <Text as="span" variant="small" tone="charcoal">
                    {l.need}
                  </Text>
                )}
                <Text as="span" variant="small" tone="slate">
                  {l.temperature ? temperatureLabel[l.temperature] : "статус не задан"}
                  {l.amount > 0 && ` · ${tenge(l.amount)}`}
                </Text>
              </button>
            ))}
          </section>
        );
      })}
    </div>
  );
}

function List({ leads, onOpen }: { leads: Lead[]; onOpen: (id: string) => void }) {
  return (
    <Card variant="paper" padding="none" className="overflow-x-auto">
      <table className="w-full border-collapse text-left">
        <thead className="bg-cloud">
          <tr className="text-small text-slate">
            <th className="px-16 py-8 font-regular">Клиент</th>
            <th className="px-16 py-8 font-regular">Этап</th>
            <th className="px-16 py-8 font-regular">Статус</th>
            <th className="px-16 py-8 text-right font-regular">Сумма</th>
            <th className="px-16 py-8 font-regular">Продавец</th>
            <th className="px-16 py-8 font-regular">Следующий шаг</th>
            <th className="px-16 py-8 font-regular">Обновлён</th>
          </tr>
        </thead>
        <tbody className="text-body-compact text-ink">
          {leads.map((l) => (
            <tr key={l.id} onClick={() => onOpen(l.id)} className="cursor-pointer border-t border-steel hover:bg-cloud">
              <td className="px-16 py-8">
                <button type="button" className="text-left" onClick={() => onOpen(l.id)}>
                  {customerTitle(l.customer)}
                </button>
              </td>
              <td className="px-16 py-8">{stageLabel[l.stage]}</td>
              <td className="px-16 py-8">{l.temperature ? temperatureLabel[l.temperature] : <span className="text-slate">—</span>}</td>
              <td className="px-16 py-8 text-right whitespace-nowrap tabular-nums">{l.amount > 0 ? tenge(l.amount) : <span className="text-slate">—</span>}</td>
              <td className="px-16 py-8">{l.sellerName ?? <span className="text-slate">—</span>}</td>
              <td className="px-16 py-8">{l.nextStep ?? <span className="text-slate">—</span>}</td>
              <td className="px-16 py-8 whitespace-nowrap tabular-nums text-slate">{messageTime(l.updatedAt)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </Card>
  );
}

const editableStages = stages.filter((s) => s.key !== "paid" && s.key !== "repeatSale");

/** Карточка лида (FR-306): правка этапа и полей, отказ с причиной, отметка оплаты с суммой (FR-305). */
function LeadPanel({ lead, onClose, onChanged }: { lead: Lead; onClose: () => void; onChanged: () => void }) {
  const isPaid = lead.stage === "paid" || lead.stage === "repeatSale";
  const [stage, setStage] = useState<LeadStage>(lead.stage);
  const [temperature, setTemperature] = useState<LeadTemperature | "">(lead.temperature ?? "");
  const [need, setNeed] = useState(lead.need ?? "");
  const [nextStep, setNextStep] = useState(lead.nextStep ?? "");
  const [refusalReason, setRefusalReason] = useState(lead.refusalReason ?? "");
  const [amount, setAmount] = useState("");
  const [errors, setErrors] = useState<string[]>([]);
  const [pending, setPending] = useState(false);

  async function save(event: FormEvent) {
    event.preventDefault();
    setPending(true);
    setErrors([]);
    try {
      await apiPatch(`/api/v1/leads/${lead.id}`, {
        stage,
        temperature: temperature || null,
        need: need || null,
        nextStep: nextStep || null,
        refusalReason: stage === "refused" ? refusalReason : null,
        sellerUserId: lead.sellerUserId,
      });
      onChanged();
    } catch (e) {
      setErrors(inboxErrorText(e, "Не удалось сохранить лид"));
    } finally {
      setPending(false);
    }
  }

  async function markPaid(event: FormEvent) {
    event.preventDefault();
    const value = Number(amount.replace(/\s/g, ""));
    if (!Number.isFinite(value) || value <= 0) {
      setErrors(["Введите сумму оплаты в тенге"]);
      return;
    }
    setPending(true);
    setErrors([]);
    try {
      await apiPost(`/api/v1/leads/${lead.id}/sales`, { amount: Math.round(value) });
      setAmount("");
      onChanged();
    } catch (e) {
      setErrors(inboxErrorText(e, "Не удалось отметить оплату"));
    } finally {
      setPending(false);
    }
  }

  return (
    <Card variant="paper" className="flex flex-col gap-16" aria-label="Карточка лида">
      <div className="flex flex-wrap items-start gap-16">
        <div className="flex min-w-0 flex-1 flex-col gap-4">
          <Text variant="body-large">{customerTitle(lead.customer)}</Text>
          <Text variant="small" tone="slate">
            {lead.customer.phone} · {channelLabel[lead.channel]} · {stageLabel[lead.stage]}
            {lead.amount > 0 && ` · оплачено ${tenge(lead.amount)}`}
            {lead.sellerName && ` · продавец ${lead.sellerName}`}
            {` · источник: ${leadSourceLabel(lead)}`}
          </Text>
          <Text variant="small" tone="slate">
            {lead.messagingConsent === null
              ? "Согласие на сообщения: ответа нет"
              : `Согласие на сообщения: ${lead.messagingConsent ? "дано" : "отказ"}${
                  lead.messagingConsentAt ? ` ${new Date(lead.messagingConsentAt).toLocaleDateString("ru-RU")}` : ""
                }`}
          </Text>
          <Link href="/inbox" className="text-small text-ink underline">
            Открыть переписку во Входящих
          </Link>
        </div>
        <Button variant="graphite" onClick={onClose}>
          Закрыть
        </Button>
      </div>

      <LeadSourceField lead={lead} onChanged={onChanged} />

      <form onSubmit={save} className="flex flex-col gap-16">
        <div className="grid gap-16 md:grid-cols-2">
          <SelectField label="Этап" value={stage} disabled={pending} onChange={(e) => setStage(e.target.value as LeadStage)}>
            {(isPaid ? stages : editableStages).map((s) => (
              <option key={s.key} value={s.key}>
                {s.label}
              </option>
            ))}
          </SelectField>
          <SelectField
            label="Статус"
            value={temperature}
            disabled={pending}
            onChange={(e) => setTemperature(e.target.value as LeadTemperature | "")}
            hint={lead.temperatureReason ?? undefined}
          >
            <option value="">Не задан</option>
            {(Object.keys(temperatureLabel) as LeadTemperature[]).map((t) => (
              <option key={t} value={t}>
                {temperatureLabel[t]}
              </option>
            ))}
          </SelectField>
          <TextAreaField label="Потребность" rows={2} maxLength={1000} value={need} disabled={pending} onChange={(e) => setNeed(e.target.value)} />
          <TextAreaField
            label="Следующий шаг"
            rows={2}
            maxLength={500}
            value={nextStep}
            disabled={pending}
            onChange={(e) => setNextStep(e.target.value)}
          />
          {stage === "refused" && (
            <TextAreaField
              label="Причина отказа"
              rows={2}
              required
              maxLength={500}
              value={refusalReason}
              disabled={pending}
              onChange={(e) => setRefusalReason(e.target.value)}
            />
          )}
        </div>
        <div>
          <Button type="submit" variant="aqua" disabled={pending}>
            Сохранить
          </Button>
        </div>
      </form>

      <form onSubmit={markPaid} className="flex flex-wrap items-end gap-16 rounded-xl bg-cloud p-16">
        <InputField
          label={isPaid ? "Ещё одна оплата, ₸" : "Сумма оплаты, ₸"}
          inputMode="numeric"
          value={amount}
          disabled={pending}
          onChange={(e) => setAmount(e.target.value)}
          hint="Оплату отмечает человек, сумма обязательна"
        />
        <Button type="submit" variant="graphite" disabled={pending || !amount.trim()}>
          Оплачено
        </Button>
      </form>

      <FormErrors messages={errors} />
    </Card>
  );
}
