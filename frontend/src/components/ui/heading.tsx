import type { ReactNode } from "react";
import { cn } from "@/lib/cn";

/**
 * hero            — главный заголовок страницы, 80px
 * section         — заголовок раздела, 56px
 * section-inverse — заголовок раздела на тёмной полосе, 56px
 * feature         — заголовок блока, 32px
 */
export type HeadingLevel = "hero" | "section" | "section-inverse" | "feature";

const levels: Record<HeadingLevel, string> = {
  hero: "font-display text-display-hero text-ink",
  section: "font-display text-display-section text-ink",
  "section-inverse": "font-display text-display-section-inverse text-paper",
  feature: "font-display text-feature-heading text-ink",
};

const defaultTag: Record<HeadingLevel, "h1" | "h2" | "h3"> = {
  hero: "h1",
  section: "h2",
  "section-inverse": "h2",
  feature: "h3",
};

type HeadingProps = {
  level: HeadingLevel;
  as?: "h1" | "h2" | "h3" | "h4";
  className?: string;
  children: ReactNode;
};

export function Heading({ level, as, className, children }: HeadingProps) {
  const Tag = as ?? defaultTag[level];
  return <Tag className={cn(levels[level], className)}>{children}</Tag>;
}
