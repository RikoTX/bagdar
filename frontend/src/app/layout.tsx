import type { Metadata } from "next";
import { IBM_Plex_Mono, Inter, Inter_Tight, JetBrains_Mono } from "next/font/google";
import "./globals.css";

// Шрифты подключаются только здесь. Роли и замены описаны в DESIGN.md.

// Интерфейс: навигация, кнопки, подписи, основной текст
const inter = Inter({
  variable: "--font-inter",
  subsets: ["latin", "cyrillic", "cyrillic-ext"],
  weight: ["400", "500", "600"],
});

// Заголовки (замена Neo Grotesk Medium с поддержкой кириллицы)
const displayGrotesk = Inter_Tight({
  variable: "--font-display-grotesk",
  subsets: ["latin", "cyrillic", "cyrillic-ext"],
  weight: ["400", "500"],
});

// Технические подписи и метаданные (замена Chivo Mono)
const plexMono = IBM_Plex_Mono({
  variable: "--font-plex-mono",
  subsets: ["latin", "cyrillic", "cyrillic-ext"],
  weight: ["400"],
});

// Код и мелкие аннотации к схемам (замена Kode Mono)
const jetbrainsMono = JetBrains_Mono({
  variable: "--font-jetbrains-mono",
  subsets: ["latin", "cyrillic", "cyrillic-ext"],
  weight: ["400", "600"],
});

export const metadata: Metadata = {
  title: "Bagdar",
};

export default function RootLayout({ children }: LayoutProps<"/">) {
  return (
    <html
      lang="ru"
      className={`${inter.variable} ${displayGrotesk.variable} ${plexMono.variable} ${jetbrainsMono.variable} h-full antialiased`}
    >
      <body className="flex min-h-full flex-col">{children}</body>
    </html>
  );
}
