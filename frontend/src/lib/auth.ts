/** Ответ /api/v1/auth/login, /auth/register и /me. Заменится типом из OpenAPI (ARCH-07). */
export type MeResponse = {
  userId: string;
  name: string;
  email: string;
  businessId: string;
  businessName: string;
  role: Role;
  /** Пароль временный (аккаунт создал владелец): сначала нужно сменить пароль */
  mustChangePassword: boolean;
};

/** Профессия в бизнесе (раздел 3, ROLE-06). От неё зависят права и меню */
export type Role = "owner" | "manager" | "marketer" | "targetologist" | "seller";

export const roleLabel: Record<Role, string> = {
  owner: "предприниматель",
  manager: "менеджер",
  marketer: "маркетолог",
  targetologist: "таргетолог",
  seller: "продавец",
};

/** Что делает профессия — подсказка при выборе роли в команде */
export const roleHint: Record<Role, string> = {
  owner: "Всё: решения, деньги, команда и настройки",
  manager: "Все диалоги и воронка команды, отчёты, очередь проверки",
  marketer: "Анализы, аудитория, конкуренты, контент-план, отчёты",
  targetologist: "Таблица CPA, аудитория, расходы на рекламу, рентабельность",
  seller: "Свои диалоги и лиды, подсказки, справка по товарам",
};

/**
 * Права профессий на сервере (backend/src/Bagdar.Api/Auth/Policies.cs) — для экранов, которые
 * собираются из частей. Это только удобство интерфейса: запрет проверяет сервер.
 */
const permissions = {
  approveAnalysis: ["owner", "marketer"],
  replyToCustomer: ["owner", "manager", "seller"],
  runAnalysis: ["owner", "marketer", "targetologist"],
  viewAuditLog: ["owner"],
  viewTeam: ["owner", "manager"],
} as const satisfies Record<string, readonly Role[]>;

export function can(role: Role, permission: keyof typeof permissions): boolean {
  return (permissions[permission] as readonly Role[]).includes(role);
}
