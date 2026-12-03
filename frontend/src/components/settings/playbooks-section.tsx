"use client";

import { useEffect, useState } from "react";
import { Button, Card, Heading, Text, TextAreaField, InputField } from "@/components/ui";
import { FormErrors } from "@/components/business/form-messages";
import { apiGet, apiPost } from "@/lib/api";
import { cn } from "@/lib/cn";
import { useSession } from "@/lib/session";
import {
  itemsToLines,
  linesToItems,
  playbookStatusLabel,
  playbookTypeLabel,
  settingsErrorText,
  type Playbook,
  type PlaybookList,
  type PlaybookType,
} from "@/lib/settings";

const types: PlaybookType[] = ["sales", "crisis"];

const typeHint: Record<PlaybookType, string> = {
  sales: "Продавец видит её пункты рядом с подсказками в диалоге",
  crisis: "Шаг N кризисного центра ссылается на пункт N этой инструкции",
};

/**
 * Инструкции продаж и кризиса с версиями (API-PLAYBOOKS). Правка — новая версия; действует только утверждённая владельцем.
 * Старую версию можно вернуть. Всё пишется в журнал.
 */
export function PlaybooksSection() {
  const { session } = useSession();
  const isOwner = session.kind === "user" && session.me.role === "owner";
  const [type, setType] = useState<PlaybookType>("sales");
  const [data, setData] = useState<PlaybookList | null>(null);
  const [version, setVersion] = useState(0);
  const [errors, setErrors] = useState<string[]>([]);
  const [editing, setEditing] = useState(false);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let active = true;
    apiGet<PlaybookList>(`/api/v1/playbooks?type=${type}`)
      .then((list) => {
        if (!active) return;
        setData(list);
        setErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setErrors(settingsErrorText(e, "Не удалось загрузить инструкции"));
      });
    return () => {
      active = false;
    };
  }, [type, version]);

  const current = data?.type === type ? data : null;
  const activeVersion = current?.versions.find((v) => v.status === "active") ?? null;
  const base = activeVersion ?? current?.versions[0] ?? null;

  async function activate(p: Playbook) {
    setBusy(true);
    try {
      await apiPost(`/api/v1/playbooks/${p.id}/activate`);
      setErrors([]);
      setVersion((v) => v + 1);
    } catch (e) {
      setErrors(settingsErrorText(e, "Не удалось утвердить версию"));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Инструкции
        </Heading>
        <Text tone="slate">
          Правила, по которым работают агент и команда. Правка создаёт новую версию, действует только утверждённая владельцем. Старую версию
          можно вернуть.
        </Text>
      </div>

      <div className="flex flex-wrap gap-4" role="tablist" aria-label="Вид инструкции">
        {types.map((t) => (
          <button
            key={t}
            type="button"
            role="tab"
            aria-selected={t === type}
            onClick={() => {
              setType(t);
              setEditing(false);
            }}
            className={cn(
              "rounded-lg border px-12 py-6 text-body-compact transition-colors duration-150 ease-standard",
              t === type ? "border-ink bg-ink text-paper" : "border-steel text-charcoal hover:bg-cloud",
            )}
          >
            {playbookTypeLabel[t]}
          </button>
        ))}
      </div>

      <FormErrors messages={errors} />

      {!current ? (
        <Text tone="slate">Загрузка…</Text>
      ) : editing ? (
        <PlaybookEditor
          type={type}
          initial={base?.items ?? current.template}
          fromTemplate={!base}
          isOwner={isOwner}
          onCancel={() => setEditing(false)}
          onSaved={() => {
            setEditing(false);
            setVersion((v) => v + 1);
          }}
        />
      ) : (
        <>
          <Card variant="paper" className="flex flex-col gap-12">
            <div className="flex flex-wrap items-baseline justify-between gap-8">
              <Text variant="body-compact">
                {activeVersion ? `Действует версия ${activeVersion.version}` : "Действующей версии нет"}
              </Text>
              <Button variant="graphite" onClick={() => setEditing(true)}>
                {base ? "Предложить новую версию" : "Создать по заготовке"}
              </Button>
            </div>
            <Text variant="small" tone="slate">
              {typeHint[type]}
            </Text>
            {activeVersion ? (
              <Items items={activeVersion.items} />
            ) : (
              <Text variant="small" tone="slate">
                {current.versions.length > 0
                  ? "Есть предложенные версии — утвердите одну ниже."
                  : "Начните с заготовки: поправьте пункты под свой бизнес и утвердите."}
              </Text>
            )}
          </Card>

          {current.versions.length > 0 && (
            <div className="flex flex-col gap-8">
              <Text variant="small" tone="slate">
                Версии
              </Text>
              <ul className="flex flex-col overflow-hidden rounded-2xl border border-steel">
                {current.versions.map((v) => (
                  <VersionRow key={v.id} playbook={v} isOwner={isOwner} busy={busy} onActivate={() => void activate(v)} />
                ))}
              </ul>
            </div>
          )}
        </>
      )}
    </section>
  );
}

