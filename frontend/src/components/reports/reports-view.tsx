"use client";

import { useEffect, useState, type FormEvent } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { CpaTable } from "@/components/reports/cpa-table";
import { Button, Card, Heading, InputField, SelectField, Text } from "@/components/ui";
import { analysisErrorText } from "@/lib/analysis";
import { apiGet, apiPost } from "@/lib/api";
import { can } from "@/lib/auth";
import {
  humanDecisionLabels,
  systemDecisionLabels,
  type CpaReport,
  type CpaRow,
  type Decision,
  type HumanDecision,
  type WeeklyReport,
} from "@/lib/reports";
import { formatDate, formatMoney, formatNumber } from "@/lib/sales";
import { useSession } from "@/lib/session";

/**
 * Экран «Отчёты» (SCR-10): таблица CPA, рекомендации с решением маркетолога и недельный отчёт по кнопке.
 * Менеджер только смотрит (ROLE-06): решать по публикациям и собирать отчёт могут те, кто запускает анализы.
 */
export function ReportsView() {
  const { session } = useSession();
  const canAct = session.kind === "user" && can(session.me.role, "runAnalysis");
  const [cpa, setCpa] = useState<CpaReport | null>(null);
  const [errors, setErrors] = useState<string[]>([]);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    let active = true;
    apiGet<CpaReport>("/api/v1/reports/cpa")
      .then((data) => {
        if (!active) return;
        setCpa(data);
        setErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setErrors(analysisErrorText(e, "Не удалось посчитать таблицу CPA"));
      });
    return () => {
      active = false;
    };
  }, [version]);

  const posts = cpa?.table.rows.filter((r) => r.postId !== null) ?? [];

  return (
    <div className="flex flex-col gap-48">
      <section className="flex flex-col gap-16">
        <div className="flex flex-col gap-4">
          <Heading level="feature" as="h2">
            Таблица CPA
          </Heading>
          <Text tone="slate">
            Сколько стоит заявка и покупатель по каждой публикации. Считается заново при каждом открытии: отметили оплату — цифры изменились. Нажмите
            на подчёркнутую цифру, чтобы увидеть формулу.
          </Text>
        </div>
        <FormErrors messages={errors} />
        {cpa === null ? (
          errors.length === 0 && <Text tone="slate">Загрузка…</Text>
        ) : cpa.table.rows.length === 0 ? (
          <Card variant="cloud">
            <Text tone="slate">Считать пока нечего: нет расходов и заявок по публикациям. Расходы вносятся в разделе «Журнал и расходы».</Text>
          </Card>
        ) : (
          <CpaTable table={cpa.table} />
        )}
      </section>

      {posts.length > 0 && (
        <section className="flex flex-col gap-16">
          <div className="flex flex-col gap-4">
            <Heading level="feature" as="h2">
              Что делать с публикациями
            </Heading>
            <Text tone="slate">Система предлагает по правилам, решаете вы. Пока продаж мало, вывод не делается.</Text>
          </div>
          <ul className="flex flex-col gap-16">
            {posts.map((row) => (
              <DecisionCard
                key={row.postId}
                row={row}
                last={cpa?.decisions.find((d) => d.postId === row.postId)}
                onSaved={() => setVersion((v) => v + 1)}
                canAct={canAct}
              />
            ))}
          </ul>
        </section>
      )}

      <WeeklySection canAct={canAct} />
    </div>
  );
}

