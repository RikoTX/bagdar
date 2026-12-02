"use client";

import { useMemo, useState } from "react";
import { Area, AreaChart } from "@/components/charts/area-chart";
import { Grid } from "@/components/charts/grid";
import { PieCenter } from "@/components/charts/pie-center";
import { PieChart } from "@/components/charts/pie-chart";
import { PieSlice } from "@/components/charts/pie-slice";
import { ChartTooltip } from "@/components/charts/tooltip";
import { XAxis } from "@/components/charts/x-axis";
import { Card, Text } from "@/components/ui";
import { cn } from "@/lib/cn";
import { formatMoney, formatNumber, type SalesSummary } from "@/lib/sales";

/** Цвета серий графиков — переменные --chart-* из globals.css. */
const seriesColors = ["var(--chart-1)", "var(--chart-2)", "var(--chart-3)", "var(--chart-4)", "var(--chart-5)"];

/** "2026-11-25" → локальная дата без сдвига часового пояса. */
function toDate(iso: string) {
  const [y, m, d] = iso.split("-").map(Number);
  return new Date(y, m - 1, d);
}

/** Выручка по дням: плавная площадь, подсказка с выручкой и заказами за день. */
export function DailyRevenueChart({ daily }: { daily: SalesSummary["daily"] }) {
  const data = useMemo(() => daily.map((d) => ({ date: toDate(d.date), revenue: d.revenue, orders: d.orders })), [daily]);

  return (
    <Card variant="paper" className="flex flex-col gap-12">
      <Text variant="small" tone="slate">
        Выручка по дням
      </Text>
      <AreaChart data={data} aspectRatio="3 / 1" margin={{ top: 24, right: 16, bottom: 32, left: 16 }}>
        <Grid horizontal numTicksRows={4} />
        <Area dataKey="revenue" fill="var(--chart-line-primary)" fillOpacity={0.35} />
        <XAxis numTicks={{ base: 3, md: 5, lg: 7 }} />
        <ChartTooltip
          rows={(point) => [
            { color: "var(--chart-line-primary)", label: "Выручка", value: formatMoney(Number(point.revenue)) },
            { color: "var(--chart-2)", label: "Заказов", value: formatNumber(Number(point.orders)) },
          ]}
        />
      </AreaChart>
    </Card>
  );
}

/** Каналы продаж: кольцо долей выручки и легенда с суммами. Наведение на канал подсвечивает его в кольце. */
export function ChannelsChart({ channels }: { channels: SalesSummary["channels"] }) {
  const [hovered, setHovered] = useState<number | null>(null);
  const data = useMemo(
    () => channels.map((c, i) => ({ label: c.channel, value: c.revenue, color: seriesColors[i % seriesColors.length] })),
    [channels],
  );

  return (
    <Card variant="paper" className="flex flex-col gap-12">
      <Text variant="small" tone="slate">
        Каналы продаж
      </Text>
      {channels.length === 0 ? (
        <Text tone="slate">За период продаж нет</Text>
      ) : (
        <div className="flex flex-col items-center gap-16 sm:flex-row sm:items-center">
          <PieChart data={data} size={200} innerRadius={64} padAngle={0.02} cornerRadius={4} hoveredIndex={hovered} onHoverChange={setHovered}>
            {data.map((d, i) => (
              <PieSlice key={d.label} index={i} />
            ))}
            <PieCenter defaultLabel="Выручка">
              {({ value, label, isHovered }) => (
                <div className="flex flex-col items-center gap-2 text-center">
                  <span className="text-body-compact tabular-nums text-ink">
                    {isHovered ? `${formatNumber(Math.round((value / totalOf(channels)) * 1000) / 10)}%` : formatMoney(value)}
                  </span>
                  <span className="max-w-88 truncate text-small text-slate">{label}</span>
                </div>
              )}
            </PieCenter>
          </PieChart>

          <ul className="flex w-full min-w-0 flex-col gap-8">
            {channels.map((c, i) => (
              <li
                key={c.channel}
                className={cn(
                  "flex flex-col gap-2 rounded-md px-8 py-4 transition-colors",
                  hovered === i && "bg-cloud",
                )}
                onMouseEnter={() => setHovered(i)}
                onMouseLeave={() => setHovered(null)}
              >
                <span className="flex min-w-0 items-center gap-8">
                  <svg className="size-8 shrink-0" viewBox="0 0 8 8" aria-hidden>
                    <circle cx="4" cy="4" r="4" fill={seriesColors[i % seriesColors.length]} />
                  </svg>
                  <Text className="truncate">{c.channel}</Text>
                </span>
                <span className="pl-16 text-small tabular-nums text-charcoal">
                  {formatMoney(c.revenue)} · {formatNumber(c.sharePercent)}% · заказов {formatNumber(c.orders)}
                </span>
              </li>
            ))}
          </ul>
        </div>
      )}
    </Card>
  );
}

function totalOf(channels: SalesSummary["channels"]) {
  return channels.reduce((sum, c) => sum + c.revenue, 0) || 1;
}
