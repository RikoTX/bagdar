"use client";

import { useEffect, useState, type FormEvent } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, Card, Heading, InputField, Text, TextAreaField } from "@/components/ui";
import { apiDelete, apiGet, apiPost, apiPut } from "@/lib/api";
import { analysisErrorText } from "@/lib/analysis";
import { cn } from "@/lib/cn";
import { decisionLabel, partnerCriteria, proposalStatusLabel, type Partner, type ProposalStatus } from "@/lib/market";

type PartnerForm = { name: string; account: string; niche: string; city: string; notes: string; competitor: boolean };

const emptyForm: PartnerForm = { name: "", account: "", niche: "", city: "", notes: "", competitor: false };

function body(p: Partner, patch: Partial<Partner> = {}) {
  const next = { ...p, ...patch };
  return {
    name: next.name,
    account: next.account,
    niche: next.niche,
    city: next.city,
    sharedAudience: next.sharedAudience,
    notCompetitor: next.notCompetitor,
    sameCity: next.sameCity,
    engagement: next.engagement,
    reputation: next.reputation,
    notes: next.notes,
  };
}

/**
 * Партнёры для коллабораций (FR-801–FR-804): пять критериев по 0–2 балла, итог и решение считает сервер по правилу 8.3,
 * прямой конкурент исключается. Общую аудиторию ставит специалист, ИИ только предлагает и пишет черновик предложения.
 */
export function PartnersSection() {
  const [partners, setPartners] = useState<Partner[] | null>(null);
  const [errors, setErrors] = useState<string[]>([]);
  const [adding, setAdding] = useState(false);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    let active = true;
    apiGet<Partner[]>("/api/v1/partners")
      .then((data) => {
        if (!active) return;
        setPartners(data);
        setErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setErrors(analysisErrorText(e, "Не удалось загрузить партнёров"));
      });
    return () => {
      active = false;
    };
  }, [version]);

  const replace = (updated: Partner) => setPartners((list) => list?.map((p) => (p.id === updated.id ? updated : p)) ?? null);

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Партнёры для коллабораций
        </Heading>
        <Text tone="slate">
          Пять критериев по 0–2 балла. От 8 — предложить, 5–7 — проверить, меньше 5 — пропустить. Прямой конкурент исключается при любой сумме.
        </Text>
      </div>

      {partners === null && errors.length === 0 && <Text tone="slate">Загружаем партнёров</Text>}
      {partners?.length === 0 && !adding && (
        <Card variant="cloud">
          <Text tone="slate">Кандидатов пока нет. Добавьте бизнес, с которым у вас может быть общая аудитория: салон, кафе, магазин рядом.</Text>
        </Card>
      )}

      {partners?.map((p) => (
        <PartnerCard key={p.id} partner={p} onChange={replace} onRemoved={() => setVersion((v) => v + 1)} />
      ))}

      {adding ? (
        <Card variant="cloud">
          <PartnerDetailsForm
            initial={emptyForm}
            submitLabel="Добавить"
            onSubmit={(f) =>
              apiPost("/api/v1/partners", {
                name: f.name,
                account: f.account || null,
                niche: f.niche || null,
                city: f.city || null,
                notes: f.notes || null,
                sharedAudience: null,
                notCompetitor: f.competitor ? 0 : 2,
                sameCity: 0,
                engagement: 0,
                reputation: 0,
              })
            }
            onDone={() => {
              setAdding(false);
              setVersion((v) => v + 1);
            }}
            onCancel={() => setAdding(false)}
          />
        </Card>
      ) : (
        partners !== null && (
          <div>
            <Button variant="graphite" onClick={() => setAdding(true)}>
              Добавить кандидата
            </Button>
          </div>
        )
      )}
      <FormErrors messages={errors} />
    </section>
  );
}

