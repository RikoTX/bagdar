"use client";

import { Heading, Text } from "@/components/ui";
import { AgentModeSwitch } from "@/components/inbox/agent-mode";
import { autonomyStages } from "@/lib/inbox";

/**
 * ИИ-агент в Настройках: тот же переключатель режима, что во Входящих, и что значит каждый этап (5.2).
 * Меняет только владелец, смена — в журнал.
 */
export function AgentSection() {
  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          ИИ-агент
        </Heading>
        <Text tone="slate">
          Агент отвечает клиентам по профилю бизнеса, товарам, частым вопросам и акциям. Чего нет в данных, он не придумывает и зовёт продавца.
        </Text>
      </div>

      <AgentModeSwitch />

      <dl className="grid gap-16 md:grid-cols-3">
        {autonomyStages.map((s) => (
          <div key={s.stage} className="flex flex-col gap-4 rounded-2xl border border-steel bg-cloud p-16">
            <dt>
              <Text as="span" variant="body-large">
                {s.title}
              </Text>
            </dt>
            <dd>
              <Text as="span" variant="small" tone="slate">
                {s.description}
              </Text>
            </dd>
          </div>
        ))}
      </dl>

      <Text variant="small" tone="slate">
        Выключить агента можно и в одном диалоге — кнопка «Пауза агента» во Входящих.
      </Text>
    </section>
  );
}