function DecisionCard({ row, last, onSaved, canAct }: { row: CpaRow; last: Decision | undefined; onSaved: () => void; canAct: boolean }) {
  const [decision, setDecision] = useState<HumanDecision>(last?.decision ?? "observe");
  const [comment, setComment] = useState("");
  const [errors, setErrors] = useState<string[]>([]);
  const [saving, setSaving] = useState(false);

  async function save(e: FormEvent) {
    e.preventDefault();
    setSaving(true);
    try {
      await apiPost<Decision>("/api/v1/reports/decisions", { postId: row.postId, decision, comment: comment || null, checkOn: null });
      setComment("");
      setErrors([]);
      onSaved();
    } catch (err) {
      setErrors(analysisErrorText(err, "Не удалось сохранить решение"));
    } finally {
      setSaving(false);
    }
  }

  return (
    <li>
      <Card variant="paper" className="flex flex-col gap-12 border border-steel">
        <div className="flex flex-col gap-4">
          <Text variant="body-large">
            {row.codeWord} — {row.title}
          </Text>
          {row.decision && (
            <>
              <Text>Система предлагает: {systemDecisionLabels[row.decision.kind]}</Text>
              <Text variant="small" tone="slate">
                {row.decision.reason}
                {row.decision.ruleCode && ` (правило ${row.decision.ruleCode})`}
              </Text>
              {row.decision.warnings.map((w) => (
                <Text key={w} variant="small" tone="slate">
                  {w}
                </Text>
              ))}
            </>
          )}
          {last && (
            <Text variant="small" tone="charcoal">
              Ваше решение: {humanDecisionLabels[last.decision]} · {last.decidedByName ?? "—"},{" "}
              {new Date(last.createdAt).toLocaleDateString("ru-RU")}
              {last.comment && ` · ${last.comment}`}
            </Text>
          )}
        </div>
        {canAct && (
          <form className="flex flex-wrap items-end gap-12" onSubmit={save}>
            <SelectField label="Решение" value={decision} onChange={(e) => setDecision(e.target.value as HumanDecision)}>
              {Object.entries(humanDecisionLabels).map(([value, label]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </SelectField>
            <InputField label="Комментарий" className="min-w-0 flex-1" maxLength={1000} value={comment} onChange={(e) => setComment(e.target.value)} />
            <Button type="submit" variant="graphite" disabled={saving}>
              Сохранить решение
            </Button>
          </form>
        )}
        <FormErrors messages={errors} />
      </Card>
    </li>
  );
}

const known = (value: number | null, suffix = "") => (value === null ? "нет данных" : `${formatNumber(value)}${suffix}`);

function WeeklySection({ canAct }: { canAct: boolean }) {
  const [reports, setReports] = useState<WeeklyReport[] | null>(null);
  const [selected, setSelected] = useState(0);
  const [periodStart, setPeriodStart] = useState("");
  const [errors, setErrors] = useState<string[]>([]);
  const [building, setBuilding] = useState(false);

  useEffect(() => {
    let active = true;
    apiGet<WeeklyReport[]>("/api/v1/reports/weekly")
      .then((data) => {
        if (active) setReports(data);
      })
      .catch((e: unknown) => {
        if (active) setErrors(analysisErrorText(e, "Не удалось загрузить отчёты"));
      });
    return () => {
      active = false;
    };
  }, []);

  async function build(e: FormEvent) {
    e.preventDefault();
    setBuilding(true);
    try {
      const report = await apiPost<WeeklyReport>("/api/v1/reports/weekly", { periodStart: periodStart || null });
      setReports((list) => [report, ...(list ?? [])]);
      setSelected(0);
      setErrors([]);
    } catch (err) {
      setErrors(analysisErrorText(err, "Не удалось собрать отчёт"));
    } finally {
      setBuilding(false);
    }
  }

  const report = reports?.[selected];

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Недельный отчёт
        </Heading>
        <Text tone="slate">
          Публикации за 7 дней. До 9-го дня отчёт предварительный: данные Instagram приходят с опозданием. Без даты собираются последние 7 дней.
        </Text>
      </div>

      <form className="flex flex-wrap items-end gap-12" onSubmit={build}>
        {canAct && (
          <>
            <InputField label="Начало периода" type="date" value={periodStart} onChange={(e) => setPeriodStart(e.target.value)} />
            <Button type="submit" variant="graphite" disabled={building}>
              {building ? "Собираю…" : "Собрать отчёт"}
            </Button>
          </>
        )}
        {reports && reports.length > 1 && (
          <SelectField label="Прошлые отчёты" value={selected} onChange={(e) => setSelected(Number(e.target.value))}>
            {reports.map((r, i) => (
              <option key={r.id} value={i}>
                {formatDate(r.periodStart)}–{formatDate(r.periodEnd)} · собран {new Date(r.createdAt).toLocaleDateString("ru-RU")}
              </option>
            ))}
          </SelectField>
        )}
      </form>
      <FormErrors messages={errors} />

      {reports && !report && (
        <Card variant="cloud">
          <Text tone="slate">Отчётов ещё нет.</Text>
        </Card>
      )}

      {report && (
        <div className="flex flex-col gap-16">
          <Text>
            {formatDate(report.periodStart)}–{formatDate(report.periodEnd)} · {report.kind === "final" ? "итоговый" : "предварительный"} · публикаций:{" "}
            {formatNumber(report.data.posts)}
          </Text>
          <div className="grid gap-16 sm:grid-cols-2">
            <Block
              title="Внимание"
              lines={[
                `Просмотры: ${known(report.data.attention.views)}`,
                `Охват: ${known(report.data.attention.reach)}`,
                `Пропуск за 3 секунды: ${known(report.data.attention.skipRate3s, "%")}`,
                `Среднее время просмотра: ${known(report.data.attention.averageWatchSeconds, " с")}`,
              ]}
            />
            <Block
              title="Интерес"
              lines={[
                `Лайки: ${known(report.data.interest.likes)}`,
                `Комментарии: ${known(report.data.interest.comments)}`,
                `Сохранения: ${known(report.data.interest.saves)}`,
                `Репосты: ${known(report.data.interest.shares)}`,
              ]}
            />
            <Block
              title="Лиды и продажи"
              lines={[
                `Заявки: ${formatNumber(report.data.leads)}`,
                `Продажи: ${formatNumber(report.data.sales)}`,
                `Выручка: ${formatMoney(report.data.revenue)}`,
              ]}
            />
            <Block
              title="Офферы"
              lines={
                report.data.offers.length === 0
                  ? ["Нет публикаций за период"]
                  : report.data.offers.map(
                      (o) => `${o.offer} · ${o.segment}: заявок ${formatNumber(o.leads)}, продаж ${formatNumber(o.sales)}, ${formatMoney(o.revenue)}`,
                    )
              }
            />
          </div>
          <Text variant="small" tone="slate">
            Деньги за период
          </Text>
          <CpaTable table={report.data.money} />
        </div>
      )}
    </section>
  );
}

function Block({ title, lines }: { title: string; lines: string[] }) {
  return (
    <Card variant="cloud" className="flex flex-col gap-4">
      <Text variant="small" tone="slate">
        {title}
      </Text>
      {lines.map((line) => (
        <Text key={line}>{line}</Text>
      ))}
    </Card>
  );
}
