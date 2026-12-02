"use client";

import { useEffect, useState, type FormEvent } from "react";
import { Button, Card, FieldLabel, InputField, SelectField, Text, TextAreaField, fieldClass } from "@/components/ui";
import { apiGet, apiPut } from "@/lib/api";
import {
  businessErrorText,
  changedAt,
  days,
  languageLabel,
  toneLabel,
  type BusinessProfile,
  type Language,
  type ProfileField,
  type ScheduleDay,
  type Tone,
} from "@/lib/business";
import { cn } from "@/lib/cn";
import { useCanManageBusiness } from "@/lib/session";
import { FormErrors } from "./form-messages";

type Draft = {
  name: string;
  niche: string;
  city: string;
  whatsAppNumber: string;
  instagram: string;
  telegram: string;
  delivery: string;
  payment: string;
  tone: Tone | "";
  languages: Language[];
  schedule: ScheduleDay[] | null;
};

function toDraft(p: BusinessProfile): Draft {
  return {
    name: p.name,
    niche: p.niche ?? "",
    city: p.city ?? "",
    whatsAppNumber: p.whatsAppNumber ?? "",
    instagram: p.instagram ? `@${p.instagram}` : "",
    telegram: p.telegram ? `@${p.telegram}` : "",
    delivery: p.delivery ?? "",
    payment: p.payment ?? "",
    tone: p.tone ?? "",
    languages: p.languages,
    schedule: p.schedule,
  };
}

/** Пустой график: часы вводит владелец, ничего не подставляем за него */
function emptySchedule(): ScheduleDay[] {
  return days.map((d) => ({ day: d.key, closed: false, opens: null, closes: null }));
}

const timeClass = cn(fieldClass, "h-40");

/**
 * Профиль бизнеса (FR-101): из него агент отвечает клиентам про график, доставку и оплату.
 * Под каждым полем — когда оно менялось (FR-106). Менять может только владелец, остальные видят.
 */
