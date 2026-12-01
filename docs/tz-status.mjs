// Проверка формата docs/TZ-STATUS.md и сводка по прогрессу.
// Запуск из корня репозитория: node docs/tz-status.mjs
// Код выхода 1, если формат нарушен.

import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const file = join(dirname(fileURLToPath(import.meta.url)), "TZ-STATUS.md");
const lines = readFileSync(file, "utf8").split(/\r?\n/);

const STATUSES = ["не начато", "в работе", "готово", "заблокировано"];
const ITEM = /^- \[( |x)\] \*\*([A-Z0-9][A-Z0-9.\-]*)\*\* \((Х|1|2|—)\) (.+?) — `([^`]+)`(?: · (.+))?$/;

const errors = [];
const ids = new Map();
const sections = [];
let current = null;
let inCodeBlock = false;

lines.forEach((line, index) => {
  const n = index + 1;
  if (line.trimStart().startsWith("```")) {
    inCodeBlock = !inCodeBlock;
    return;
  }
  if (inCodeBlock) return;
  if (line.startsWith("## ")) {
    current = { title: line.slice(3).trim(), counts: Object.fromEntries(STATUSES.map((s) => [s, 0])) };
    sections.push(current);
    return;
  }
  if (!line.startsWith("- [")) return;

  const m = ITEM.exec(line);
  if (!m) {
    errors.push(`строка ${n}: не соответствует формату «- [ ] **ID** (этап) Текст — \`статус\` · примечание»`);
    return;
  }
  const [, check, id, , , status, note] = m;

  if (!STATUSES.includes(status)) {
    errors.push(`строка ${n}: ${id} — неизвестный статус «${status}». Допустимо: ${STATUSES.join(", ")}`);
    return;
  }
  if ((check === "x") !== (status === "готово")) {
    errors.push(`строка ${n}: ${id} — галочка [x] ставится только вместе со статусом «готово», и наоборот`);
  }
  if ((status === "в работе" || status === "заблокировано") && !note) {
    errors.push(`строка ${n}: ${id} — для статуса «${status}» нужно примечание: кто делает, что осталось или причина`);
  }
  if (ids.has(id)) {
    errors.push(`строка ${n}: ${id} — повтор ID (уже на строке ${ids.get(id)})`);
  }
  ids.set(id, n);
  if (current) current.counts[status] += 1;
});

const total = Object.fromEntries(STATUSES.map((s) => [s, 0]));
for (const s of sections) for (const k of STATUSES) total[k] += s.counts[k];
const all = Object.values(total).reduce((a, b) => a + b, 0);

const fmt = (c) => STATUSES.map((s) => `${s}: ${c[s]}`).join(" · ");
for (const s of sections) {
  const sum = Object.values(s.counts).reduce((a, b) => a + b, 0);
  if (sum > 0) console.log(`${s.title}\n  ${fmt(s.counts)}`);
}
console.log(`\nВсего требований: ${all}`);
console.log(fmt(total));
console.log(`Готово: ${all ? ((total["готово"] / all) * 100).toFixed(1) : "0.0"}%`);

if (errors.length) {
  console.error(`\nОшибки формата (${errors.length}):`);
  for (const e of errors) console.error(`  ${e}`);
  process.exit(1);
}
