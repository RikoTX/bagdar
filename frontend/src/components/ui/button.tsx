import Link from "next/link";
import type { ComponentProps } from "react";
import { cn } from "@/lib/cn";

/**
 * aqua        — основное действие (конверсия) на светлом фоне
 * graphite    — компактная кнопка в шапке и служебные действия
 * translucent — второстепенная кнопка на тёмном фоне (ink / graphite)
 * volt        — только для документации и разработчиков, не для продаж
 */
export type ButtonVariant = "aqua" | "graphite" | "translucent" | "volt";

const base =
  "inline-flex items-center justify-center gap-8 text-button-label whitespace-nowrap " +
  "transition duration-150 ease-standard " +
  "active:scale-98 disabled:pointer-events-none disabled:opacity-50";

const variants: Record<ButtonVariant, string> = {
  aqua: "rounded-2xl bg-aqua-relay text-ink py-12 pr-16 pl-22 hover:bg-aqua-relay/80",
  graphite: "rounded-xl bg-graphite text-paper shadow-subtle py-8 px-16 hover:bg-ink",
  translucent: "rounded-2xl bg-paper/10 text-paper shadow-subtle py-12 px-22 hover:bg-paper/20",
  volt: "rounded-xl bg-volt-lime text-ink py-8 px-16 hover:bg-volt-lime/80",
};

export function buttonClasses(variant: ButtonVariant = "graphite", className?: string) {
  return cn(base, variants[variant], className);
}

type ButtonProps = ComponentProps<"button"> & { variant?: ButtonVariant };

export function Button({ variant = "graphite", className, type = "button", ...props }: ButtonProps) {
  return <button type={type} className={buttonClasses(variant, className)} {...props} />;
}

type ButtonLinkProps = ComponentProps<typeof Link> & { variant?: ButtonVariant };

export function ButtonLink({ variant = "graphite", className, ...props }: ButtonLinkProps) {
  return <Link className={buttonClasses(variant, className)} {...props} />;
}
