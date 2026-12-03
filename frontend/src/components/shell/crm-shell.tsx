"use client";

import Link from "next/link";
import { useState, type ReactNode } from "react";
import { Menu, X } from "lucide-react";
import { cn } from "@/lib/cn";
import { ApiStatus } from "@/components/api-status";
import { SessionProvider } from "@/lib/session";
import { HandoffNotices } from "./handoff-notices";
import { RoleGuard } from "./role-guard";
import { SidebarNav } from "./sidebar-nav";
import { UserMenu } from "./user-menu";

function Wordmark() {
  return (
    <Link href="/" className="flex items-center gap-8 font-display text-feature-heading text-ink">
      <span className="size-12 rounded-md bg-ink" aria-hidden />
      Bagdar
    </Link>
  );
}

export function CrmShell({ children }: { children: ReactNode }) {
  const [menuOpen, setMenuOpen] = useState(false);
  const close = () => setMenuOpen(false);

  return (
    <SessionProvider>
      <div className="flex min-h-full flex-1">
        {/* Затемнение под мобильным меню */}
        {menuOpen && (
          <button
            type="button"
            aria-label="Закрыть меню"
            onClick={close}
            className="fixed inset-0 z-30 bg-ink/40 lg:hidden"
          />
        )}

        {/* Боковое меню */}
        <aside
          className={cn(
            "fixed inset-y-0 left-0 z-40 flex w-3xs flex-col border-r border-steel bg-paper transition-transform duration-300 ease-standard",
            "lg:sticky lg:top-0 lg:h-screen lg:translate-x-0",
            menuOpen ? "translate-x-0" : "-translate-x-full",
          )}
        >
          <div className="flex h-56 shrink-0 items-center justify-between border-b border-steel px-16">
            <Wordmark />
            <button
              type="button"
              aria-label="Закрыть меню"
              onClick={close}
              className="flex size-32 items-center justify-center rounded-lg text-slate hover:bg-cloud hover:text-ink lg:hidden"
            >
              <X size={16} strokeWidth={1.5} aria-hidden />
            </button>
          </div>
          <div className="flex-1 overflow-y-auto">
            <SidebarNav onNavigate={close} />
          </div>
        </aside>

        {/* Основная колонка */}
        <div className="flex min-w-0 flex-1 flex-col">
          <header className="sticky top-0 z-20 flex h-56 shrink-0 items-center gap-16 border-b border-steel bg-paper px-16 lg:px-32">
            <button
              type="button"
              aria-label="Открыть меню"
              aria-expanded={menuOpen}
              onClick={() => setMenuOpen(true)}
              className="flex size-32 items-center justify-center rounded-lg text-slate hover:bg-cloud hover:text-ink lg:hidden"
            >
              <Menu size={16} strokeWidth={1.5} aria-hidden />
            </button>
            <div className="lg:hidden">
              <Wordmark />
            </div>
            <div className="ml-auto flex items-center gap-16">
              <UserMenu />
            </div>
          </header>

          <main className="flex w-full max-w-7xl flex-1 flex-col px-16 py-32 lg:px-32">
            <RoleGuard>{children}</RoleGuard>
          </main>

          <footer className="flex flex-col gap-8 border-t border-steel px-16 py-16 sm:flex-row sm:items-center lg:px-32">
            <p className="text-small text-slate">Bagdar · маркетинговый ИИ-агент для малого и среднего бизнеса Казахстана</p>
            <div className="sm:ml-auto">
              <ApiStatus />
            </div>
          </footer>
        </div>
      </div>
      <HandoffNotices />
    </SessionProvider>
  );
}
