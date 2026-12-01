import type { ReactNode } from "react";
import { cn } from "@/lib/cn";

export type TextVariant =
  | "body"
  | "body-compact"
  | "body-large"
  | "small"
  | "nav"
  | "technical"
  | "code"
  | "annotation"
  | "testimonial";

/** ink — основной; charcoal — акцентный текст; slate — вспомогательный; paper — на тёмном фоне */
export type TextTone = "ink" | "charcoal" | "slate" | "paper" | "danger";

const variants: Record<TextVariant, string> = {
  body: "font-sans text-body",
  "body-compact": "font-sans text-body-compact",
  "body-large": "font-sans text-body-large",
  small: "font-sans text-small",
  nav: "font-sans text-nav",
  technical: "font-mono text-technical-label",
  code: "font-code text-code",
  annotation: "font-code text-annotation",
  testimonial: "font-sans text-testimonial",
};

const tones: Record<TextTone, string> = {
  ink: "text-ink",
  charcoal: "text-charcoal",
  slate: "text-slate",
  paper: "text-paper",
  danger: "text-danger",
};

type TextProps = {
  variant?: TextVariant;
  tone?: TextTone;
  as?: "p" | "span" | "div" | "code" | "label";
  className?: string;
  children: ReactNode;
};

export function Text({ variant = "body", tone = "ink", as = "p", className, children }: TextProps) {
  const Tag = as;
  return <Tag className={cn(variants[variant], tones[tone], className)}>{children}</Tag>;
}
