"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { getModule, navGroups } from "@/config/modules";
import { cn } from "@/lib/cn";

function isActive(pathname: string, href: string) {
  return href === "/" ? pathname === "/" : pathname === href || pathname.startsWith(`${href}/`);
}

export function SidebarNav({ onNavigate }: { onNavigate?: () => void }) {
  const pathname = usePathname();

  return (
    <nav aria-label="Разделы" className="flex flex-col gap-24 px-12 py-16">
      {navGroups.map((group) => (
        <div key={group.title} className="flex flex-col gap-8">
          <p className="px-8 text-small text-slate">{group.title}</p>
          <ul className="flex flex-col gap-2">
            {group.slugs.map((slug) => {
              const m = getModule(slug as Parameters<typeof getModule>[0]);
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
                    <span
                      className={cn(
                        "flex size-24 shrink-0 items-center justify-center rounded-md",
                        active && "bg-aqua-relay text-ink",
                      )}
                    >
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
