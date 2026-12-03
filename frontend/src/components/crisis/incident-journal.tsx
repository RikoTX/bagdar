"use client";

import { Card, Text } from "@/components/ui";
import { cn } from "@/lib/cn";
import { dateTime, levelDot, statusLabel, timeLeft, type IncidentListItem } from "@/lib/crisis";

type IncidentJournalProps = {
  incidents: IncidentListItem[] | null;
  /** Список не загрузился — ошибка показана над журналом */
  failed: boolean;
  selected: string | null;
  now: number;
  onSelect: (id: string) => void;
};

/** Журнал репутации (FR-1309): дата, что случилось, уровень, ответственный, статус и ближайший срок. */
export function IncidentJournal({ incidents, failed, selected, now, onSelect }: IncidentJournalProps) {
  return (
    <Card variant="paper" padding="none" className="flex flex-col">
      <div className="flex items-baseline justify-between gap-8 px-16 pt-16 pb-8">
        <Text variant="body-compact">Журнал репутации</Text>
        {incidents && (
          <Text as="span" variant="technical" tone="slate" className="tabular-nums">
            {incidents.length}
          </Text>
        )}
      </div>

      {incidents === null && (
        <Text tone="slate" className="px-16 pb-16">
          {failed ? "Журнал недоступен" : "Загружаем инциденты"}
        </Text>
      )}
      {incidents?.length === 0 && (
        <Text tone="slate" className="px-16 pb-16">
          Инцидентов нет. Если клиент пожалуется в диалоге, агент предложит инцидент сам
        </Text>
      )}

      <ul className="flex flex-col pb-8">
        {incidents?.map((i) => {
          const level = i.level ?? i.suggestedLevel;
          const due = i.nextDueAt ? timeLeft(i.nextDueAt, now) : null;
          return (
            <li key={i.id}>
              <button
                type="button"
                onClick={() => onSelect(i.id)}
                aria-current={i.id === selected}
                className={cn(
                  "flex w-full flex-col gap-4 px-16 py-8 text-left transition-colors duration-150 ease-standard hover:bg-cloud",
                  i.id === selected && "bg-cloud",
                )}
              >
                <span className="flex items-center gap-8">
                  <span
                    className={cn("size-8 shrink-0 rounded-md", level ? levelDot[level] : "border border-steel")}
                    aria-hidden
                  />
                  <span className="truncate text-body-compact text-ink">{i.title}</span>
                </span>
                <span className="flex flex-wrap gap-x-8 pl-16 text-small text-slate">
                  <span>{statusLabel[i.status]}</span>
                  <span className="tabular-nums">{dateTime(i.createdAt)}</span>
                  {i.level === null && i.suggestedLevel && <span>уровень не утверждён</span>}
                  {i.responsibleName && <span>{i.responsibleName}</span>}
                  {i.dataBreach && <span className="text-danger">утечка данных</span>}
                </span>
                {due && (
                  <span className={cn("pl-16 text-small tabular-nums", due.overdue ? "text-danger" : "text-charcoal")}>
                    Шаг {i.nextDueStep}: {due.text}
                  </span>
                )}
              </button>
            </li>
          );
        })}
      </ul>
    </Card>
  );
}
