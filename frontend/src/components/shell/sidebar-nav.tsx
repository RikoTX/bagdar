"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { canSee, getModule, navGroups, type ModuleSlug } from "@/config/modules";
import { cn } from "@/lib/cn";
import { useSession } from "@/lib/session";

function isActive(pathname: string, href: string) {
  return href === "/" ? pathname === "/" : pathname === href || pathname.startsWith(`${href}/`);
}

/** Меню разделов. Показывает только экраны, доступные роли пользователя (раздел 12). */
export function SidebarNav({ onNavigate }: { onNavigate?: () => void }) {
  const pathname = usePathname();
  const { session } = useSession();

  if (session.kind !== "user") {
    return null;
  }

  const role = session.me.role;
  const groups = navGroups
    .map((group) => ({
      title: group.title,
      modules: group.slugs.map((slug) => getModule(slug as ModuleSlug)).filter((m) => canSee(m, role)),
    }))
    .filter((group) => group.modules.length > 0);

  return (
    <nav aria-label="Разделы" className="flex flex-col gap-24 px-12 py-16">
      {groups.map((group) => (
        <div key={group.title} className="flex flex-col gap-8">
          <p className="px-8 text-small text-slate">{group.title}</p>
          <ul className="flex flex-col gap-2">
            {group.modules.map((m) => {
              const active = isActive(pathname, m.href);
              const Icon = m.icon;
              return (
                <li key={m.slug}>
                  <Link
                    href={m.href}
                    onClick={onNavigate}
                    aria-current={active ? "page" : undefined}
                    className={cn(
                      "flex h-32 items-center gap-8 rounded-lg px-4 text-nav transition-colors duration-150 ease-standard",
                      active ? "bg-cloud text-ink" : "text-slate hover:bg-cloud hover:text-ink",
                    )}
                  >
                    <span className="flex size-24 shrink-0 items-center justify-center">
                      <Icon size={16} strokeWidth={1.5} aria-hidden />
                    </span>
                    {m.title}
                  </Link>
                </li>
              );
            })}
          </ul>
        </div>
      ))}
    </nav>
  );
}
