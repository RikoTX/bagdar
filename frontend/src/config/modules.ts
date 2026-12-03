import type { LucideIcon } from "lucide-react";
import type { MeResponse } from "@/lib/auth";
import {
  BookOpen,
  Calculator,
  CalendarDays,
  ChartColumn,
  ChartPie,
  ClipboardCheck,
  FlaskConical,
  Handshake,
  Inbox,
  LayoutDashboard,
  MessageSquareText,
  Package,
  ScrollText,
  Settings,
  Sheet,
  ShieldAlert,
  SquareKanban,
  Store,
  Target,
  Users,
} from "lucide-react";

/**
 * Реестр модулей интерфейса по разделу 12 ТЗ (docs/Bagdar-TZ.pdf).
 * Это навигация и описание экранов, а не данные: данные модули получают только из API.
 * Требования (FR, SCR и т. д.) — ID из docs/TZ-STATUS.md.
 */

export type ModuleStage = "Х" | "1" | "2";

/** Роль пользователя в бизнесе (раздел 3) */
export type Role = MeResponse["role"];

const everyone: readonly Role[] = ["owner", "marketer", "seller"];
const ownerAndMarketer: readonly Role[] = ["owner", "marketer"];
const ownerOnly: readonly Role[] = ["owner"];

export type ModuleDef = {
  slug: string;
  href: string;
  title: string;
  description: string;
  icon: LucideIcon;
  /** Кто видит экран (раздел 12) */
  audience: string;
  /**
   * Каким ролям показывать экран: колонка «Кто видит» раздела 12 и матрица прав раздела 3.
   * Это только интерфейс — права всё равно проверяет сервер.
   */
  roles: readonly Role[];
  stage: ModuleStage;
  /** Что будет на экране по ТЗ */
  scope: string[];
  requirements: string[];
};

export type NavGroup = { title: string; slugs: string[] };

