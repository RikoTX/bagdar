import type { ComponentProps } from "react";
import { cn } from "@/lib/cn";

/**
 * cloud    — светлая карточка продукта или процесса
 * graphite — тёмная карточка: код, детали реализации
 * paper    — белый технический лист с тонкой линией
 */
export type CardVariant = "cloud" | "graphite" | "paper";

const variants: Record<CardVariant, string> = {
  cloud: "bg-cloud text-ink shadow-card-cloud",
  graphite: "bg-graphite text-paper shadow-card-graphite",
  paper: "bg-paper text-ink border border-steel shadow-card-white",
};

type CardProps = ComponentProps<"div"> & {
  variant?: CardVariant;
  /** card — 16px по умолчанию; none — содержимое встык к краям */
  padding?: "card" | "none";
};

export function Card({ variant = "paper", padding = "card", className, ...props }: CardProps) {
  return (
    <div
      className={cn("rounded-2xl", variants[variant], padding === "card" && "p-16", className)}
      {...props}
    />
  );
}
