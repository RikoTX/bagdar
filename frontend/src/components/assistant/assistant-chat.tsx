"use client";

import { useEffect, useRef, useState, type FormEvent, type KeyboardEvent } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, ButtonLink, Card, FieldLabel, Text, fieldClass } from "@/components/ui";
import { getModule, type ModuleSlug } from "@/config/modules";
import { ApiError, apiPost } from "@/lib/api";
import { cn } from "@/lib/cn";

type AssistantTool = "market" | "unitEconomics" | "competitors" | "partners" | "sales" | "segments";

type AssistantResponse = { answer: string | null; tool: AssistantTool | null; declined: boolean; failure: string | null };

type Turn = { id: number; role: "user" | "assistant"; text: string; tool?: AssistantTool | null; declined?: boolean };

/** Куда ведёт кнопка инструмента из ответа: экран, где инструмент запускается */
const toolTarget: Record<AssistantTool, { slug: ModuleSlug; label: string }> = {
  market: { slug: "tools-market", label: "Размер рынка" },
  unitEconomics: { slug: "tools-unit-economics", label: "Рентабельность и оффер" },
  competitors: { slug: "competitors", label: "Сравнение с конкурентами" },
  partners: { slug: "competitors", label: "Партнёры для коллабораций" },
  sales: { slug: "tools-sales", label: "Анализ продаж" },
  segments: { slug: "tools-segments", label: "Аудитория и сегменты" },
};

const maxHistory = 10;
const maxLength = 2000;

function errorText(e: unknown): string[] {
  if (e instanceof ApiError) {
    if (e.code === "validation_failed") return Object.values(e.errors).flat();
    if (e.code === "forbidden_role") return ["Помощник доступен владельцу и маркетологу"];
  }
  return ["Не удалось отправить вопрос. Проверьте, что сервер запущен"];
}

/**
 * Помощник (SCR-13, FR-1401, FR-1402): вопросы команды агенту. Отвечает по данным бизнеса и готовым метрикам,
 * предлагает инструмент кнопкой, посторонние вопросы отклоняет. Диалог живёт на экране, сервер его не хранит
 */
export function AssistantChat() {
  const [turns, setTurns] = useState<Turn[]>([]);
  const [draft, setDraft] = useState("");
  const [pending, setPending] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);
  const [errors, setErrors] = useState<string[]>([]);
  const nextId = useRef(1);
  const endRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    endRef.current?.scrollIntoView({ block: "nearest" });
  }, [turns, pending]);

  async function send(e?: FormEvent) {
    e?.preventDefault();
    const message = draft.trim();
    if (!message || pending) return;

    const history = turns.slice(-maxHistory).map((t) => ({ role: t.role, text: t.text }));
    const question: Turn = { id: nextId.current++, role: "user", text: message };
    setTurns((prev) => [...prev, question]);
    setDraft("");
    setPending(true);
    setFailure(null);
    setErrors([]);
    try {
      const res = await apiPost<AssistantResponse>("/api/v1/assistant/messages", { message, history });
      if (res.answer === null) {
        // Ответа нет: вопрос остаётся на экране, причину показываем отдельно, а не как реплику агента
        setFailure(res.failure ?? "Помощник не ответил");
      } else {
        const answer: Turn = { id: nextId.current++, role: "assistant", text: res.answer, tool: res.tool, declined: res.declined };
        setTurns((prev) => [...prev, answer]);
      }
    } catch (err) {
      setErrors(errorText(err));
    } finally {
      setPending(false);
    }
  }

  function onKeyDown(e: KeyboardEvent<HTMLTextAreaElement>) {
    if (e.key === "Enter" && !e.shiftKey) {
      e.preventDefault();
      void send();
    }
  }

  return (
    <section className="flex max-w-3xl flex-col gap-16">
      <Card variant="cloud" className="flex min-h-120 flex-col gap-16">
        {turns.length === 0 && !pending && (
          <div className="flex flex-col gap-4">
            <Text>Спросите про маркетинг и продажи вашего бизнеса</Text>
            <Text variant="small" tone="slate">
              Помощник отвечает по профилю, каталогу и цифрам последних анализов, объясняет их и предлагает, какой инструмент
              запустить. Сам он ничего не считает и не отправляет клиентам
            </Text>
          </div>
        )}

        {turns.map((t) => (
          <TurnBubble key={t.id} turn={t} />
        ))}

        {pending && (
          <Text variant="small" tone="slate" aria-live="polite">
            Помощник отвечает
          </Text>
        )}
        {failure && (
          <div role="alert" className="rounded-xl border border-steel bg-paper px-12 py-8">
            <Text variant="small" tone="slate">
              {failure}
            </Text>
          </div>
        )}
        <div ref={endRef} />
      </Card>

      <form onSubmit={(e) => void send(e)} className="flex flex-col gap-8">
        <FieldLabel label="Ваш вопрос" hint="Enter — отправить, Shift+Enter — новая строка. Диалог не сохраняется после перезагрузки страницы">
          <textarea
            rows={3}
            maxLength={maxLength}
            className={cn(fieldClass, "py-8")}
            value={draft}
            onChange={(e) => setDraft(e.target.value)}
            onKeyDown={onKeyDown}
          />
        </FieldLabel>
        <div className="flex flex-wrap gap-8">
          <Button variant="aqua" type="submit" disabled={pending || draft.trim() === ""}>
            {pending ? "Ждём ответ" : "Спросить"}
          </Button>
          {turns.length > 0 && (
            <Button
              variant="graphite"
              type="button"
              disabled={pending}
              onClick={() => {
                setTurns([]);
                setFailure(null);
                setErrors([]);
              }}
            >
              Новый диалог
            </Button>
          )}
        </div>
        <FormErrors messages={errors} />
      </form>
    </section>
  );
}

function TurnBubble({ turn }: { turn: Turn }) {
  if (turn.role === "user") {
    return (
      <div className="flex justify-end">
        <div className="max-w-lg rounded-2xl bg-graphite px-12 py-8 text-body whitespace-pre-line text-paper">{turn.text}</div>
      </div>
    );
  }

  const target = turn.tool ? toolTarget[turn.tool] : null;
  return (
    <div className="flex flex-col items-start gap-8">
      <div className="max-w-lg rounded-2xl border border-steel bg-paper px-12 py-8 text-body whitespace-pre-line text-ink">
        <span className="mb-4 block font-mono text-annotation text-slate">
          {turn.declined ? "ИИ-помощник · вне темы" : "ИИ-помощник · проверьте цифры в анализе"}
        </span>
        {turn.text}
      </div>
      {target && (
        <ButtonLink variant="graphite" href={getModule(target.slug).href}>
          Запустить: {target.label}
        </ButtonLink>
      )}
    </div>
  );
}
