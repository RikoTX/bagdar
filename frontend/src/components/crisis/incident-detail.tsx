"use client";

import Link from "next/link";
import { useEffect, useState, type FormEvent, type ReactNode } from "react";
import { Button, Card, FieldLabel, InputField, SelectField, Text, TextAreaField, fieldClass } from "@/components/ui";
import { FormErrors } from "@/components/business/form-messages";
import { apiGet, apiPatch } from "@/lib/api";
import { cn } from "@/lib/cn";
import {
  crisisErrorText,
  dateTime,
  fromLocalInput,
  levelDot,
  statusLabel,
  timeLeft,
  toLocalInput,
  toUpdate,
  type CrisisGuide,
  type FaultType,
  type Incident,
  type IncidentAssist,
  type IncidentLevel,
  type IncidentUpdate,
} from "@/lib/crisis";
import { IncidentSteps } from "./incident-steps";
import { IncidentStatements } from "./incident-statements";

type Member = { userId: string; name: string };

type IncidentDetailProps = {
  id: string;
  version: number;
  guide: CrisisGuide;
  /** Команда для выбора ответственного; null — список недоступен (не владелец) */
  members: Member[] | null;
  isOwner: boolean;
  now: number;
  onChanged: () => void;
};

/**
 * Карточка инцидента: статус, уровень (предлагает агент, утверждает владелец), факты и тип вины,
 * утечка данных со сроком уведомления органа, 10 шагов и заявления.
 */