function PartnerCard({ partner, onChange, onRemoved }: { partner: Partner; onChange: (p: Partner) => void; onRemoved: () => void }) {
  const [errors, setErrors] = useState<string[]>([]);
  const [pending, setPending] = useState(false);
  const [aiNote, setAiNote] = useState<string | null>(null);
  const [editing, setEditing] = useState(false);
  const [text, setText] = useState(partner.proposalText ?? "");

  async function save(patch: Partial<Partner>) {
    setErrors([]);
    try {
      onChange(await apiPut<Partner>(`/api/v1/partners/${partner.id}`, body(partner, patch)));
    } catch (e) {
      setErrors(analysisErrorText(e, "Не удалось сохранить оценку"));
    }
  }

  async function draftWithAi() {
    setPending(true);
    setErrors([]);
    setAiNote(null);
    try {
      const result = await apiPost<{ partner: Partner; failure: string | null }>(`/api/v1/partners/${partner.id}/ai-draft`);
      onChange(result.partner);
      setAiNote(result.failure);
    } catch (e) {
      setErrors(analysisErrorText(e, "Не удалось получить черновик"));
    } finally {
      setPending(false);
    }
  }

  async function saveProposal(status: ProposalStatus) {
    setPending(true);
    setErrors([]);
    try {
      onChange(await apiPut<Partner>(`/api/v1/partners/${partner.id}/proposal`, { text: text.trim() || null, status }));
    } catch (e) {
      setErrors(analysisErrorText(e, "Не удалось сохранить предложение"));
    } finally {
      setPending(false);
    }
  }

  async function remove() {
    if (!window.confirm(`Удалить кандидата «${partner.name}»?`)) return;
    try {
      await apiDelete(`/api/v1/partners/${partner.id}`);
      onRemoved();
    } catch (e) {
      setErrors(analysisErrorText(e, "Не удалось удалить"));
    }
  }

  const excluded = partner.decision === "exclude";
  const meta = [partner.niche, partner.city, partner.account].filter(Boolean).join(" · ");

  return (
    <Card variant="paper" className="flex flex-col gap-16 border border-steel">
      {editing ? (
        <PartnerDetailsForm
          initial={{
            name: partner.name,
            account: partner.account ?? "",
            niche: partner.niche ?? "",
            city: partner.city ?? "",
            notes: partner.notes ?? "",
            competitor: partner.notCompetitor === 0,
          }}
          submitLabel="Сохранить"
          onSubmit={(f) =>
            apiPut<Partner>(`/api/v1/partners/${partner.id}`, {
              ...body(partner),
              name: f.name,
              account: f.account || null,
              niche: f.niche || null,
              city: f.city || null,
              notes: f.notes || null,
            }).then(onChange)
          }
          onDone={() => setEditing(false)}
          onCancel={() => setEditing(false)}
        />
      ) : (
        <div className="flex flex-wrap items-start justify-between gap-16">
          <div className="flex min-w-0 flex-col gap-4">
            <Text variant="body-large">{partner.name}</Text>
            {meta && (
              <Text variant="small" tone="slate">
                {meta}
              </Text>
            )}
            {partner.notes && <Text tone="charcoal">{partner.notes}</Text>}
          </div>
          <div className="flex flex-col items-end gap-4">
            <Text as="span" variant="body-large" className="tabular-nums">
              {partner.total === null ? "—" : `${partner.total} из 10`}
            </Text>
            <span className="flex items-center gap-8 text-small text-charcoal">
              {partner.decision === "propose" && <span className="size-8 rounded-md bg-aqua-relay" aria-hidden />}
              {partner.decision ? decisionLabel[partner.decision] : "Оцените общую аудиторию"}
            </span>
          </div>
        </div>
      )}

      <div className="grid gap-12 md:grid-cols-5">
        {partnerCriteria.map((c) => (
          <ScoreControl
            key={c.key}
            label={c.label}
            hint={c.hint}
            value={partner[c.key]}
            allowEmpty={c.key === "sharedAudience"}
            onChange={(v) => void save({ [c.key]: v })}
          />
        ))}
      </div>

      {partner.sharedAudienceSuggested !== null && (
        <Text variant="small" tone="slate">
          ИИ предлагает оценку общей аудитории {partner.sharedAudienceSuggested}: {partner.sharedAudienceReason}
          {partner.sharedAudience === null && " · поставьте свою оценку выше"}
        </Text>
      )}

      {!excluded && (
        <div className="flex flex-col gap-12">
          <div className="flex flex-wrap items-center gap-12">
            <Text variant="small" tone="slate">
              Предложение о коллаборации · {proposalStatusLabel[partner.proposalStatus]}
            </Text>
          </div>

          {partner.proposalDraft && (
            <div className="flex flex-col gap-8 rounded-2xl border border-dashed border-slate p-16">
              <Text as="span" variant="small" tone="slate">
                Черновик ИИ, отправляет человек
              </Text>
              <Text tone="ink" className="whitespace-pre-line">
                {partner.proposalDraft}
              </Text>
              <div>
                <Button variant="graphite" onClick={() => setText(partner.proposalDraft ?? "")}>
                  Взять в свой текст
                </Button>
              </div>
            </div>
          )}

          <TextAreaField
            label="Ваш текст предложения"
            rows={4}
            maxLength={2000}
            value={text}
            onChange={(e) => setText(e.target.value)}
            hint="Отправьте его сами в Instagram или WhatsApp партнёра, потом отметьте здесь"
          />

          <div className="flex flex-wrap gap-8">
            <Button variant="graphite" disabled={pending} onClick={() => void draftWithAi()}>
              {pending ? "ИИ пишет" : partner.proposalDraft ? "Новый черновик от ИИ" : "Предложить оценку и черновик"}
            </Button>
            <Button variant="graphite" disabled={pending} onClick={() => void saveProposal(partner.proposalStatus === "none" ? "drafted" : partner.proposalStatus)}>
              Сохранить текст
            </Button>
            <Button
              variant="aqua"
              disabled={pending || text.trim().length === 0}
              title={text.trim().length === 0 ? "Сначала напишите текст" : undefined}
              onClick={() => void saveProposal("sent")}
            >
              Отметить отправленным
            </Button>
            {(partner.proposalStatus === "sent" || partner.proposalStatus === "accepted" || partner.proposalStatus === "declined") && (
              <>
                <Button variant="graphite" disabled={pending} onClick={() => void saveProposal("accepted")}>
                  Приняли
                </Button>
                <Button variant="graphite" disabled={pending} onClick={() => void saveProposal("declined")}>
                  Отказались
                </Button>
              </>
            )}
          </div>
          {aiNote && <Text tone="slate">{aiNote}</Text>}
        </div>
      )}

      <div className="flex gap-12 text-small">
        {!editing && (
          <button type="button" className="text-slate transition-colors duration-150 ease-standard hover:text-ink" onClick={() => setEditing(true)}>
            Изменить данные
          </button>
        )}
        <button type="button" className="text-slate transition-colors duration-150 ease-standard hover:text-ink" onClick={() => void remove()}>
          Удалить
        </button>
      </div>
      <FormErrors messages={errors} />
    </Card>
  );
}

