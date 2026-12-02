"use client";

import { useEffect, useState } from "react";
import { Text } from "@/components/ui";
import { FormErrors } from "@/components/business/form-messages";
import { apiGet, apiPut } from "@/lib/api";
import { cn } from "@/lib/cn";
import { agentMode, autonomyStages, inboxErrorText, type AgentMode, type Autonomy } from "@/lib/inbox";
import { useCanManageBusiness } from "@/lib/session";

const modes: { mode: AgentMode; label: string; hint: string }[] = [
  { mode: "off", label: "Выключен", hint: "Агент молчит: не пишет черновики и не отвечает, клиентам отвечают люди" },
  ...autonomyStages.map((s) => ({ mode: s.stage, label: s.title, hint: s.description })),
];

/**
 * Режим агента одним переключателем (5.2): выключен, помощник, полуавтомат, автомат.
 * Видят все, меняет только владелец — смена пишется в журнал на сервере.
 */
export function AgentModeSwitch({ onChange }: { onChange?: (autonomy: Autonomy) => void }) {
  const canManage = useCanManageBusiness();
  const [autonomy, setAutonomy] = useState<Autonomy | null>(null);
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);

  useEffect(() => {
    let active = true;
    apiGet<Autonomy>("/api/v1/business/autonomy")
      .then((data) => {
        if (active) setAutonomy(data);
      })
      .catch((e: unknown) => {
        if (active) setErrors(inboxErrorText(e, "Не удалось загрузить режим агента"));
      });
    return () => {
      active = false;
    };
  }, []);

  if (!autonomy) return <FormErrors messages={errors} />;

  const current = agentMode(autonomy);

  async function choose(mode: AgentMode) {
    if (!autonomy || mode === current) return;
    setPending(true);
    setErrors([]);
    try {
      const body = mode === "off" ? { stage: autonomy.stage, off: true } : { stage: mode, off: false };
      const next = await apiPut<Autonomy>("/api/v1/business/autonomy", body);
      setAutonomy(next);
      onChange?.(next);
    } catch (e) {
      setErrors(inboxErrorText(e, "Не удалось сменить режим агента"));
    } finally {
      setPending(false);
    }
  }

  const hint = !autonomy.agentEnabled
    ? "На сервере не задан ключ модели ИИ, поэтому агент молчит при любом режиме"
    : modes.find((m) => m.mode === current)?.hint;

  return (
    <div className="flex flex-col gap-8">
      <div className="flex flex-wrap items-center gap-12">
        <Text as="span" variant="small" tone="slate">
          ИИ-агент
        </Text>
        <div role="radiogroup" aria-label="Режим ИИ-агента" className="inline-flex flex-wrap gap-4 rounded-xl border border-steel bg-cloud p-4">
          {modes.map((m) => {
            const selected = m.mode === current;
            return (
              <button
                key={m.mode}
                type="button"
                role="radio"
                aria-checked={selected}
                disabled={pending || !canManage}
                onClick={() => void choose(m.mode)}
                title={canManage ? m.hint : "Режим агента меняет владелец"}
                className={cn(
                  "h-32 rounded-lg px-12 text-body-compact transition-colors duration-150 ease-standard disabled:cursor-default",
                  selected ? "bg-paper text-ink shadow-card-white" : "text-slate enabled:hover:text-ink",
                )}
              >
                {m.label}
              </button>
            );
          })}
        </div>
      </div>
      {hint && (
        <Text variant="small" tone="slate">
          {hint}
          {!canManage && " · менять режим может владелец"}
        </Text>
      )}
      <FormErrors messages={errors} />
    </div>
  );
}
