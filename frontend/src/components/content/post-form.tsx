"use client";

import { useEffect, useState, type FormEvent } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, InputField, SelectField, Text, TextAreaField } from "@/components/ui";
import { apiGet } from "@/lib/api";
import {
  contentErrorText,
  formatLabel,
  goalLabel,
  hasCodeWord,
  postFormats,
  postGoals,
  type Post,
  type PostBody,
  type PostFormat,
  type PostGoal,
} from "@/lib/content";

type Product = { id: string; name: string; variant: string | null };

type PostFormProps = {
  /** Правка карточки или null — новая карточка на дату defaultDate */
  post: Post | null;
  defaultDate: string;
  submitLabel: string;
  onSubmit: (body: PostBody) => Promise<unknown>;
  onDone: () => void;
  onCancel: () => void;
};

/** Поля карточки публикации (FR-1102). Кодовое слово сервер проверяет на уникальность в бизнесе */
export function PostForm({ post, defaultDate, submitLabel, onSubmit, onDone, onCancel }: PostFormProps) {
  const [publishOn, setPublishOn] = useState(post?.publishOn ?? defaultDate);
  const [format, setFormat] = useState<PostFormat | "">(post?.format ?? "");
  const [goal, setGoal] = useState<PostGoal | "">(post?.goal ?? "");
  const [topic, setTopic] = useState(post?.topic ?? "");
  const [segment, setSegment] = useState(post?.segment ?? "");
  const [offer, setOffer] = useState(post?.offer ?? "");
  const [codeWord, setCodeWord] = useState(post?.codeWord ?? "");
  const [productId, setProductId] = useState(post?.productId ?? "");
  const [text, setText] = useState(post?.finalText ?? post?.aiDraft ?? "");
  const [products, setProducts] = useState<Product[] | null>(null);
  const [productsFailed, setProductsFailed] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);
  const [pending, setPending] = useState(false);

  useEffect(() => {
    let active = true;
    apiGet<Product[]>("/api/v1/products")
      .then((data) => {
        if (active) setProducts(data);
      })
      .catch(() => {
        if (active) setProductsFailed(true);
      });
    return () => {
      active = false;
    };
  }, []);

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!format || !goal) {
      setErrors(["Выберите формат и цель"]);
      return;
    }
    setPending(true);
    setErrors([]);
    try {
      // Текст ИИ без правок не сохраняем как текст человека: черновик и итог хранятся отдельно
      const human = text.trim() && text !== post?.aiDraft ? text : (post?.finalText ?? null);
      await onSubmit({
        publishOn,
        format,
        goal,
        topic,
        segment: segment.trim() || null,
        offer: offer.trim() || null,
        codeWord,
        productId: productId || null,
        repeatOfPostId: post?.repeatOfPostId ?? null,
        finalText: text.trim() ? human : null,
      });
      onDone();
    } catch (err) {
      setErrors(contentErrorText(err, "Не удалось сохранить карточку"));
      setPending(false);
    }
  }

  const missingCode = text.trim() !== "" && codeWord.trim() !== "" && !hasCodeWord(text, codeWord.trim());

  return (
    <form onSubmit={(e) => void submit(e)} className="flex flex-col gap-16">
      <div className="grid gap-12 sm:grid-cols-2 lg:grid-cols-4">
        <InputField label="Дата публикации" type="date" required value={publishOn} onChange={(e) => setPublishOn(e.target.value)} />
        <SelectField label="Формат" required value={format} onChange={(e) => setFormat(e.target.value as PostFormat)}>
          <option value="">Выберите</option>
          {postFormats.map((f) => (
            <option key={f} value={f}>
              {formatLabel[f]}
            </option>
          ))}
        </SelectField>
        <SelectField label="Цель" required value={goal} onChange={(e) => setGoal(e.target.value as PostGoal)}>
          <option value="">Выберите</option>
          {postGoals.map((g) => (
            <option key={g} value={g}>
              {goalLabel[g]}
            </option>
          ))}
        </SelectField>
        <InputField
          label="Кодовое слово"
          required
          hint="Одно слово: клиент пишет его в директ, и заявка связывается с публикацией"
          value={codeWord}
          onChange={(e) => setCodeWord(e.target.value)}
        />
      </div>
      <InputField label="Тема" required maxLength={300} value={topic} onChange={(e) => setTopic(e.target.value)} />
      <div className="grid gap-12 sm:grid-cols-3">
        <InputField label="Сегмент: кому адресована" maxLength={300} value={segment} onChange={(e) => setSegment(e.target.value)} />
        <InputField label="Оффер: что предлагаем" maxLength={300} value={offer} onChange={(e) => setOffer(e.target.value)} />
        <SelectField
          label="Товар"
          hint={
            productsFailed
              ? "Не удалось загрузить каталог"
              : products?.length === 0
                ? "Каталог пуст: прибыль посчитается по средней марже"
                : undefined
          }
          value={productId}
          onChange={(e) => setProductId(e.target.value)}
        >
          <option value="">{products === null && !productsFailed ? "Загружаем каталог" : "Не выбран"}</option>
          {post?.productId && post.productName && !products?.some((p) => p.id === post.productId) && (
            <option value={post.productId}>{post.productName}</option>
          )}
          {products?.map((p) => (
            <option key={p.id} value={p.id}>
              {p.variant ? `${p.name}, ${p.variant}` : p.name}
            </option>
          ))}
        </SelectField>
      </div>
      <TextAreaField
        label="Текст и сценарий"
        rows={8}
        maxLength={4000}
        hint={
          post?.aiDraft
            ? "Здесь черновик ИИ — поправьте его. Черновик ИИ и ваш текст хранятся отдельно"
            : "Можно оставить пустым и попросить черновик у ИИ"
        }
        value={text}
        onChange={(e) => setText(e.target.value)}
      />
      {missingCode && (
        <Text variant="small" tone="danger">
          В тексте нет кодового слова — заявки не свяжутся с публикацией
        </Text>
      )}
      {post?.status === "approved" && (
        <Text variant="small" tone="slate">
          Карточка утверждена. После сохранения правок её нужно утвердить заново
        </Text>
      )}
      <div className="flex flex-wrap gap-8">
        <Button variant="aqua" type="submit" disabled={pending}>
          {pending ? "Сохраняем" : submitLabel}
        </Button>
        <Button variant="graphite" type="button" disabled={pending} onClick={onCancel}>
          Отменить
        </Button>
      </div>
      <FormErrors messages={errors} />
    </form>
  );
}
