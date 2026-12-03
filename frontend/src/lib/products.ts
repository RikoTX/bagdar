import { ApiError } from "@/lib/api";

/** Товар каталога (FR-102). Маржа считается сервером */
export type Product = {
  id: string;
  name: string;
  variant: string | null;
  price: number;
  directCost: number;
  margin: number;
  marginPercent: number | null;
  inStock: boolean;
  description: string | null;
  updatedAt: string;
};

/** Тело POST и PUT /products. Суммы — в целых тенге */
export type ProductBody = {
  name: string;
  variant: string | null;
  price: number;
  directCost: number;
  inStock: boolean;
  description: string | null;
};

/** Сумма из поля: «12 500», «12500». null — пусто, NaN — не целое неотрицательное число */
export function parseTenge(value: string): number | null {
  const trimmed = value.replace(/[\s₸]/g, "");
  if (trimmed === "") return null;
  return /^\d+$/.test(trimmed) ? Number(trimmed) : Number.NaN;
}

export function productErrorText(e: unknown, fallback: string): string[] {
  if (e instanceof ApiError) {
    if (e.code === "validation_failed") return Object.values(e.errors).flat();
    if (e.code === "forbidden_role") return ["Менять каталог может только владелец"];
    if (e.status === 404) return ["Товар не найден: возможно, его уже убрали из каталога"];
  }
  return [fallback];
}
