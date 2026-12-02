import { defineConfig, globalIgnores } from "eslint/config";
import nextVitals from "eslint-config-next/core-web-vitals";
import nextTs from "eslint-config-next/typescript";

// Регулярки для запрета обхода дизайн-системы (см. DESIGN.md)
const ARBITRARY_VALUE = "/(^|[\\s:])-?[a-z][a-z0-9-]*-\\[[^\\]]+\\]/"; // p-[13px], bg-[#fff], text-[18px]
const ARBITRARY_PROPERTY = "/(^|[\\s:])\\[[a-z-]+:[^\\]]+\\]/"; // [mask-type:luminance]
const HEX_COLOR = "/#[0-9a-fA-F]{3,8}\\b/";
const COLOR_FUNCTION = "/\\b(rgba?|hsla?|oklch|oklab)\\(/";

const designMessage =
  "Только токены из src/app/globals.css. Нужен новый токен — добавьте его в @theme и опишите в DESIGN.md.";

const designSystemRestrictions = [
  ...[ARBITRARY_VALUE, ARBITRARY_PROPERTY].flatMap((re) => [
    { selector: `Literal[value=${re}]`, message: `Произвольные значения Tailwind запрещены. ${designMessage}` },
    { selector: `TemplateElement[value.raw=${re}]`, message: `Произвольные значения Tailwind запрещены. ${designMessage}` },
  ]),
  ...[HEX_COLOR, COLOR_FUNCTION].flatMap((re) => [
    { selector: `Literal[value=${re}]`, message: `Цвета в коде запрещены. ${designMessage}` },
    { selector: `TemplateElement[value.raw=${re}]`, message: `Цвета в коде запрещены. ${designMessage}` },
  ]),
];

const mockImportRestrictions = {
  paths: [
    { name: "@faker-js/faker", message: "Фейковые данные запрещены. Данные приходят только из API." },
    { name: "faker", message: "Фейковые данные запрещены. Данные приходят только из API." },
    { name: "msw", message: "Моки API запрещены в коде приложения." },
    { name: "next/font/google", message: "Шрифты подключаются только в src/app/layout.tsx." },
    { name: "next/font/local", message: "Шрифты подключаются только в src/app/layout.tsx." },
  ],
  patterns: [
    {
      group: ["**/mock", "**/mock/**", "**/mocks", "**/mocks/**", "**/__mocks__/**", "**/*.mock", "**/*-mock"],
      message: "Моки запрещены. Данные приходят только из API.",
    },
    {
      group: ["**/fake", "**/fake/**", "**/fakes/**", "**/fixtures/**", "**/stub", "**/stubs/**", "**/dummy*", "**/sample-data*"],
      message: "Фейковые и зашитые данные запрещены. Данные приходят только из API.",
    },
  ],
};

const eslintConfig = defineConfig([
  ...nextVitals,
  ...nextTs,
  {
    files: ["src/**/*.{ts,tsx}"],
    rules: {
      "no-restricted-syntax": ["error", ...designSystemRestrictions],
      "no-restricted-imports": ["error", mockImportRestrictions],
      "react/forbid-dom-props": ["error", { forbid: ["style"] }],
      "react/forbid-component-props": ["error", { forbid: ["style"] }],
    },
  },
  {
    // Единственное место, где подключаются шрифты
    files: ["src/app/layout.tsx"],
    rules: {
      "no-restricted-imports": [
        "error",
        {
          ...mockImportRestrictions,
          paths: mockImportRestrictions.paths.filter((p) => !p.name.startsWith("next/font")),
        },
      ],
    },
  },
  // Override default ignores of eslint-config-next.
  globalIgnores([
    // Default ignores of eslint-config-next:
    ".next/**",
    "out/**",
    "build/**",
    "next-env.d.ts",
    // Вендорный код графиков bklit (реестр bklit.com): не правим, кроме перевода классов на токены.
    // Цвета берёт из --chart-* в src/app/globals.css.
    "src/components/charts/**",
    "src/components/shimmering-text.tsx",
    "src/lib/utils.ts",
  ]),
]);

export default eslintConfig;