const modules = [
  {
    slug: "home",
    href: "/",
    title: "Главная",
    description: "Сводка по бизнесу: что требует внимания сегодня",
    icon: LayoutDashboard,
    audience: "все",
    roles: everyone,
    stage: "Х",
    scope: [
      "Неотвеченные диалоги",
      "Горячие лиды",
      "Что ждёт проверки",
      "Открытые инциденты",
      "Расход за месяц",
    ],
    requirements: ["SCR-02"],
  },
  {
    slug: "inbox",
    href: "/inbox",
    title: "Входящие",
    description: "Все диалоги из подключённых каналов в одном окне",
    icon: Inbox,
    audience: "все, продавец — свои и неназначенные",
    roles: everyone,
    stage: "Х",
    scope: [
      "Список диалогов с фильтрами: канал, статус лида, продавец, требует ответа человека",
      "Лента сообщений с пометкой автора: клиент, ИИ, человек",
      "Карточка лида и подсказки продавцу",
      "Кнопка «Пауза агента» и ручной ответ",
      "Таймер 24-часового окна WhatsApp",
    ],
    requirements: ["SCR-03", "FR-201", "FR-202", "FR-203", "FR-204", "FR-206", "FR-207", "FR-404"],
  },
  {
    slug: "crm",
    href: "/crm",
    title: "Мини-CRM",
    description: "Лиды от публикации до оплаты",
    icon: SquareKanban,
    audience: "все",
    roles: everyone,
    stage: "Х",
    scope: [
      "Канбан по этапам и список с фильтром и поиском",
      "Карточка лида: источник, потребность, статус, этап, сумма, продавец, следующий шаг",
      "Кнопка «Оплачено» с вводом суммы",
      "Выгрузка после проверки специалистом",
    ],
    requirements: ["SCR-04", "FR-301", "FR-302", "FR-303", "FR-304", "FR-305", "FR-306", "FR-307", "FR-308"],
  },
  {
    slug: "review",
    href: "/review",
    title: "Очередь проверки",
    description: "Анализы и действия, которые ждут подтверждения человека",
    icon: ClipboardCheck,
    audience: "владелец, маркетолог",
    roles: ownerAndMarketer,
    stage: "Х",
    scope: [
      "Анализы на проверке со статусом и версией",
      "Действия на подтверждение: текст с правкой, «Утвердить» и «Отклонить»",
    ],
    requirements: ["SCR-08", "HR-5.2.1", "HR-5.2.2"],
  },
  {
    slug: "tools",
    href: "/tools",
    title: "Инструменты",
    description: "Каталог анализов. Результат скачивается только после проверки",
    icon: FlaskConical,
    audience: "владелец, маркетолог",
    roles: ownerAndMarketer,
    stage: "Х",
    scope: [
      "Анализ продаж",
      "Анализ рынка",
      "Конкуренты и партнёры",
      "Аудитория и сегменты",
      "Рентабельность",
    ],
    requirements: ["SCR-05"],
  },
  {
    slug: "tools-sales",
    href: "/tools/sales",
    title: "Анализ продаж",
    description: "Загрузка таблицы продаж, проверка данных, сводка, RFM и CPA",
    icon: Sheet,
    audience: "владелец, маркетолог",
    roles: ownerAndMarketer,
    stage: "Х",
    scope: [
      "Загрузка .xlsx или CSV до 10 МБ",
      "Сопоставление столбцов, которое подтверждает человек",
      "Найденные проблемы с номерами строк и исправление",
      "Сводка, RFM, CPA и объяснение ИИ с кликом по цифре",
      "Чек-лист специалиста, подтверждение и скачивание",
    ],
    requirements: ["SCR-06", "SCR-07", "FR-501", "FR-502", "FR-503", "FR-504", "FR-505", "FR-506", "FR-507"],
  },
  {
    slug: "tools-market",
    href: "/tools/market",
    title: "Анализ рынка",
    description: "TAM, SAM и SOM с допущениями и источником данных",
    icon: Target,
    audience: "владелец, маркетолог",
    roles: ownerAndMarketer,
    stage: "Х",
    scope: [
      "Ввод: ниша, город, покупатели, покупок в год, средний чек, доли SAM и SOM",
      "TAM, SAM, SOM в тенге в год с допущениями и источником",
      "Проверка и подтверждение специалистом",
    ],
    requirements: ["FR-601", "FR-602", "FR-603"],
  },
  {
    slug: "tools-segments",
    href: "/tools/segments",
    title: "Аудитория и сегменты",
    description: "Боли, возражения, портреты и RFM-группы",
    icon: ChartPie,
    audience: "владелец, маркетолог",
    roles: ownerAndMarketer,
    stage: "Х",
    scope: [
      "Боли, возражения и портреты с цитатами из источника",
      "RFM-группы и что предложить каждой",
      "Рассылка только с согласием и через очередь подтверждения",
    ],
    requirements: ["FR-901", "FR-902", "FR-903"],
  },
  {
    slug: "tools-unit-economics",
    href: "/tools/unit-economics",
    title: "Рентабельность",
    description: "Прибыль с продажи, маржа и предельный CPA по товарам",
    icon: Calculator,
    audience: "владелец, маркетолог",
    roles: ownerAndMarketer,
    stage: "Х",
    scope: [
      "Прибыль с продажи, маржа и предельный CPA по каждому товару",
      "Точка безубыточности и LTV по прибыли (этап 1)",
    ],
    requirements: ["FR-1001", "FR-1002"],
  },
  {
    slug: "reports",
    href: "/reports",
    title: "Отчёты",
    description: "Недельный отчёт и таблица CPA по публикациям",
    icon: ChartColumn,
    audience: "владелец, маркетолог",
    roles: ownerAndMarketer,
    stage: "Х",
    scope: [
      "Недельный отчёт по блокам: внимание, интерес, лиды, продажи, деньги, офферы",
      "Таблица CPA со строкой «Итого»",
      "Рекомендации по правилам и решение маркетолога",
    ],
    requirements: ["SCR-10", "FR-1201", "FR-1202", "FR-1203", "FR-1204", "FR-1205"],
  },
  {
    slug: "competitors",
    href: "/competitors",
    title: "Конкуренты и партнёры",
    description: "Сравнение с конкурентами и оценка партнёров для коллабораций",
    icon: Handshake,
    audience: "владелец, маркетолог",
    roles: ownerAndMarketer,
    stage: "Х",
    scope: [
      "Таблица конкурентов с ручным вводом",
      "Источник и дата проверки у каждого значения",
      "Партнёры с оценкой по пяти критериям и решением",
      "Выводы ИИ и черновик предложения о коллаборации",
    ],
    requirements: ["SCR-11", "FR-701", "FR-702", "FR-704", "FR-705", "FR-801", "FR-802", "FR-804"],
  },
  {
    slug: "content",
    href: "/content",
    title: "Контент-план",
    description: "Неделя публикаций с сегментом, оффером и кодовым словом",
    icon: CalendarDays,
    audience: "владелец, маркетолог",
    roles: ownerAndMarketer,
    stage: "Х",
    scope: [
      "Неделя по дням и карточки публикаций",
      "Кнопка «Предложить план»",
      "Статусы: идея, на проверке, утверждено, опубликовано",
    ],
    requirements: ["SCR-09", "FR-1101", "FR-1102", "FR-1103", "FR-1104"],
  },
  {
    slug: "assistant",
    href: "/assistant",
    title: "Помощник",
    description: "Вопросы агенту по маркетингу и данным бизнеса",
    icon: MessageSquareText,
    audience: "владелец, маркетолог",
    roles: ownerAndMarketer,
    stage: "Х",
    scope: ["Чат с агентом", "Кнопки запуска инструментов в ответах", "Посторонние вопросы вежливо отклоняются"],
    requirements: ["SCR-13", "FR-1401", "FR-1402"],
  },
  {
    slug: "crisis",
    href: "/crisis",
    title: "Кризисный центр",
    description: "Инциденты по утверждённой инструкции. Ответ уходит только после человека",
    icon: ShieldAlert,
    audience: "все, утверждение — владелец",
    roles: everyone,
    stage: "Х",
    scope: [
      "Список инцидентов с уровнем",
      "Факты и 10 шагов с таймерами",
      "Черновики заявлений с подсветкой незаполненных полей",
      "Ссылки на пункты инструкции",
      "Журнал репутации",
    ],
    requirements: ["SCR-12", "FR-1301", "FR-1302", "FR-1303", "FR-1304", "FR-1305", "FR-1306", "FR-1309"],
  },
  {
    slug: "business",
    href: "/business",
    title: "Профиль бизнеса",
    description: "Контакты, график, доставка и оплата. Отсюда агент отвечает клиентам",
    icon: Store,
    audience: "все, менять — владелец",
    roles: everyone,
    stage: "Х",
    scope: [
      "Название, ниша, город",
      "WhatsApp, Instagram, Telegram",
      "График работы, доставка и оплата",
      "Тон общения и языки",
    ],
    requirements: ["SCR-BUSINESS", "FR-101", "FR-106"],
  },
  {
    slug: "catalog",
    href: "/catalog",
    title: "Товары и услуги",
    description: "Каталог с ценами, наличием и маржой",
    icon: Package,
    audience: "все, менять — владелец",
    roles: everyone,
    stage: "Х",
    scope: ["Загрузка каталога из Excel или CSV", "Список товаров с ценой, наличием и маржой"],
    requirements: ["SCR-CATALOG", "FR-102", "FR-103"],
  },
  {
    slug: "knowledge",
    href: "/knowledge",
    title: "База знаний",
    description: "Частые вопросы и акции, по которым отвечает агент",
    icon: BookOpen,
    audience: "все, менять — владелец",
    roles: everyone,
    stage: "Х",
    scope: ["Частые вопросы и ответы на русском и казахском", "Акции со сроками: агент упоминает только идущие"],
    requirements: ["SCR-KNOWLEDGE", "FR-104", "AI-7.4"],
  },
  {
    slug: "settings",
    href: "/settings",
    title: "Настройки",
    description: "Каналы, инструкции, самостоятельность агента и лимиты",
    icon: Settings,
    audience: "владелец",
    roles: ownerOnly,
    stage: "1",
    scope: [
      "Подключение каналов: Telegram, WhatsApp — в разработке",
      "Инструкции продаж и кризиса с версиями",
      "Этап самостоятельности агента",
      "Лимиты расходов и параметры правил решений",
    ],
    requirements: ["SCR-14", "API-CHANNELS", "API-PLAYBOOKS", "HR-5.2.3", "NFR-12"],
  },
  {
    slug: "team",
    href: "/team",
    title: "Пользователи",
    description: "Команда бизнеса: роли, приглашения по ссылке и аккаунты с временным паролем",
    icon: Users,
    audience: "владелец",
    roles: ownerOnly,
    stage: "Х",
    scope: [
      "Список команды с ролью и удалением",
      "Приглашение по одноразовой ссылке",
      "Аккаунт с временным паролем, который сотрудник меняет при первом входе",
    ],
    requirements: ["SCR-14", "ROLE-01", "API-BUSINESS"],
  },
  {
    slug: "journal",
    href: "/journal",
    title: "Журнал и расходы",
    description: "Кто что сделал, что предложил ИИ и сколько потрачено",
    icon: ScrollText,
    audience: "владелец, маркетолог; журнал — только просмотр",
    roles: ownerAndMarketer,
    stage: "1",
    scope: ["Расходы на публикации и кампании", "Запросы к ИИ и отправленные сообщения", "Журнал действий людей и агента"],
    requirements: ["SCR-15", "NFR-11", "NFR-12"],
  },
] as const satisfies readonly ModuleDef[];

