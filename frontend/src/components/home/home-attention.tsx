"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Card, Heading, Text } from "@/components/ui";
import { canSee, getModule } from "@/config/modules";
import { analysisErrorText } from "@/lib/analysis";
import { apiGet } from "@/lib/api";
import { cn } from "@/lib/cn";
import { levelDot } from "@/lib/crisis";
import { incidentLevelLabel, waitingFor, type HomeSummary } from "@/lib/home";
import { channelLabel, stageLabel } from "@/lib/inbox";
import { formatMoney, formatNumber } from "@/lib/sales";
import { useSession } from "@/lib/session";

/**
 * Что требует внимания сегодня (SCR-02): диалоги без ответа, горячие лиды, черновики и анализы на проверке,
 * открытые инциденты, расход за месяц. Каждая плитка ведёт в свой раздел.
 * Набор плиток свой для профессии (ROLE-06): сервер не присылает блоки чужих разделов.
 */
export function HomeAttention() {
  const { session } = useSession();
  const seesCrisis = session.kind === "user" && canSee(getModule("crisis"), session.me.role);
  const [data, setData] = useState<{ summary: HomeSummary; loadedAt: number } | null>(null);
  const [errors, setErrors] = useState<string[]>([]);

  useEffect(() => {
    let active = true;
    apiGet<HomeSummary>("/api/v1/home")
      .then((summary) => {
        if (active) setData({ summary, loadedAt: Date.now() });
      })
      .catch((e: unknown) => {
        if (active) setErrors(analysisErrorText(e, "Не удалось загрузить сводку"));
      });
    return () => {
      active = false;
    };
  }, []);

  if (errors.length > 0) return <FormErrors messages={errors} />;
  if (!data) return <Text tone="slate">Загрузка…</Text>;
  const { summary: s, loadedAt } = data;

  return (
    <section className="flex flex-col gap-24">
      <Heading level="feature" as="h2">
        Требует внимания
      </Heading>

      {s.limitWarning && (
        <Link href="/settings" className="rounded-2xl border border-ink bg-paper p-16 transition-colors hover:bg-cloud">
          <Text>{s.limitWarning}</Text>
        </Link>
      )}

      <div className="grid grid-cols-2 gap-16 md:grid-cols-3">
        {s.attentionTotal !== null && (
          <Tile href="/inbox" label="Ждут ответа" value={formatNumber(s.attentionTotal)} alert={s.attentionTotal > 0} />
        )}
        {s.draftsWaiting !== null && (
          <Tile href="/inbox" label="Черновики агента" value={formatNumber(s.draftsWaiting)} alert={s.draftsWaiting > 0} />
        )}
        {s.hotLeadsTotal !== null && <Tile href="/crm" label="Горячие лиды" value={formatNumber(s.hotLeadsTotal)} />}
        {s.analysesInReview !== null && (
          <Tile href="/review" label="Анализы на проверке" value={formatNumber(s.analysesInReview)} alert={s.analysesInReview > 0} />
        )}
        {seesCrisis && (
          <Tile href="/crisis" label="Открытые инциденты" value={formatNumber(s.incidents.length)} alert={s.incidents.length > 0} />
        )}
        {s.spend && (
          <Tile
            href="/journal"
            label="Расход за месяц"
            value={formatMoney(s.spend.expenses)}
            hint={`ИИ: ${formatNumber(s.spend.aiRequests)} запр. · сообщений: ${formatNumber(s.spend.messagesSent)}`}
          />
        )}
      </div>

      <div className="grid gap-24 lg:grid-cols-2 empty:hidden">
        {s.attentionTotal !== null && (
          <List title="Ждут ответа" empty="Все клиенты получили ответ." more={s.attentionTotal - s.attention.length} moreHref="/inbox">
            {s.attention.map((c) => (
              <Row key={c.id} href={`/inbox?conversation=${c.id}`}>
                <span className="flex items-center justify-between gap-8">
                  <span className="truncate text-body-compact text-ink">{c.customerName}</span>
                  <span className="shrink-0 text-small tabular-nums text-slate">ждёт {waitingFor(c.waitingSince, loadedAt)}</span>
                </span>
                <span className="truncate text-small text-charcoal">
                  {c.needsHuman ? `Агент передал: ${c.handoffReason ?? "нужен человек"}` : (c.lastMessage ?? "Новое сообщение")}
                </span>
                <span className="text-small text-slate">{channelLabel[c.channel]}</span>
              </Row>
            ))}
          </List>
        )}

        {s.hotLeadsTotal !== null && (
          <List title="Горячие лиды" empty="Горячих лидов нет." more={s.hotLeadsTotal - s.hotLeads.length} moreHref="/crm">
            {s.hotLeads.map((l) => (
              <Row key={l.id} href={`/crm?lead=${l.id}`}>
                <span className="flex items-center justify-between gap-8">
                  <span className="truncate text-body-compact text-ink">{l.customerName}</span>
                  {l.amount > 0 && <span className="shrink-0 text-small tabular-nums text-charcoal">{formatMoney(l.amount)}</span>}
                </span>
                <span className="truncate text-small text-charcoal">{l.need ?? "Потребность не указана"}</span>
                <span className="truncate text-small text-slate">
                  {stageLabel[l.stage]}
                  {l.nextStep && ` · дальше: ${l.nextStep}`}
                </span>
              </Row>
            ))}
          </List>
        )}
      </div>

      {seesCrisis && s.incidents.length > 0 && (
        <List title="Инциденты" empty="" more={0} moreHref="/crisis">
          {s.incidents.map((i) => {
            const level = i.level ?? i.suggestedLevel;
            return (
              <Row key={i.id} href="/crisis">
                <span className="flex items-center gap-8">
                  {level && (
                    <svg className={cn("size-8 shrink-0 rounded-full", levelDot[level])} viewBox="0 0 8 8" aria-hidden />
                  )}
                  <span className="truncate text-body-compact text-ink">{i.title}</span>
                </span>
                <span className="text-small text-slate">
                  {i.status === "proposed"
                    ? `Ждёт утверждения уровня${level ? ` · ИИ предлагает: ${incidentLevelLabel[level]}` : ""}`
                    : `Открыт${level ? ` · ${incidentLevelLabel[level]}` : ""}`}
                </span>
              </Row>
            );
          })}
        </List>
      )}
    </section>
  );
}

