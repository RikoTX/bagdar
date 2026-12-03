"use client";

import { useState, type FormEvent } from "react";
import { Button, Card, InputField, Text, TextAreaField } from "@/components/ui";
import { FormErrors } from "@/components/business/form-messages";
import { apiPost } from "@/lib/api";
import { crisisErrorText, type Incident } from "@/lib/crisis";

type NewIncidentFormProps = {
  isOwner: boolean;
  onCreated: (id: string) => void;
};

/** Открыть инцидент вручную (FR-1301): сразу в работе, сроки шагов считаются с этого момента. */
export function NewIncidentForm({ isOwner, onCreated }: NewIncidentFormProps) {
  const [open, setOpen] = useState(false);
  const [title, setTitle] = useState("");
  const [what, setWhat] = useState("");
  const [busy, setBusy] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    try {
      const created = await apiPost<Incident>("/api/v1/incidents", { title, what: what || null, level: null });
      setTitle("");
      setWhat("");
      setOpen(false);
      setErrors([]);
      onCreated(created.id);
    } catch (err) {
      setErrors(crisisErrorText(err, "Не удалось открыть инцидент"));
    } finally {
      setBusy(false);
    }
  }

  if (!open) {
    return (
      <Button variant="graphite" className="self-start" onClick={() => setOpen(true)}>
        Открыть инцидент
      </Button>
    );
  }

  return (
    <Card variant="paper">
      <form onSubmit={submit} className="flex flex-col gap-12">
        <Text variant="body-compact">Новый инцидент</Text>
        <InputField label="Коротко, что случилось" value={title} onChange={(e) => setTitle(e.target.value)} required maxLength={200} />
        <TextAreaField label="Подробнее" value={what} onChange={(e) => setWhat(e.target.value)} maxLength={2000} />
        <Text variant="small" tone="slate">
          {isOwner
            ? "Сроки шагов пойдут с момента открытия. Уровень утвердите в карточке"
            : "Сроки шагов пойдут с момента открытия. Уровень утверждает владелец"}
        </Text>
        <FormErrors messages={errors} />
        <div className="flex flex-wrap gap-8">
          <Button type="submit" variant="aqua" disabled={busy || title.trim().length === 0}>
            Открыть
          </Button>
          <Button variant="graphite" onClick={() => setOpen(false)}>
            Отмена
          </Button>
        </div>
      </form>
    </Card>
  );
}
