"use client";

import { useEffect, useState } from "react";
import { AnalysisPanel } from "@/components/analysis/analysis-panel";
import { Heading, InputField, Text, TextAreaField } from "@/components/ui";
import { apiGet } from "@/lib/api";
import type { Analysis } from "@/lib/analysis";

type Form = {
  niche: string;
  city: string;
  buyers: string;
  purchasesPerYear: string;
  averageCheck: string;
  samPercent: string;
  somPercent: string;
  source: string;
};

const emptyForm: Form = { niche: "", city: "", buyers: "", purchasesPerYear: "", averageCheck: "", samPercent: "", somPercent: "", source: "" };

/** Число из поля: пробелы и запятая допустимы. NaN — не число, null — пусто */
function parse(value: string): number | null {
  const trimmed = value.replace(/\s/g, "").replace(",", ".");
  return trimmed === "" ? null : Number(trimmed);
}

/** Заполнить форму параметрами прошлого расчёта, чтобы пересчитывать с правкой, а не вводить всё заново */
function fromAnalysis(a: Analysis): Form {
  const p = a.parameters;
  const text = (key: string) => (typeof p[key] === "string" || typeof p[key] === "number" ? String(p[key]) : "");
  return {
    niche: text("niche"),
    city: text("city"),
    buyers: text("buyers"),
    purchasesPerYear: text("purchasesPerYear"),
    averageCheck: text("averageCheck"),
    samPercent: text("samPercent"),
    somPercent: text("somPercent"),
    source: text("source"),
  };
}

/**
 * Анализ рынка (FR-601–FR-603): ниша, город и оценки пользователя → TAM, SAM, SOM в тенге в год. Источник данных обязателен
 * и виден у каждого числа. Скачать можно после проверки источников специалистом
 */
export function MarketPage() {
  const [form, setForm] = useState<Form | null>(null);

  useEffect(() => {
    let active = true;
    apiGet<Analysis | undefined>("/api/v1/analyses/latest?tool=market")
      .then((a) => {
        if (active) setForm(a ? fromAnalysis(a) : emptyForm);
      })
      .catch(() => {
        if (active) setForm(emptyForm);
      });
    return () => {
      active = false;
    };
  }, []);

  if (form === null) return <Text tone="slate">Загружаем параметры</Text>;

  const set = (key: keyof Form) => (e: { target: { value: string } }) => setForm({ ...form, [key]: e.target.value });
  const buyers = parse(form.buyers);
  const purchases = parse(form.purchasesPerYear);
  const check = parse(form.averageCheck);
  const sam = parse(form.samPercent);
  const som = parse(form.somPercent);

  const positive = (v: number | null) => v !== null && Number.isFinite(v) && v > 0;
  const percent = (v: number | null) => v !== null && Number.isFinite(v) && v >= 0 && v <= 100;
  const problems = [
    !form.niche.trim() && "ниша",
    !form.city.trim() && "город",
    !(positive(buyers) && Number.isInteger(buyers)) && "число покупателей",
    !positive(purchases) && "покупок в год",
    !(positive(check) && Number.isInteger(check)) && "средний чек",
    !percent(sam) && "доля SAM",
    !percent(som) && "доля SOM",
    !form.source.trim() && "источник данных",
  ].filter((x): x is string => typeof x === "string");

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Размер рынка
        </Heading>
        <Text tone="slate">
          TAM — весь рынок ниши в городе, SAM — часть, которую вы можете обслужить, SOM — то, что реально получить. Считает код по
          вашим оценкам; у каждого числа видны формула и источник
        </Text>
      </div>

      <div className="grid gap-12 sm:grid-cols-2">
        <InputField label="Ниша" maxLength={200} value={form.niche} onChange={set("niche")} />
        <InputField label="Город" maxLength={100} value={form.city} onChange={set("city")} />
      </div>
      <div className="grid gap-12 sm:grid-cols-3">
        <InputField
          label="Покупателей в нише"
          hint="Целое число людей или компаний"
          inputMode="numeric"
          aria-invalid={form.buyers !== "" && !(positive(buyers) && Number.isInteger(buyers))}
          value={form.buyers}
          onChange={set("buyers")}
        />
        <InputField
          label="Покупок в год на одного"
          inputMode="decimal"
          aria-invalid={form.purchasesPerYear !== "" && !positive(purchases)}
          value={form.purchasesPerYear}
          onChange={set("purchasesPerYear")}
        />
        <InputField
          label="Средний чек, ₸"
          inputMode="numeric"
          aria-invalid={form.averageCheck !== "" && !(positive(check) && Number.isInteger(check))}
          value={form.averageCheck}
          onChange={set("averageCheck")}
        />
        <InputField
          label="Доля SAM от TAM, %"
          hint="Сколько рынка вы можете обслужить: город, доставка, ассортимент"
          inputMode="decimal"
          aria-invalid={form.samPercent !== "" && !percent(sam)}
          value={form.samPercent}
          onChange={set("samPercent")}
        />
        <InputField
          label="Доля SOM от SAM, %"
          hint="Сколько из обслуживаемого рынка реально получить"
          inputMode="decimal"
          aria-invalid={form.somPercent !== "" && !percent(som)}
          value={form.somPercent}
          onChange={set("somPercent")}
        />
      </div>
      <TextAreaField
        label="Источник данных"
        hint="Обязательно: откуда эти оценки — статистика, отчёт, опрос, собственные продажи. Его увидит проверяющий"
        rows={2}
        maxLength={500}
        value={form.source}
        onChange={set("source")}
      />

      <AnalysisPanel
        tool="market"
        runLabel="Посчитать"
        showTables
        parameters={{
          niche: form.niche,
          city: form.city,
          buyers,
          purchasesPerYear: purchases,
          averageCheck: check,
          samPercent: sam,
          somPercent: som,
          source: form.source,
        }}
        blocked={problems.length > 0 ? `Заполните: ${problems.join(", ")}` : null}
        emptyHint="Расчёта ещё нет. Заполните параметры и источник данных и нажмите «Посчитать»"
      />
    </section>
  );
}