function VersionRow({ playbook: v, isOwner, busy, onActivate }: { playbook: Playbook; isOwner: boolean; busy: boolean; onActivate: () => void }) {
  return (
    <li className="border-t border-steel first:border-t-0">
      <details className="group">
        <summary className="flex cursor-pointer list-none flex-wrap items-center justify-between gap-8 px-16 py-12 hover:bg-cloud">
          <span className="flex flex-col gap-2">
            <span className="text-body-compact text-ink">
              Версия {v.version} · {playbookStatusLabel[v.status]}
            </span>
            <span className="text-small text-slate">
              {v.note ?? "Без описания"} · пунктов: {v.items.length}
              {v.proposedByName && ` · предложил(а) ${v.proposedByName}`}
              {v.activatedByName && v.activatedAt && ` · утвердил(а) ${v.activatedByName} ${new Date(v.activatedAt).toLocaleDateString("ru-RU")}`}
            </span>
          </span>
          {isOwner && v.status !== "active" && (
            <Button
              variant="aqua"
              disabled={busy}
              onClick={(e) => {
                e.preventDefault();
                onActivate();
              }}
            >
              {v.status === "archived" ? "Вернуть эту версию" : "Утвердить"}
            </Button>
          )}
        </summary>
        <div className="px-16 pb-12">
          <Items items={v.items} />
        </div>
      </details>
    </li>
  );
}

function Items({ items }: { items: string[] }) {
  return (
    <ol className="flex flex-col gap-4">
      {items.map((item, i) => (
        <li key={i} className="flex gap-8 text-body-compact text-charcoal">
          <span className="shrink-0 font-mono text-slate tabular-nums">{i + 1}.</span>
          {item}
        </li>
      ))}
    </ol>
  );
}

type EditorProps = {
  type: PlaybookType;
  initial: string[];
  fromTemplate: boolean;
  isOwner: boolean;
  onCancel: () => void;
  onSaved: () => void;
};

function PlaybookEditor({ type, initial, fromTemplate, isOwner, onCancel, onSaved }: EditorProps) {
  const [text, setText] = useState(itemsToLines(initial));
  const [note, setNote] = useState(fromTemplate ? "Первая версия по заготовке" : "");
  const [busy, setBusy] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);
  const items = linesToItems(text);

  async function save() {
    setBusy(true);
    try {
      await apiPost("/api/v1/playbooks", { type, items, note: note.trim() || null });
      onSaved();
    } catch (e) {
      setErrors(settingsErrorText(e, "Не удалось сохранить версию"));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Card variant="paper" className="flex flex-col gap-16">
      <TextAreaField
        label={`Пункты инструкции «${playbookTypeLabel[type]}»`}
        hint={`Каждая строка — отдельный пункт, номера проставятся сами. Пунктов: ${items.length}`}
        rows={Math.min(18, Math.max(8, items.length + 2))}
        value={text}
        onChange={(e) => setText(e.target.value)}
      />
      <InputField label="Что изменилось" value={note} maxLength={1000} onChange={(e) => setNote(e.target.value)} />
      <FormErrors messages={errors} />
      <Text variant="small" tone="slate">
        {isOwner
          ? "Сохранится как предложенная версия. Чтобы она начала действовать, нажмите «Утвердить» в списке версий."
          : "Сохранится как предложение. Утвердить его может только владелец."}
      </Text>
      <div className="flex flex-wrap gap-8">
        <Button variant="aqua" disabled={busy || items.length === 0} onClick={() => void save()}>
          Сохранить версию
        </Button>
        <Button variant="graphite" disabled={busy} onClick={onCancel}>
          Отмена
        </Button>
      </div>
    </Card>
  );
}
