"use client";

import { useState, type FormEvent } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, InputField, Text, TextAreaField } from "@/components/ui";
import { apiPost, apiPut } from "@/lib/api";
import { parseTenge, productErrorText, type Product, type ProductBody } from "@/lib/products";

const money = new Intl.NumberFormat("ru-RU");

/** Добавление или правка товара вручную (FR-102, FR-103). Маржу считает сервер, здесь только подсказка по введённым числам */
export function ProductForm({ product, onDone, onCancel }: { product?: Product; onDone: () => void; onCancel: () => void }) {
  const [name, setName] = useState(product?.name ?? "");
  const [variant, setVariant] = useState(product?.variant ?? "");
  const [price, setPrice] = useState(product ? String(product.price) : "");
  const [cost, setCost] = useState(product ? String(product.directCost) : "");
  const [inStock, setInStock] = useState(product?.inStock ?? true);
  const [description, setDescription] = useState(product?.description ?? "");
  const [errors, setErrors] = useState<string[]>([]);
  const [pending, setPending] = useState(false);

  const priceValue = parseTenge(price);
  const costValue = parseTenge(cost);
  const priceBad = price.trim() !== "" && Number.isNaN(priceValue);
  const costBad = cost.trim() !== "" && Number.isNaN(costValue);

  async function submit(e: FormEvent) {
    e.preventDefault();
    const problems = [
      !name.trim() && "Укажите название",
      (priceValue === null || Number.isNaN(priceValue)) && "Цена — целое число тенге, без минуса",
      costBad && "Себестоимость — целое число тенге, без минуса",
    ].filter((x): x is string => typeof x === "string");
    if (problems.length > 0) {
      setErrors(problems);
      return;
    }

    const body: ProductBody = {
      name: name.trim(),
      variant: variant.trim() || null,
      price: priceValue ?? 0,
      directCost: costValue ?? 0,
      inStock,
      description: description.trim() || null,
    };
    setPending(true);
    setErrors([]);
    try {
      if (product) await apiPut<Product>(`/api/v1/products/${product.id}`, body);
      else await apiPost<Product>("/api/v1/products", body);
      onDone();
    } catch (err) {
      setErrors(productErrorText(err, "Не удалось сохранить товар. Проверьте, что сервер запущен"));
      setPending(false);
    }
  }

  return (
    <form onSubmit={(e) => void submit(e)} className="flex flex-col gap-16">
      <Text variant="body-large">{product ? `Изменить «${product.name}»` : "Новый товар"}</Text>
      <div className="grid gap-12 sm:grid-cols-2">
        <InputField label="Название" required maxLength={200} value={name} onChange={(e) => setName(e.target.value)} />
        <InputField
          label="Вариант"
          hint="Размер, цвет, объём — если у товара их несколько"
          maxLength={200}
          value={variant}
          onChange={(e) => setVariant(e.target.value)}
        />
      </div>
      <div className="grid gap-12 sm:grid-cols-2">
        <InputField
          label="Цена, ₸"
          required
          inputMode="numeric"
          aria-invalid={priceBad}
          value={price}
          onChange={(e) => setPrice(e.target.value)}
        />
        <InputField
          label="Себестоимость, ₸"
          hint="Прямые затраты на единицу: закупка, упаковка. Маржу посчитает сервер"
          inputMode="numeric"
          aria-invalid={costBad}
          value={cost}
          onChange={(e) => setCost(e.target.value)}
        />
      </div>
      {priceValue !== null && !Number.isNaN(priceValue) && costValue !== null && !Number.isNaN(costValue) && costValue > priceValue && (
        <Text variant="small" tone="danger">
          Себестоимость {money.format(costValue)} ₸ выше цены — маржа будет отрицательной
        </Text>
      )}
      <label className="flex items-center gap-8 text-body text-ink">
        <input type="checkbox" className="size-16 accent-ink" checked={inStock} onChange={(e) => setInStock(e.target.checked)} />
        Есть в наличии
      </label>
      <TextAreaField
        label="Описание"
        hint="Его видит агент, когда отвечает клиентам"
        rows={3}
        maxLength={2000}
        value={description}
        onChange={(e) => setDescription(e.target.value)}
      />
      <div className="flex flex-wrap gap-8">
        <Button variant="aqua" type="submit" disabled={pending}>
          {pending ? "Сохраняем" : product ? "Сохранить" : "Добавить"}
        </Button>
        <Button variant="graphite" type="button" disabled={pending} onClick={onCancel}>
          Отменить
        </Button>
      </div>
      <FormErrors messages={errors} />
    </form>
  );
}