export function IncidentDetail({ id, version, guide, members, isOwner, now, onChanged }: IncidentDetailProps) {
  const [incident, setIncident] = useState<Incident | null>(null);
  const [form, setForm] = useState<IncidentUpdate | null>(null);
  const [dirty, setDirty] = useState(false);
  const [busy, setBusy] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);

  useEffect(() => {
    let active = true;
    apiGet<Incident>(`/api/v1/incidents/${id}`)
      .then((data) => {
        if (!active) return;
        setIncident(data);
        setErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setErrors(crisisErrorText(e, "Не удалось загрузить инцидент"));
      });
    return () => {
      active = false;
    };
  }, [id, version]);

  // Подсказки агента пересчитываются после каждого изменения карточки
  const [assist, setAssist] = useState<IncidentAssist | null>(null);
  useEffect(() => {
    if (!incident) return;
    let active = true;
    apiGet<IncidentAssist>(`/api/v1/incidents/${incident.id}/assist`)
      .then((data) => {
        if (active) setAssist(data);
      })
      .catch(() => {
        if (active) setAssist(null);
      });
    return () => {
      active = false;
    };
  }, [incident]);

  // Свежие данные с сервера не затирают несохранённую правку формы
  const [syncedFrom, setSyncedFrom] = useState<Incident | null>(null);
  if (incident && incident !== syncedFrom) {
    setSyncedFrom(incident);
    if (!dirty) setForm(toUpdate(incident));
  }

  if (!incident || !form) {
    return (
      <Card variant="paper" className="flex flex-col gap-8">
        {errors.length === 0 && <Text tone="slate">Загружаем инцидент</Text>}
        <FormErrors messages={errors} />
      </Card>
    );
  }

  const current = incident;

  function edit(patch: Partial<IncidentUpdate>) {
    setForm((f) => (f ? { ...f, ...patch } : f));
    setDirty(true);
  }

  async function save(patch: Partial<IncidentUpdate> = {}) {
    if (!form) return;
    setBusy(true);
    try {
      const saved = await apiPatch<Incident>(`/api/v1/incidents/${current.id}`, { ...form, ...patch });
      setDirty(false);
      setForm(toUpdate(saved));
      setIncident(saved);
      setErrors([]);
      onChanged();
    } catch (e) {
      setErrors(crisisErrorText(e, "Не удалось сохранить инцидент"));
    } finally {
      setBusy(false);
    }
  }

  function submit(e: FormEvent) {
    e.preventDefault();
    void save();
  }

  const strategy = guide.strategies.find((s) => s.faultType === form.faultType) ?? null;
  const shownLevel = current.level ?? current.suggestedLevel;
  const levelInfo = guide.levels.find((l) => l.level === shownLevel) ?? null;
  const suggestion = assist?.suggestion ?? null;
  const suggestionDiffers =
    suggestion !== null && current.status !== "dismissed" && ((isOwner && suggestion.level !== current.level) || suggestion.faultType !== current.faultType);
  const notifyDue = current.authorityNotifyDueAt && !current.authorityNotifiedAt ? timeLeft(current.authorityNotifyDueAt, now) : null;

  return (
    <div className="flex flex-col gap-16">
      <Card variant="paper" className="flex flex-col gap-16">
        <div className="flex flex-wrap items-start justify-between gap-16">
          <div className="flex min-w-0 flex-col gap-4">
            <Text variant="body-large">{current.title}</Text>
            <Text variant="small" tone="slate">
              {statusLabel[current.status]}
              {current.openedAt && ` · открыт ${dateTime(current.openedAt)}`}
              {current.closedAt && ` · ${current.status === "dismissed" ? "отклонён" : "закрыт"} ${dateTime(current.closedAt)}`}
              {current.proposedByAgent && " · предложил агент по жалобе в диалоге"}
            </Text>
            {current.conversationId && (
              <Link href={`/inbox?conversation=${current.conversationId}`} className="text-small text-ink underline underline-offset-4">
                Открыть диалог с жалобой
              </Link>
            )}
          </div>
          <div className="flex flex-wrap gap-8">
            {current.status === "proposed" && (
              <>
                <Button variant="aqua" disabled={busy} onClick={() => void save({ status: "open" })}>
                  Открыть инцидент
                </Button>
                <Button variant="graphite" disabled={busy} onClick={() => void save({ status: "dismissed" })}>
                  Отклонить
                </Button>
              </>
            )}
            {current.status === "open" && (
              <Button variant="graphite" disabled={busy} onClick={() => void save({ status: "closed" })}>
                Закрыть инцидент
              </Button>
            )}
            {current.status === "closed" && (
              <Button variant="graphite" disabled={busy} onClick={() => void save({ status: "open" })}>
                Вернуть в работу
              </Button>
            )}
          </div>
        </div>

        <FormErrors messages={errors} />

        <Section title="Уровень">
          {suggestion && suggestionDiffers && (
            <div className="flex flex-col gap-8 rounded-lg bg-cloud p-12">
              <Text variant="small">
                <span className="text-slate">По фактам агент предлагает: </span>
                {guide.levels.find((l) => l.level === suggestion.level)?.title} ·{" "}
                {guide.strategies.find((s) => s.faultType === suggestion.faultType)?.title}
                <span className="block text-slate">Почему: {suggestion.reason}</span>
              </Text>
              <Button
                variant="graphite"
                className="self-start"
                disabled={busy || dirty}
                onClick={() => void save(isOwner ? { level: suggestion.level, faultType: suggestion.faultType } : { faultType: suggestion.faultType })}
              >
                {isOwner ? "Принять уровень и тип вины" : "Принять тип вины"}
              </Button>
              {dirty && (
                <Text variant="small" tone="slate">
                  Сначала сохраните факты
                </Text>
              )}
            </div>
          )}
          {current.suggestedLevel && current.level === null && (
            <Text variant="small">
              <span className="text-slate">Агент предлагает: </span>
              {guide.levels.find((l) => l.level === current.suggestedLevel)?.title}
              {current.suggestedLevelReason && <span className="block text-slate">{current.suggestedLevelReason}</span>}
            </Text>
          )}
          {current.level && (
            <Text variant="small">
              <span className="text-slate">Утверждён: </span>
              {guide.levels.find((l) => l.level === current.level)?.title}
              {current.levelApprovedByName && <span className="text-slate"> · {current.levelApprovedByName}</span>}
            </Text>
          )}
          <div className="flex flex-wrap gap-4" role="group" aria-label="Уровень инцидента">
            {guide.levels.map((l) => (
              <LevelButton
                key={l.level}
                level={l.level}
                title={l.title}
                active={current.level === l.level}
                disabled={!isOwner || busy || current.status === "dismissed"}
                onClick={() => void save({ level: l.level })}
              />
            ))}
          </div>
          {levelInfo && (
            <Text variant="small" tone="slate">
              {levelInfo.example}. Действие: {levelInfo.action}. Срок: {levelInfo.dueText}
            </Text>
          )}
          {!isOwner && (
            <Text variant="small" tone="slate">
              Уровень утверждает владелец
            </Text>
          )}
        </Section>

        <Section title="Утечка персональных данных">
          <label className="flex items-center gap-8 text-body-compact text-ink">
            <input
              type="checkbox"
              checked={current.dataBreach}
              disabled={busy}
              onChange={(e) => void save({ dataBreach: e.target.checked, authorityNotified: false })}
            />
            Есть утечка персональных данных
          </label>
          {current.dataBreach && current.authorityNotifyDueAt && (
            <div className="flex flex-col gap-8 rounded-lg bg-cloud p-12">
              <Text variant="small">
                Уведомите уполномоченный орган в течение рабочего дня — до {dateTime(current.authorityNotifyDueAt)}
              </Text>
              {notifyDue && (
                <Text variant="small" tone={notifyDue.overdue ? "danger" : "charcoal"} className="tabular-nums">
                  {notifyDue.text}
                </Text>
              )}
              <label className="flex items-center gap-8 text-small text-ink">
                <input
                  type="checkbox"
                  checked={current.authorityNotifiedAt !== null}
                  disabled={busy}
                  onChange={(e) => void save({ authorityNotified: e.target.checked })}
                />
                Орган уведомлён
                {current.authorityNotifiedAt && <span className="text-slate">{dateTime(current.authorityNotifiedAt)}</span>}
              </label>
            </div>
          )}
        </Section>
      </Card>

      <Card variant="paper">
        <form onSubmit={submit} className="flex flex-col gap-16">
          <div className="flex flex-col gap-4">
            <Text variant="body-compact">Факты</Text>
            <Text variant="small" tone="slate">
              Заявления заполняются только этими полями. Чего нет в карточке, того не будет и в тексте
            </Text>
          </div>

          <InputField label="Название" value={form.title} onChange={(e) => edit({ title: e.target.value })} required maxLength={200} />
          <TextAreaField label="Что произошло" value={form.what ?? ""} onChange={(e) => edit({ what: e.target.value })} maxLength={2000} />
          <div className="grid gap-16 md:grid-cols-2">
            <InputField label="Когда" value={form.whenText ?? ""} onChange={(e) => edit({ whenText: e.target.value })} maxLength={500} />
            <InputField label="Где" value={form.where ?? ""} onChange={(e) => edit({ where: e.target.value })} maxLength={500} />
          </div>
          <TextAreaField label="Кто пострадал" value={form.whoAffected ?? ""} onChange={(e) => edit({ whoAffected: e.target.value })} maxLength={1000} />
          <TextAreaField label="Доказательства" value={form.evidence ?? ""} onChange={(e) => edit({ evidence: e.target.value })} maxLength={2000} />

          <SelectField
            label="Тип вины"
            value={form.faultType ?? ""}
            onChange={(e) => edit({ faultType: (e.target.value || null) as FaultType | null })}
            hint={strategy ? `Стратегия: ${strategy.strategy}` : "Выберите после сбора фактов — от него зависит стратегия ответа"}
          >
            <option value="">Не выбран</option>
            {guide.strategies.map((s) => (
              <option key={s.faultType} value={s.faultType}>
                {s.title}
              </option>
            ))}
          </SelectField>

          <TextAreaField label="Что уже сделали" value={form.actionsTaken ?? ""} onChange={(e) => edit({ actionsTaken: e.target.value })} maxLength={2000} />
          <TextAreaField
            label="Решение для пострадавших"
            hint="Компенсацию обещает только человек — агент это поле не заполняет"
            value={form.remedy ?? ""}
            onChange={(e) => edit({ remedy: e.target.value })}
            maxLength={2000}
          />
          <TextAreaField label="Меры, чтобы не повторилось" value={form.measures ?? ""} onChange={(e) => edit({ measures: e.target.value })} maxLength={2000} />
          <div className="grid gap-16 md:grid-cols-2">
            <InputField label="Контакт для пострадавших" value={form.contact ?? ""} onChange={(e) => edit({ contact: e.target.value })} maxLength={500} />
            <FieldLabel label="Следующее обновление">
              <input
                type="datetime-local"
                className={cn(fieldClass, "h-40")}
                value={toLocalInput(form.nextUpdateAt)}
                onChange={(e) => edit({ nextUpdateAt: fromLocalInput(e.target.value) })}
              />
            </FieldLabel>
          </div>
          {members ? (
            <SelectField
              label="Ответственный"
              value={form.responsibleUserId ?? ""}
              onChange={(e) => edit({ responsibleUserId: e.target.value || null })}
            >
              <option value="">Не назначен</option>
              {members.map((m) => (
                <option key={m.userId} value={m.userId}>
                  {m.name}
                </option>
              ))}
            </SelectField>
          ) : (
            <Text variant="small">
              <span className="text-slate">Ответственный: </span>
              {current.responsibleName ?? "не назначен — назначает владелец"}
            </Text>
          )}

          <div className="flex flex-wrap items-center gap-8">
            <Button type="submit" variant="graphite" disabled={busy || !dirty}>
              Сохранить факты
            </Button>
            {dirty && (
              <Text as="span" variant="small" tone="slate">
                Есть несохранённые изменения
              </Text>
            )}
          </div>
        </form>
      </Card>

      {current.status !== "proposed" && current.status !== "dismissed" && (
        <IncidentSteps incident={current} assist={assist} members={members} now={now} onSaved={(saved) => { setIncident(saved); onChanged(); }} />
      )}

      {current.status !== "proposed" && current.status !== "dismissed" && (
        <IncidentStatements incident={current} guide={guide} isOwner={isOwner} dirty={dirty} onChanged={onChanged} />
      )}
    </div>
  );
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="flex flex-col gap-8 border-t border-steel pt-16">
      <Text variant="body-compact">{title}</Text>
      {children}
    </section>
  );
}

type LevelButtonProps = { level: IncidentLevel; title: string; active: boolean; disabled: boolean; onClick: () => void };

function LevelButton({ level, title, active, disabled, onClick }: LevelButtonProps) {
  return (
    <button
      type="button"
      aria-pressed={active}
      disabled={disabled}
      onClick={onClick}
      className={cn(
        "flex items-center gap-8 rounded-lg border px-8 py-4 text-small transition-colors duration-150 ease-standard",
        active ? "border-ink bg-cloud text-ink" : "border-steel text-charcoal enabled:hover:bg-cloud",
        "disabled:cursor-not-allowed",
      )}
    >
      <span className={cn("size-8 rounded-md", levelDot[level])} aria-hidden />
      {title}
    </button>
  );
}