export type ModuleSlug = (typeof modules)[number]["slug"];

export const navGroups: NavGroup[] = [
  { title: "Работа", slugs: ["home", "inbox", "crm", "review"] },
  { title: "Аналитика", slugs: ["tools", "reports", "competitors"] },
  { title: "Маркетинг", slugs: ["content", "assistant"] },
  { title: "Риски", slugs: ["crisis"] },
  { title: "Бизнес", slugs: ["business", "catalog", "knowledge"] },
  { title: "Система", slugs: ["settings", "team", "journal"] },
];

/** Инструменты в каталоге раздела «Инструменты» */
export const toolSlugs: ModuleSlug[] = [
  "tools-sales",
  "tools-market",
  "competitors",
  "tools-segments",
  "tools-unit-economics",
];

export function getModule(slug: ModuleSlug): ModuleDef {
  const found = modules.find((m) => m.slug === slug);
  if (!found) throw new Error(`Модуль ${slug} не найден в реестре`);
  return found;
}

export function moduleMetadata(slug: ModuleSlug) {
  const m = getModule(slug);
  return { title: `${m.title} · Bagdar`, description: m.description };
}

export function canSee(module: ModuleDef, role: Role): boolean {
  return module.roles.includes(role);
}

export function findModuleByPath(pathname: string): ModuleDef | undefined {
  return [...modules]
    .filter((m) => (m.href === "/" ? pathname === "/" : pathname === m.href || pathname.startsWith(`${m.href}/`)))
    .sort((a, b) => b.href.length - a.href.length)[0];
}
