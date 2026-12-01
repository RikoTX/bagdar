import type { ReactNode } from "react";
import { Card, Heading, Text } from "@/components/ui";
import type { ModuleDef } from "@/config/modules";

const stageLabel: Record<ModuleDef["stage"], string> = {
  Х: "хакатон",
  "1": "этап 1 · Помощник",
  "2": "этап 2 · Полуавтомат",
};

type ModulePageProps = {
  module: ModuleDef;
  /** Содержимое модуля. Пока не подключён API — показывается честное пустое состояние. */
  children?: ReactNode;
};

/** Каркас страницы модуля: заголовок, описание, требования ТЗ и содержимое. */
export function ModulePage({ module, children }: ModulePageProps) {
  return (
    <div className="flex flex-col gap-32">
      <header className="flex flex-col gap-8">
        <Heading level="feature" as="h1">
          {module.title}
        </Heading>
        <Text tone="slate">{module.description}</Text>
        <p className="flex flex-wrap gap-x-16 gap-y-4 font-mono text-technical-label text-slate">
          <span>Кто видит: {module.audience}</span>
          <span>Этап: {stageLabel[module.stage]}</span>
        </p>
      </header>

      {children ?? <ModuleNotConnected module={module} />}
    </div>
  );
}

/** Пустое состояние модуля, у которого ещё нет реализованного API. Без выдуманных данных. */
export function ModuleNotConnected({ module }: { module: ModuleDef }) {
  return (
    <div className="grid gap-16 lg:grid-cols-3">
      <Card variant="cloud" className="flex flex-col gap-16 lg:col-span-2">
        <div className="flex flex-col gap-4">
          <Text variant="body-large">Модуль ещё не подключён к API</Text>
          <Text tone="slate">
            Данные появятся здесь, когда будут реализованы эндпоинты модуля. Сейчас API отвечает 501 not_implemented.
          </Text>
        </div>
        <div className="flex flex-col gap-8">
          <Text variant="small" tone="slate">
            Что будет на экране по ТЗ
          </Text>
          <ul className="flex flex-col gap-8">
            {module.scope.map((item) => (
              <li key={item} className="flex gap-8 text-body text-charcoal">
                <span className="mt-8 size-4 shrink-0 rounded-md bg-slate" aria-hidden />
                {item}
              </li>
            ))}
          </ul>
        </div>
      </Card>

      <Card variant="paper" className="flex flex-col gap-8">
        <Text variant="small" tone="slate">
          Требования ТЗ
        </Text>
        <ul className="flex flex-wrap gap-8">
          {module.requirements.map((id) => (
            <li key={id} className="rounded-md border border-steel px-8 py-2 font-mono text-technical-label text-charcoal">
              {id}
            </li>
          ))}
        </ul>
        <Text variant="small" tone="slate" className="mt-8">
          Статус каждого требования — в docs/TZ-STATUS.md
        </Text>
      </Card>
    </div>
  );
}
