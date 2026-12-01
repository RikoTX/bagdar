import type { ReactNode } from "react";

/** Полоса объявления над навигацией. Одна строка, без скруглений. */
export function AnnouncementStrip({ children }: { children: ReactNode }) {
  return (
    <div className="w-full bg-lime-notice py-8 px-16 text-center text-body text-ink/80">
      {children}
    </div>
  );
}
