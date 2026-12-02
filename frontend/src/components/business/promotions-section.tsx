"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { Button, Card, Heading, InputField, Text, TextAreaField } from "@/components/ui";
import { apiDelete, apiGet, apiPost, apiPut } from "@/lib/api";
import {
  businessErrorText,
  changedAt,
  formatDay,
  promotionStatusLabel,
  type Promotion,
  type PromotionStatus,
} from "@/lib/business";
import { cn } from "@/lib/cn";
import { useCanManageBusiness } from "@/lib/session";
import { FormErrors } from "./form-messages";

type PromotionDraft = { title: string; terms: string; startsOn: string; endsOn: string };

const emptyDraft: PromotionDraft = { title: "", terms: "", startsOn: "", endsOn: "" };

const statusMarker: Record<PromotionStatus, string> = {
  active: "bg-aqua-relay",
  scheduled: "bg-steel",
  ended: "bg-steel",
};

function period(p: Promotion) {
  if (p.startsOn && p.endsOn) return `${formatDay(p.startsOn)} — ${formatDay(p.endsOn)}`;
  if (p.startsOn) return `с ${formatDay(p.startsOn)}, без срока окончания`;
  if (p.endsOn) return `до ${formatDay(p.endsOn)}`;
  return "без срока";
}

/** Акции (7.4): агент упоминает скидки и акции только отсюда и только идущие. */
export function PromotionsSection() {
  const canManage = useCanManageBusiness();
  const [items, setItems] = useState<Promotion[] | null>(null);
  const [listErrors, setListErrors] = useState<string[]>([]);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [version, setVersion] = useState(0);

  const reload = useCallback(() => setVersion((v) => v + 1), []);

  useEffect(() => {
    let active = true;
    apiGet<Promotion[]>("/api/v1/promotions")
      .then((data) => {
        if (!active) return;
        setItems(data);
        setListErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setListErrors(businessErrorText(e, "Не удалось загрузить акции"));
      });
    return () => {
      active = false;
    };
  }, [version]);

  async function remove(item: Promotion) {
    if (!window.confirm(`Удалить акцию «${item.title}»?`)) return;
    try {
      await apiDelete(`/api/v1/promotions/${item.id}`);
      reload();
    } catch (e) {
      setListErrors(businessErrorText(e, "Не удалось удалить акцию"));
    }
  }

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Акции
        </Heading>
        <Text tone="slate">
          Агент говорит о скидках и акциях только если они есть здесь и идут сегодня. Попросит клиент скидку, которой нет, — агент её не пообещает.
        </Text>
      </div>

      <Card variant="paper" className="flex flex-col gap-16">
        {items === null && listErrors.length === 0 && <Text tone="slate">Загружаем акции</Text>}
        {items?.length === 0 && <Text tone="slate">Акций нет. Пока список пуст, агент не упоминает скидки и не обещает их.</Text>}
        {items && items.length > 0 && (
          <ul className="flex flex-col divide-y divide-steel">
            {items.map((item) =>
              editingId === item.id ? (
                <li key={item.id} className="py-12">
                  <PromotionForm
                    initial={{
                      title: item.title,
                      terms: item.terms,
                      startsOn: item.startsOn ?? "",
                      endsOn: item.endsOn ?? "",
                    }}
                    submitLabel="Сохранить"
                    onSubmit={(body) => apiPut(`/api/v1/promotions/${item.id}`, body)}
                    onDone={() => {
                      setEditingId(null);
                      reload();
                    }}
                    onCancel={() => setEditingId(null)}
                  />
                </li>
              ) : (
                <li key={item.id} className="flex flex-col gap-8 py-12 sm:flex-row sm:gap-16">
                  <div className="flex min-w-0 flex-1 flex-col gap-4">
                    <span className="flex items-center gap-8">
                      <span className={cn("size-8 shrink-0 rounded-md", statusMarker[item.status])} aria-hidden />
                      <Text as="span">{item.title}</Text>
                    </span>
                    <Text tone="charcoal" className="whitespace-pre-line">
                      {item.terms}
                    </Text>
                    <Text variant="small" tone="slate">
                      {promotionStatusLabel[item.status]} · {period(item)} · {changedAt(item.updatedAt)}
                    </Text>
                  </div>
                  {canManage && (
                  <div className="flex items-start gap-8">
                    <Button variant="graphite" onClick={() => setEditingId(item.id)}>
                      Изменить
                    </Button>
                    <Button variant="graphite" onClick={() => void remove(item)}>
                      Удалить
                    </Button>
                  </div>
                  )}
                </li>
              ),
            )}
          </ul>
        )}
        <FormErrors messages={listErrors} />
      </Card>

      {canManage && (
      <Card variant="cloud" className="flex flex-col gap-16">
        <Text variant="body-large">Добавить акцию</Text>
        <PromotionForm
          initial={emptyDraft}
          submitLabel="Добавить"
          resetOnDone
          onSubmit={(body) => apiPost("/api/v1/promotions", body)}
          onDone={reload}
        />
      </Card>
      )}
    </section>
  );
}

type PromotionBody = { title: string; terms: string; startsOn: string | null; endsOn: string | null };

type PromotionFormProps = {
  initial: PromotionDraft;
  submitLabel: string;
  resetOnDone?: boolean;
  onSubmit: (body: PromotionBody) => Promise<unknown>;
  onDone: () => void;
  onCancel?: () => void;
};

function PromotionForm({ initial, submitLabel, resetOnDone, onSubmit, onDone, onCancel }: PromotionFormProps) {
  const [draft, setDraft] = useState<PromotionDraft>(initial);
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setPending(true);
    setErrors([]);
    try {
      await onSubmit({
        title: draft.title,
        terms: draft.terms,
        startsOn: draft.startsOn || null,
        endsOn: draft.endsOn || null,
      });
      if (resetOnDone) setDraft(initial);
      onDone();
    } catch (e) {
      setErrors(businessErrorText(e, "Не удалось сохранить акцию"));
    } finally {
      setPending(false);
    }
  }

  return (
    <form onSubmit={handleSubmit} className="flex flex-col gap-16">
      <div className="grid gap-16 md:grid-cols-2">
        <InputField
          label="Название"
          required
          maxLength={200}
          placeholder="Коротко: как акцию назовёт продавец"
          value={draft.title}
          onChange={(e) => setDraft({ ...draft, title: e.target.value })}
        />
        <TextAreaField
          label="Условия"
          rows={2}
          required
          maxLength={1000}
          placeholder="На что действует, размер скидки, для кого"
          value={draft.terms}
          onChange={(e) => setDraft({ ...draft, terms: e.target.value })}
        />
      </div>
      <div className="flex flex-wrap items-end gap-16">
        <InputField
          label="Начало"
          type="date"
          value={draft.startsOn}
          onChange={(e) => setDraft({ ...draft, startsOn: e.target.value })}
          hint="Пусто — действует сразу"
        />
        <InputField
          label="Окончание"
          type="date"
          value={draft.endsOn}
          min={draft.startsOn || undefined}
          onChange={(e) => setDraft({ ...draft, endsOn: e.target.value })}
          hint="Пусто — без срока"
        />
      </div>
      <div className="flex flex-wrap items-center gap-16">
        <Button type="submit" variant="aqua" disabled={pending}>
          {pending ? "Сохраняем" : submitLabel}
        </Button>
        {onCancel && (
          <Button variant="graphite" onClick={onCancel} disabled={pending}>
            Отмена
          </Button>
        )}
      </div>
      <FormErrors messages={errors} />
    </form>
  );
}
