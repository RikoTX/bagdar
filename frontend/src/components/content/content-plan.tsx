"use client";

import { useEffect, useState } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, Card, Heading, SelectField, Text } from "@/components/ui";
import { apiGet, apiPost } from "@/lib/api";
import { cn } from "@/lib/cn";
import {
  addDays,
  contentErrorText,
  formatDay,
  formatLabel,
  formatWeek,
  isoDate,
  mondayOf,
  statusLabel,
  type GeneratePlanResult,
  type Post,
} from "@/lib/content";
import { PostDetails } from "./post-details";
import { PostForm } from "./post-form";

const planSizes = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

/**
 * Контент-план (SCR-09, FR-1101–FR-1104): неделя по дням, карточки публикаций, «Предложить план» от ИИ.
 * Идеи ИИ приходят черновиками, утверждает владелец или маркетолог
 */
export function ContentPlan() {
  const [weekStart, setWeekStart] = useState(() => mondayOf(new Date()));
  const [posts, setPosts] = useState<Post[] | null>(null);
  const [loadErrors, setLoadErrors] = useState<string[]>([]);
  const [selected, setSelected] = useState<string | null>(null);
  const [adding, setAdding] = useState<string | null>(null);
  const [version, setVersion] = useState(0);

  const [planSize, setPlanSize] = useState<number | null>(null);
  const [planPending, setPlanPending] = useState(false);
  const [planErrors, setPlanErrors] = useState<string[]>([]);
  const [planNote, setPlanNote] = useState<string | null>(null);

  const weekEnd = addDays(weekStart, 6);
  const days = Array.from({ length: 7 }, (_, i) => addDays(weekStart, i));
  const today = isoDate(new Date());

  useEffect(() => {
    let active = true;
    apiGet<Post[]>(`/api/v1/posts?from=${weekStart}&to=${weekEnd}`)
      .then((data) => {
        if (!active) return;
        setPosts(data);
        setLoadErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setLoadErrors(contentErrorText(e, "Не удалось загрузить контент-план"));
      });
    return () => {
      active = false;
    };
  }, [weekStart, weekEnd, version]);

  function goTo(start: string) {
    setWeekStart(start);
    setPosts(null);
    setSelected(null);
    setAdding(null);
    setPlanNote(null);
    setPlanErrors([]);
  }

  async function proposePlan() {
    if (planSize === null) return;
    setPlanPending(true);
    setPlanErrors([]);
    setPlanNote(null);
    try {
      const result = await apiPost<GeneratePlanResult>("/api/v1/posts/generate-plan", { weekStart, count: planSize });
      if (result.failure) setPlanNote(result.failure);
      else setPlanNote(`ИИ предложил публикаций: ${result.posts.length}. Проверьте каждую карточку и утвердите`);
      setVersion((v) => v + 1);
    } catch (e) {
      setPlanErrors(contentErrorText(e, "Не удалось получить план от ИИ"));
    } finally {
      setPlanPending(false);
    }
  }

  const current = posts?.find((p) => p.id === selected) ?? null;

  return (
    <div className="flex flex-col gap-24">
      <div className="flex flex-wrap items-center justify-between gap-12">
        <div className="flex flex-col gap-4">
          <Heading level="feature" as="h2">
            Неделя публикаций
          </Heading>
          <Text tone="slate" className="tabular-nums">
            {formatWeek(weekStart)}
          </Text>
        </div>
        <div className="flex flex-wrap gap-8">
          <Button variant="graphite" onClick={() => goTo(addDays(weekStart, -7))}>
            Прошлая неделя
          </Button>
          <Button variant="graphite" disabled={weekStart === mondayOf(new Date())} onClick={() => goTo(mondayOf(new Date()))}>
            Эта неделя
          </Button>
          <Button variant="graphite" onClick={() => goTo(addDays(weekStart, 7))}>
            Следующая неделя
          </Button>
        </div>
      </div>

      <Card variant="cloud" className="flex flex-col gap-12">
        <div className="flex flex-col gap-4">
          <Text variant="body-large">Предложить план</Text>
          <Text variant="small" tone="slate">
            ИИ составит публикации на эту неделю по выводам подтверждённого анализа и прошлым результатам: формат, сегмент, оффер,
            кодовое слово и текст. Ничего не публикуется без вашего утверждения
          </Text>
        </div>
        <div className="flex flex-wrap items-end gap-8">
          <SelectField
            label="Сколько публикаций"
            value={planSize ?? ""}
            disabled={planPending}
            onChange={(e) => setPlanSize(e.target.value ? Number(e.target.value) : null)}
          >
            <option value="">Выберите</option>
            {planSizes.map((n) => (
              <option key={n} value={n}>
                {n}
              </option>
            ))}
          </SelectField>
          <Button variant="aqua" disabled={planPending || planSize === null} onClick={() => void proposePlan()}>
            {planPending ? "ИИ составляет план" : "Предложить план"}
          </Button>
        </div>
        {planSize === null && !planPending && (
          <Text variant="small" tone="slate">
            Выберите, сколько публикаций нужно на неделю
          </Text>
        )}
        {planNote && <Text variant="small">{planNote}</Text>}
        <FormErrors messages={planErrors} />
      </Card>

      {posts === null && loadErrors.length === 0 && <Text tone="slate">Загружаем публикации недели</Text>}
      <FormErrors messages={loadErrors} />

      {posts !== null && (
        <>
          {posts.length === 0 && (
            <Text tone="slate">
              На эту неделю публикаций нет. Попросите план у ИИ или добавьте карточку в нужный день
            </Text>
          )}
          <div className="grid gap-8 md:grid-cols-4 lg:grid-cols-7">
            {days.map((day) => {
              const dayPosts = posts.filter((p) => p.publishOn === day);
              return (
                <div key={day} className={cn("flex min-w-0 flex-col gap-8 rounded-xl border p-8", day === today ? "border-ink" : "border-steel")}>
                  <Text variant="small" tone={day === today ? "ink" : "slate"} className="capitalize">
                    {formatDay(day)}
                  </Text>
                  {dayPosts.map((p) => (
                    <button
                      key={p.id}
                      type="button"
                      onClick={() => {
                        setSelected(p.id === selected ? null : p.id);
                        setAdding(null);
                      }}
                      className={cn(
                        "flex flex-col gap-4 rounded-lg p-8 text-left transition-colors duration-150 ease-standard",
                        p.status === "approved" || p.status === "published" ? "border border-steel bg-paper" : "border border-dashed border-slate bg-cloud",
                        p.id === selected && "border-ink",
                      )}
                    >
                      <span className="text-small text-slate">
                        {formatLabel[p.format]} · {statusLabel[p.status]}
                      </span>
                      <span className="line-clamp-3 text-body-compact text-ink">{p.topic}</span>
                      <span className="font-mono text-annotation text-charcoal">{p.codeWord}</span>
                    </button>
                  ))}
                  <button
                    type="button"
                    className="rounded-lg px-8 py-4 text-left text-small text-slate transition-colors duration-150 ease-standard hover:bg-cloud hover:text-ink"
                    onClick={() => {
                      setAdding(day);
                      setSelected(null);
                    }}
                  >
                    Добавить
                  </button>
                </div>
              );
            })}
          </div>
        </>
      )}

      {adding && (
        <Card variant="paper" className="flex flex-col gap-16">
          <Text variant="body-large">Новая публикация</Text>
          <PostForm
            post={null}
            defaultDate={adding}
            submitLabel="Добавить карточку"
            onSubmit={(body) => apiPost<Post>("/api/v1/posts", body)}
            onDone={() => {
              setAdding(null);
              setVersion((v) => v + 1);
            }}
            onCancel={() => setAdding(null)}
          />
        </Card>
      )}

      {current && (
        <PostDetails
          key={current.id}
          post={current}
          onChange={(updated) => {
            if (updated.publishOn < weekStart || updated.publishOn > weekEnd) {
              setSelected(null);
              setVersion((v) => v + 1);
            } else {
              setPosts((list) => list?.map((p) => (p.id === updated.id ? updated : p)) ?? null);
            }
          }}
          onRemoved={() => {
            setSelected(null);
            setVersion((v) => v + 1);
          }}
          onClose={() => setSelected(null)}
        />
      )}
    </div>
  );
}