export function ProfileSection() {
  const canManage = useCanManageBusiness();
  const [profile, setProfile] = useState<BusinessProfile | null>(null);
  const [draft, setDraft] = useState<Draft | null>(null);
  const [loadErrors, setLoadErrors] = useState<string[]>([]);
  const [errors, setErrors] = useState<string[]>([]);
  const [pending, setPending] = useState(false);
  const [saved, setSaved] = useState(false);
  const [quick, setQuick] = useState({ opens: "", closes: "" });

  useEffect(() => {
    let active = true;
    apiGet<BusinessProfile>("/api/v1/business")
      .then((data) => {
        if (!active) return;
        setProfile(data);
        setDraft(toDraft(data));
      })
      .catch((e: unknown) => {
        if (active) setLoadErrors(businessErrorText(e, "Не удалось загрузить профиль. Проверьте, что сервер запущен"));
      });
    return () => {
      active = false;
    };
  }, []);

  const dirty = profile !== null && draft !== null && JSON.stringify(draft) !== JSON.stringify(toDraft(profile));

  // Не потерять введённое: браузер спросит перед закрытием или перезагрузкой страницы
  useEffect(() => {
    if (!dirty) return;
    const warn = (e: BeforeUnloadEvent) => e.preventDefault();
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [dirty]);

  function update<K extends keyof Draft>(key: K, value: Draft[K]) {
    setDraft((d) => (d ? { ...d, [key]: value } : d));
    setSaved(false);
  }

  function updateDay(index: number, patch: Partial<ScheduleDay>) {
    setDraft((d) => {
      if (!d?.schedule) return d;
      return { ...d, schedule: d.schedule.map((day, i) => (i === index ? { ...day, ...patch } : day)) };
    });
    setSaved(false);
  }

  /** Одни часы на все рабочие дни: вводятся один раз, потом можно поправить отдельные дни */
  function applyToWorkingDays() {
    setDraft((d) => {
      if (!d) return d;
      const schedule = (d.schedule ?? emptySchedule()).map((day) =>
        day.closed ? day : { ...day, opens: quick.opens || null, closes: quick.closes || null },
      );
      return { ...d, schedule };
    });
    setSaved(false);
  }

  function toggleLanguage(language: Language, on: boolean) {
    setDraft((d) => {
      if (!d) return d;
      const set = new Set(d.languages);
      if (on) set.add(language);
      else set.delete(language);
      return { ...d, languages: (["ru", "kk"] as Language[]).filter((l) => set.has(l)) };
    });
    setSaved(false);
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!draft) return;
    setPending(true);
    setErrors([]);
    setSaved(false);
    try {
      const data = await apiPut<BusinessProfile>("/api/v1/business", {
        ...draft,
        tone: draft.tone === "" ? null : draft.tone,
        schedule: draft.schedule?.map((d) => (d.closed ? { ...d, opens: null, closes: null } : d)) ?? null,
      });
      setProfile(data);
      setDraft(toDraft(data));
      setSaved(true);
    } catch (e) {
      setErrors(businessErrorText(e, "Не удалось сохранить профиль"));
    } finally {
      setPending(false);
    }
  }

  function reset() {
    if (profile) setDraft(toDraft(profile));
    setErrors([]);
  }

  const hint = (field: ProfileField) => changedAt(profile?.fieldUpdatedAt[field]);

  if (loadErrors.length > 0) {
    return (
      <Card variant="cloud">
        <FormErrors messages={loadErrors} />
      </Card>
    );
  }

  if (!draft) {
    return (
      <Card variant="cloud">
        <Text tone="slate">Загружаем профиль</Text>
      </Card>
    );
  }

  return (
    <form onSubmit={handleSubmit} className="flex flex-col gap-16">
      {!canManage && (
        <Card variant="cloud">
          <Text tone="slate">Менять профиль может только владелец. Если здесь ошибка — сообщите ему.</Text>
        </Card>
      )}

      <fieldset disabled={!canManage || pending} className="flex min-w-0 flex-col gap-16">
        <Card variant="paper" className="flex flex-col gap-16">
          <Text variant="body-large">О бизнесе</Text>
          <div className="grid gap-16 md:grid-cols-3">
            <InputField
              label="Название"
              required
              maxLength={200}
              value={draft.name}
              onChange={(e) => update("name", e.target.value)}
              hint={hint("name")}
            />
            <InputField
              label="Ниша"
              placeholder="Чем занимается бизнес"
              maxLength={200}
              value={draft.niche}
              onChange={(e) => update("niche", e.target.value)}
              hint={hint("niche")}
            />
            <InputField
              label="Город"
              maxLength={100}
              value={draft.city}
              onChange={(e) => update("city", e.target.value)}
              hint={hint("city")}
            />
          </div>
        </Card>

        <Card variant="paper" className="flex flex-col gap-16">
          <div className="flex flex-col gap-4">
            <Text variant="body-large">Контакты</Text>
            <Text variant="small" tone="slate">
              Номер WhatsApp — тот, на который пишут клиенты. Подключение канала появится в Настройках, сейчас номер нужен агенту для ответов.
            </Text>
          </div>
          <div className="grid gap-16 md:grid-cols-3">
            <InputField
              label="WhatsApp"
              type="tel"
              placeholder="+7 700 000 00 00"
              value={draft.whatsAppNumber}
              onChange={(e) => update("whatsAppNumber", e.target.value)}
              hint={hint("whatsAppNumber")}
            />
            <InputField
              label="Instagram"
              placeholder="@имя_аккаунта или ссылка"
              value={draft.instagram}
              onChange={(e) => update("instagram", e.target.value)}
              hint={hint("instagram")}
            />
            <InputField
              label="Telegram"
              placeholder="@имя или ссылка t.me"
              value={draft.telegram}
              onChange={(e) => update("telegram", e.target.value)}
              hint={hint("telegram")}
            />
          </div>
        </Card>

        <Card variant="paper" className="flex flex-col gap-16">
          <div className="flex flex-col gap-4">
            <Text variant="body-large">График работы</Text>
            <Text variant="small" tone="slate">
              {hint("schedule")}
            </Text>
          </div>

          {draft.schedule === null && !canManage && <Text tone="slate">График не указан.</Text>}

          {canManage && (
            <div className="flex flex-col gap-8 rounded-xl bg-cloud p-16">
              <Text variant="small" tone="slate">
                Введите часы один раз — они встанут во все рабочие дни. Потом отметьте выходные и поправьте отдельные дни, если нужно.
              </Text>
              <div className="flex flex-wrap items-center gap-8">
                <input
                  type="time"
                  aria-label="Открытие для всех дней"
                  value={quick.opens}
                  onChange={(e) => setQuick({ ...quick, opens: e.target.value })}
                  className={timeClass}
                />
                <Text as="span" tone="slate">
                  до
                </Text>
                <input
                  type="time"
                  aria-label="Закрытие для всех дней"
                  value={quick.closes}
                  onChange={(e) => setQuick({ ...quick, closes: e.target.value })}
                  className={timeClass}
                />
                <Button variant="graphite" disabled={!quick.opens || !quick.closes} onClick={applyToWorkingDays}>
                  Поставить во все рабочие дни
                </Button>
              </div>
              {draft.schedule === null && (
                <Text variant="small" tone="slate">
                  Пока график не указан, агент не отвечает на вопрос «до скольки работаете?» и зовёт продавца.
                </Text>
              )}
            </div>
          )}

          {draft.schedule !== null && (
            <ul className="flex flex-col divide-y divide-steel">
              {draft.schedule.map((day, i) => {
                const label = days.find((d) => d.key === day.day)?.label ?? day.day;
                return (
                  <li key={day.day} className="flex flex-wrap items-center gap-x-16 gap-y-8 py-8">
                    <Text as="span" className="w-120 shrink-0">
                      {label}
                    </Text>
                    <label className="flex items-center gap-8 text-body text-charcoal">
                      <input type="checkbox" checked={day.closed} onChange={(e) => updateDay(i, { closed: e.target.checked })} />
                      Выходной
                    </label>
                    {!day.closed && (
                      <span className="flex items-center gap-8">
                        <input
                          type="time"
                          aria-label={`${label}: открытие`}
                          required
                          value={day.opens ?? ""}
                          onChange={(e) => updateDay(i, { opens: e.target.value || null })}
                          className={timeClass}
                        />
                        <Text as="span" tone="slate">
                          до
                        </Text>
                        <input
                          type="time"
                          aria-label={`${label}: закрытие`}
                          required
                          value={day.closes ?? ""}
                          onChange={(e) => updateDay(i, { closes: e.target.value || null })}
                          className={timeClass}
                        />
                      </span>
                    )}
                  </li>
                );
              })}
            </ul>
          )}

          {canManage && draft.schedule !== null && (
            <div>
              <Button variant="graphite" onClick={() => update("schedule", null)}>
                Убрать график
              </Button>
            </div>
          )}
        </Card>

        <Card variant="paper" className="flex flex-col gap-16">
          <Text variant="body-large">Доставка и оплата</Text>
          <div className="grid gap-16 md:grid-cols-2">
            <TextAreaField
              label="Доставка"
              placeholder="Как, куда, сколько стоит и сколько ждать"
              maxLength={2000}
              value={draft.delivery}
              onChange={(e) => update("delivery", e.target.value)}
              hint={hint("delivery")}
            />
            <TextAreaField
              label="Оплата"
              placeholder="Какие способы оплаты принимаете"
              maxLength={2000}
              value={draft.payment}
              onChange={(e) => update("payment", e.target.value)}
              hint={hint("payment")}
            />
          </div>
        </Card>

        <Card variant="paper" className="flex flex-col gap-16">
          <div className="flex flex-col gap-4">
            <Text variant="body-large">Как агент общается с клиентами</Text>
            <Text variant="small" tone="slate">
              Язык агент определяет сам по сообщению клиента: написали по-казахски — отвечает по-казахски, по-русски — по-русски. Отметьте
              языки, на которых бизнес готов общаться. Если клиент пишет на неотмеченном языке, агент ответит на отмеченном.
            </Text>
          </div>
          <div className="grid gap-16 md:grid-cols-2">
            <SelectField label="Тон" value={draft.tone} onChange={(e) => update("tone", e.target.value as Tone | "")} hint={hint("tone")}>
              <option value="">Не выбран</option>
              {(Object.keys(toneLabel) as Tone[]).map((t) => (
                <option key={t} value={t}>
                  {toneLabel[t]}
                </option>
              ))}
            </SelectField>
            <FieldLabel label="Языки общения" hint={hint("languages")}>
              <span className="flex h-40 items-center gap-16">
                {(Object.keys(languageLabel) as Language[]).map((l) => (
                  <label key={l} className="flex items-center gap-8 text-body text-ink">
                    <input type="checkbox" checked={draft.languages.includes(l)} onChange={(e) => toggleLanguage(l, e.target.checked)} />
                    {languageLabel[l]}
                  </label>
                ))}
              </span>
            </FieldLabel>
          </div>
        </Card>
      </fieldset>

      {canManage && (dirty || errors.length > 0 || saved) && (
        <div
          className="sticky bottom-16 z-10 flex flex-col gap-8 rounded-2xl border border-steel bg-paper p-16 shadow-card-cloud"
          aria-live="polite"
        >
          <div className="flex flex-wrap items-center gap-16">
            <Text as="span" tone={dirty ? "ink" : "slate"}>
              {dirty ? "Есть несохранённые изменения" : "Профиль сохранён"}
            </Text>
            {dirty && (
              <span className="ml-auto flex gap-8">
                <Button variant="graphite" onClick={reset} disabled={pending}>
                  Отменить
                </Button>
                <Button type="submit" variant="aqua" disabled={pending}>
                  {pending ? "Сохраняем" : "Сохранить"}
                </Button>
              </span>
            )}
          </div>
          <FormErrors messages={errors} />
        </div>
      )}
    </form>
  );
}