function Tile({ href, label, value, hint, alert }: { href: string; label: string; value: string; hint?: string; alert?: boolean }) {
  return (
    <Link href={href} className="rounded-2xl transition-colors hover:bg-cloud">
      <Card variant="paper" className="flex h-full flex-col gap-4 border border-steel">
        <Text variant="small" tone="slate">
          {label}
        </Text>
        <span className={cn("text-feature-heading tabular-nums", alert ? "text-ink" : "text-slate")}>{value}</span>
        {hint && (
          <Text variant="small" tone="slate">
            {hint}
          </Text>
        )}
      </Card>
    </Link>
  );
}

function List({
  title,
  empty,
  more,
  moreHref,
  children,
}: {
  title: string;
  empty: string;
  more: number;
  moreHref: string;
  children: React.ReactNode[];
}) {
  return (
    <div className="flex flex-col gap-8">
      <Text variant="small" tone="slate">
        {title}
      </Text>
      {children.length === 0 ? (
        <Card variant="cloud">
          <Text tone="slate">{empty}</Text>
        </Card>
      ) : (
        <ul className="flex flex-col overflow-hidden rounded-2xl border border-steel">{children}</ul>
      )}
      {more > 0 && (
        <Link href={moreHref} className="text-small text-slate underline hover:text-ink">
          Ещё {formatNumber(more)}
        </Link>
      )}
    </div>
  );
}

function Row({ href, children }: { href: string; children: React.ReactNode }) {
  return (
    <li className="border-t border-steel first:border-t-0">
      <Link href={href} className="flex min-w-0 flex-col gap-2 px-16 py-12 transition-colors hover:bg-cloud">
        {children}
      </Link>
    </li>
  );
}
