"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useEffect, useState } from "react";
import { AnalysisById } from "@/components/analysis/analysis-by-id";
import { FormErrors } from "@/components/business/form-messages";
import { Card, Heading, Text } from "@/components/ui";
import { apiGet } from "@/lib/api";
import { can } from "@/lib/auth";
import { useSession } from "@/lib/session";
import { statusLabel, toolLabel } from "@/lib/analysis";
import { reviewErrorText, type ReviewQueue as Queue } from "@/lib/review";
import { ActionCard } from "./action-card";

/**
 * Очередь проверки (раздел 12, SCR-08): анализы на проверке и действия агента на подтверждение.
 * Анализ открывается здесь же по ссылке ?analysis=… — с чек-листом и подтверждением
 */
export function ReviewQueue() {
  // Каждая профессия видит то, что может утвердить (ROLE-06): маркетолог — анализы, менеджер — действия агента
  const { session } = useSession();
  const role = session.kind === "user" ? session.me.role : null;
  const seesAnalyses = role !== null && can(role, "approveAnalysis");
  const seesActions = role !== null && can(role, "replyToCustomer");
  const opened = useSearchParams().get("analysis");
  const [queue, setQueue] = useState<Queue | null>(null);
  const [errors, setErrors] = useState<string[]>([]);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    if (opened) return;
    let active = true;
    apiGet<Queue>("/api/v1/review-queue")
      .then((data) => {
        if (active) setQueue(data);
      })
      .catch((e: unknown) => {
        if (active) setErrors(reviewErrorText(e, "Не удалось загрузить очередь проверки"));
      });
    return () => {
      active = false;
    };
  }, [opened, version]);

  if (opened) return <AnalysisById id={opened} />;

  if (!queue) {
    return errors.length > 0 ? <FormErrors messages={errors} /> : <Text tone="slate">Загружаем очередь</Text>;
  }

  return (
    <div className="flex flex-col gap-40">
      {seesAnalyses && (
        <section className="flex flex-col gap-16">
          <div className="flex flex-col gap-4">
            <Heading level="feature" as="h2">
              Анализы на проверке
            </Heading>
            <Text tone="slate">Отправленные на проверку версии. Подтвердить можно после пяти пунктов чек-листа</Text>
          </div>
          {queue.analyses.length === 0 ? (
            <Card variant="cloud">
              <Text tone="slate">Анализов на проверке нет. Когда кто-то нажмёт «Отправить на проверку» в инструменте, версия появится здесь</Text>
            </Card>
          ) : (
            <ul className="flex flex-col overflow-hidden rounded-2xl border border-steel">
              {queue.analyses.map((a) => (
                <li key={a.id} className="border-t border-steel first:border-t-0">
                  <Link
                    href={`/review?analysis=${a.id}`}
                    className="flex flex-wrap items-center gap-12 px-16 py-12 transition-colors duration-150 ease-standard hover:bg-cloud"
                  >
                    <Text as="span">{toolLabel[a.tool]}</Text>
                    <span className="rounded-lg border border-steel bg-cloud px-8 py-4 text-small text-charcoal">{statusLabel[a.status]}</span>
                    <Text as="span" variant="small" tone="slate" className="ml-auto font-mono tabular-nums">
                      версия {a.version} · {new Date(a.createdAt).toLocaleString("ru-RU", { dateStyle: "short", timeStyle: "short" })}
                    </Text>
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </section>
      )}

      {seesActions && (
        <section className="flex flex-col gap-16">
          <div className="flex flex-col gap-4">
            <Heading level="feature" as="h2">
              Действия на подтверждение
            </Heading>
            <Text tone="slate">Что предложил агент. Текст можно поправить: сохраняется и черновик ИИ, и итог</Text>
          </div>
          {queue.actions.length === 0 ? (
            <Card variant="cloud">
              <Text tone="slate">Действий на подтверждение нет. Черновики ответов агента появятся здесь и во «Входящих»</Text>
            </Card>
          ) : (
            <div className="flex flex-col gap-16">
              {queue.actions.map((a) => (
                <ActionCard key={a.id} action={a} onDone={() => setVersion((v) => v + 1)} />
              ))}
            </div>
          )}
        </section>
      )}
      <FormErrors messages={errors} />
    </div>
  );
}