function ScoreControl({
  label,
  hint,
  value,
  allowEmpty,
  onChange,
}: {
  label: string;
  hint: string;
  value: number | null;
  allowEmpty: boolean;
  onChange: (v: number | null) => void;
}) {
  const options: (number | null)[] = allowEmpty ? [null, 0, 1, 2] : [0, 1, 2];
  return (
    <div className="flex flex-col gap-4">
      <Text as="span" variant="small" tone="slate">
        {label}
      </Text>
      <div role="radiogroup" aria-label={label} className="inline-flex w-fit gap-4 rounded-xl border border-steel bg-cloud p-4">
        {options.map((o) => {
          const selected = o === value;
          return (
            <button
              key={o ?? "none"}
              type="button"
              role="radio"
              aria-checked={selected}
              onClick={() => !selected && onChange(o)}
              className={cn(
                "h-32 min-w-32 rounded-lg px-8 text-body-compact tabular-nums transition-colors duration-150 ease-standard",
                selected ? "bg-paper text-ink shadow-card-white" : "text-slate hover:text-ink",
              )}
            >
              {o ?? "—"}
            </button>
          );
        })}
      </div>
      {hint && (
        <Text as="span" variant="small" tone="slate">
          {hint}
        </Text>
      )}
    </div>
  );
}

function PartnerDetailsForm({
  initial,
  submitLabel,
  onSubmit,
  onDone,
  onCancel,
}: {
  initial: PartnerForm;
  submitLabel: string;
  onSubmit: (f: PartnerForm) => Promise<unknown>;
  onDone: () => void;
  onCancel: () => void;
}) {
  const [form, setForm] = useState(initial);
  const isNew = submitLabel === "Добавить";
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setPending(true);
    setErrors([]);
    try {
      await onSubmit({
        name: form.name.trim(),
        account: form.account.trim(),
        niche: form.niche.trim(),
        city: form.city.trim(),
        notes: form.notes.trim(),
        competitor: form.competitor,
      });
      onDone();
    } catch (e) {
      setErrors(analysisErrorText(e, "Не удалось сохранить"));
    } finally {
      setPending(false);
    }
  }

  return (
    <form onSubmit={submit} className="flex flex-col gap-16">
      <div className="grid gap-16 md:grid-cols-2">
        <InputField label="Название" required maxLength={200} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
        <InputField label="Чем занимается" maxLength={200} value={form.niche} onChange={(e) => setForm({ ...form, niche: e.target.value })} />
        <InputField label="Город" maxLength={100} value={form.city} onChange={(e) => setForm({ ...form, city: e.target.value })} />
        <InputField label="Аккаунт или ссылка" maxLength={300} value={form.account} onChange={(e) => setForm({ ...form, account: e.target.value })} />
      </div>
      {isNew && (
        <label className="flex items-center gap-8 text-body text-ink">
          <input
            type="checkbox"
            className="size-16 accent-ink"
            checked={form.competitor}
            onChange={(e) => setForm({ ...form, competitor: e.target.checked })}
          />
          Продаёт то же, что и мы, — прямой конкурент
        </label>
      )}
      <TextAreaField
        label="Заметки"
        rows={2}
        maxLength={1000}
        hint="ИИ учитывает их в черновике предложения"
        value={form.notes}
        onChange={(e) => setForm({ ...form, notes: e.target.value })}
      />
      <div className="flex flex-wrap gap-8">
        <Button type="submit" variant="aqua" disabled={pending}>
          {pending ? "Сохраняем" : submitLabel}
        </Button>
        <Button variant="graphite" onClick={onCancel} disabled={pending}>
          Отмена
        </Button>
      </div>
      <FormErrors messages={errors} />
    </form>
  );
}
