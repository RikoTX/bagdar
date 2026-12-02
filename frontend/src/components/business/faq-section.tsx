"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { Button, Card, Heading, SelectField, Text, TextAreaField } from "@/components/ui";
import { apiDelete, apiGet, apiPost, apiPut } from "@/lib/api";
import { businessErrorText, changedAt, languageLabel, type FaqItem, type Language } from "@/lib/business";
import { useCanManageBusiness } from "@/lib/session";
import { FormErrors } from "./form-messages";

type FaqDraft = { question: string; answer: string; language: Language };

const emptyDraft: FaqDraft = { question: "", answer: "", language: "ru" };

/** FAQ бизнеса (FR-104): готовые ответы на частые вопросы, агент отвечает по ним. */
export function FaqSection() {
  const canManage = useCanManageBusiness();
  const [items, setItems] = useState<FaqItem[] | null>(null);
  const [listErrors, setListErrors] = useState<string[]>([]);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [version, setVersion] = useState(0);

  const reload = useCallback(() => setVersion((v) => v + 1), []);

  useEffect(() => {
    let active = true;
    apiGet<FaqItem[]>("/api/v1/faq")
      .then((data) => {
        if (!active) return;
        setItems(data);
        setListErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setListErrors(businessErrorText(e, "Не удалось загрузить FAQ"));
      });
    return () => {
      active = false;
    };
  }, [version]);

  async function remove(item: FaqItem) {
    if (!window.confirm(`Удалить вопрос «${item.question}»?`)) return;
    try {
      await apiDelete(`/api/v1/faq/${item.id}`);
      reload();
    } catch (e) {
      setListErrors(businessErrorText(e, "Не удалось удалить вопрос"));
    }
  }

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Частые вопросы
        </Heading>
        <Text tone="slate">
          Вопросы, которые клиенты задают чаще всего, и ваши ответы. Агент отвечает по ним и не дописывает от себя.
        </Text>
      </div>

      <Card variant="paper" className="flex flex-col gap-16">
        {items === null && listErrors.length === 0 && <Text tone="slate">Загружаем вопросы</Text>}
        {items?.length === 0 && (
          <Text tone="slate">
            {canManage ? "Вопросов пока нет. Добавьте первый ниже, например про размеры или возврат." : "Вопросов пока нет. Их добавляет владелец бизнеса."}
          </Text>
        )}
        {items && items.length > 0 && (
          <ul className="flex flex-col divide-y divide-steel">
            {items.map((item) =>
              editingId === item.id ? (
                <li key={item.id} className="py-12">
                  <FaqForm
                    initial={{ question: item.question, answer: item.answer, language: item.language }}
                    submitLabel="Сохранить"
                    onSubmit={(draft) => apiPut(`/api/v1/faq/${item.id}`, draft)}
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
                    <Text>{item.question}</Text>
                    <Text tone="charcoal" className="whitespace-pre-line">
                      {item.answer}
                    </Text>
                    <Text variant="small" tone="slate">
                      {languageLabel[item.language]} · {changedAt(item.updatedAt)}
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
        <Text variant="body-large">Добавить вопрос</Text>
        <FaqForm initial={emptyDraft} submitLabel="Добавить" resetOnDone onSubmit={(draft) => apiPost("/api/v1/faq", draft)} onDone={reload} />
      </Card>
      )}
    </section>
  );
}

type FaqFormProps = {
  initial: FaqDraft;
  submitLabel: string;
  resetOnDone?: boolean;
  onSubmit: (draft: FaqDraft) => Promise<unknown>;
  onDone: () => void;
  onCancel?: () => void;
};

function FaqForm({ initial, submitLabel, resetOnDone, onSubmit, onDone, onCancel }: FaqFormProps) {
  const [draft, setDraft] = useState<FaqDraft>(initial);
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setPending(true);
    setErrors([]);
    try {
      await onSubmit(draft);
      if (resetOnDone) setDraft(initial);
      onDone();
    } catch (e) {
      setErrors(businessErrorText(e, "Не удалось сохранить вопрос"));
    } finally {
      setPending(false);
    }
  }

  return (
    <form onSubmit={handleSubmit} className="flex flex-col gap-16">
      <div className="grid gap-16 md:grid-cols-2">
        <TextAreaField
          label="Вопрос"
          rows={2}
          required
          maxLength={500}
          placeholder="Как клиенты обычно спрашивают"
          value={draft.question}
          onChange={(e) => setDraft({ ...draft, question: e.target.value })}
        />
        <TextAreaField
          label="Ответ"
          rows={2}
          required
          maxLength={2000}
          value={draft.answer}
          onChange={(e) => setDraft({ ...draft, answer: e.target.value })}
        />
      </div>
      <div className="flex flex-wrap items-end gap-16">
        <SelectField
          label="Язык"
          value={draft.language}
          onChange={(e) => setDraft({ ...draft, language: e.target.value as Language })}
        >
          {(Object.keys(languageLabel) as Language[]).map((l) => (
            <option key={l} value={l}>
              {languageLabel[l]}
            </option>
          ))}
        </SelectField>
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
