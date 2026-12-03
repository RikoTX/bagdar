"use client";

import Link from "next/link";
import { useState } from "react";
import { Card, Text, fieldClass } from "@/components/ui";
import { FormErrors } from "@/components/business/form-messages";
import { apiPatch } from "@/lib/api";
import { cn } from "@/lib/cn";
import {
  crisisErrorText,
  dateTime,
  stepStatusLabel,
  timeLeft,
  type Incident,
  type IncidentAssist,
  type IncidentStep,
  type StepStatus,
} from "@/lib/crisis";
import { StepAssistBlock } from "./step-assist";

type Member = { userId: string; name: string };

type IncidentStepsProps = {
  incident: Incident;
  /** Подсказки агента; null — ещё загружаются или недоступны */
  assist: IncidentAssist | null;
  members: Member[] | null;
  now: number;
  onSaved: (incident: Incident) => void;
};

const statuses: StepStatus[] = ["pending", "inProgress", "done"];

/** 10 шагов (FR-1303): срок с таймером, ответственный, статус, заметки и что делает агент. */
export function IncidentSteps({ incident, assist, members, now, onSaved }: IncidentStepsProps) {
  const [errors, setErrors] = useState<string[]>([]);
  const [busyStep, setBusyStep] = useState<number | null>(null);
  const editable = incident.status === "open";

  async function update(step: IncidentStep, patch: Partial<Pick<IncidentStep, "status" | "responsibleUserId" | "notes">>) {
    setBusyStep(step.number);
    try {
      const saved = await apiPatch<Incident>(`/api/v1/incidents/${incident.id}/steps/${step.number}`, {
        status: patch.status ?? step.status,
        responsibleUserId: patch.responsibleUserId !== undefined ? patch.responsibleUserId : step.responsibleUserId,
        notes: patch.notes !== undefined ? patch.notes : step.notes,
      });
      setErrors([]);
      onSaved(saved);
    } catch (e) {
      setErrors(crisisErrorText(e, "Не удалось сохранить шаг"));
    } finally {
      setBusyStep(null);
    }
  }

  const done = incident.steps.filter((s) => s.status === "done").length;

  return (
    <Card variant="paper" padding="none" className="flex flex-col">
      <div className="flex flex-col gap-4 p-16">
        <div className="flex items-baseline justify-between gap-8">
          <Text variant="body-compact">Шаги</Text>
          <Text as="span" variant="technical" tone="slate" className="tabular-nums">
            {done} из {incident.steps.length}
          </Text>
        </div>
        {!editable && (
          <Text variant="small" tone="slate">
            Инцидент закрыт — шаги только для просмотра
          </Text>
        )}
        <FormErrors messages={errors} />
      </div>

      <ol className="flex flex-col">
        {incident.steps.map((step) => {
          const due = step.dueAt && step.status !== "done" ? timeLeft(step.dueAt, now) : null;
          const busy = busyStep === step.number;
          return (
            <li key={step.number} className="grid gap-8 border-t border-steel px-16 py-12 md:grid-cols-3">
              <div className="flex flex-col gap-4 md:col-span-2">
                <Text variant="body-compact">
                  <span className="font-mono text-slate tabular-nums">{step.number}. </span>
                  {step.title}
                </Text>
                <Text variant="small" tone="slate">
                  Срок: {step.dueText}
                  {step.dueAt && ` · до ${dateTime(step.dueAt)}`}
                </Text>
                {due && (
                  <Text variant="small" tone={due.overdue ? "danger" : "charcoal"} className="tabular-nums">
                    {due.text}
                  </Text>
                )}
                {step.status === "done" && step.completedAt && (
                  <Text variant="small" tone="slate">
                    Сделано {dateTime(step.completedAt)}
                    {step.completedByName && ` · ${step.completedByName}`}
                  </Text>
                )}
                <Text variant="small" tone="slate">
                  Агент: {step.agentRole}
                </Text>
                {assist && <PlaybookRef number={step.number} playbook={assist.playbook} />}
                {assist && editable && step.status !== "done" && <StepAssistBlock number={step.number} assist={assist} />}
                <StepNotes step={step} disabled={!editable || busy} onSave={(notes) => void update(step, { notes })} />
              </div>
              <div className="flex flex-col gap-8">
                <select
                  aria-label={`Статус шага ${step.number}`}
                  className={cn(fieldClass, "h-40")}
                  value={step.status}
                  disabled={!editable || busy}
                  onChange={(e) => void update(step, { status: e.target.value as StepStatus })}
                >
                  {statuses.map((s) => (
                    <option key={s} value={s}>
                      {stepStatusLabel[s]}
                    </option>
                  ))}
                </select>
                {members ? (
                  <select
                    aria-label={`Ответственный за шаг ${step.number}`}
                    className={cn(fieldClass, "h-40")}
                    value={step.responsibleUserId ?? ""}
                    disabled={!editable || busy}
                    onChange={(e) => void update(step, { responsibleUserId: e.target.value || null })}
                  >
                    <option value="">Ответственный не назначен</option>
                    {members.map((m) => (
                      <option key={m.userId} value={m.userId}>
                        {m.name}
                      </option>
                    ))}
                  </select>
                ) : (
                  <Text variant="small" tone="slate">
                    {step.responsibleName ?? "Ответственный не назначен"}
                  </Text>
                )}
              </div>
            </li>
          );
        })}
      </ol>
    </Card>
  );
}

/** Ссылка шага на пункт кризисной инструкции (6.13: каждый совет ссылается на пункт). */
function PlaybookRef({ number, playbook }: { number: number; playbook: IncidentAssist["playbook"] }) {
  if (!playbook) {
    return (
      <Text variant="small" tone="slate">
        Кризисная инструкция не утверждена —{" "}
        <Link href="/settings" className="underline underline-offset-4 hover:text-ink">
          утвердить в Настройках
        </Link>
      </Text>
    );
  }

  const item = playbook.items[number - 1];
  if (!item) return null;
  return (
    <Text variant="small" tone="charcoal">
      <span className="text-slate">
        Инструкция v{playbook.version}, п. {number}:{" "}
      </span>
      {item}
    </Text>
  );
}

/** Заметки шага: сохраняются, когда поле теряет фокус. */
function StepNotes({ step, disabled, onSave }: { step: IncidentStep; disabled: boolean; onSave: (notes: string | null) => void }) {
  const [value, setValue] = useState(step.notes ?? "");
  const [syncedFrom, setSyncedFrom] = useState(step.notes);
  if (step.notes !== syncedFrom) {
    setSyncedFrom(step.notes);
    setValue(step.notes ?? "");
  }

  return (
    <input
      aria-label={`Заметки к шагу ${step.number}`}
      placeholder="Заметки"
      className={cn(fieldClass, "h-40")}
      value={value}
      disabled={disabled}
      maxLength={4000}
      onChange={(e) => setValue(e.target.value)}
      onBlur={() => {
        const next = value.trim() || null;
        if (next !== (step.notes ?? null)) onSave(next);
      }}
    />
  );
}
