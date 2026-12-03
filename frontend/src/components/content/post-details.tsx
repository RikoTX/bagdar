"use client";

import { useState } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { Button, Card, InputField, Text } from "@/components/ui";
import { apiDelete, apiPost, apiPut } from "@/lib/api";
import { cn } from "@/lib/cn";
import {
  contentErrorText,
  formatDay,
  formatLabel,
  goalLabel,
  hasCodeWord,
  postText,
  statusLabel,
  type Post,
  type PostAiResult,
} from "@/lib/content";
import { formatMoney, formatNumber } from "@/lib/sales";
import { PostForm } from "./post-form";

type PostDetailsProps = {
  post: Post;
  onChange: (post: Post) => void;
  onRemoved: () => void;
  onClose: () => void;
};

/**
 * Карточка публикации (FR-1101–FR-1104): поля, черновик ИИ отдельно от текста человека, утверждение,
 * ссылка после ручной публикации. Пока карточка не утверждена, она помечена «Черновик»
 */
export function PostDetails({ post, onChange, onRemoved, onClose }: PostDetailsProps) {
  const [editing, setEditing] = useState(false);
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);
  const [aiNote, setAiNote] = useState<string | null>(null);
  const [link, setLink] = useState(post.link ?? "");
  const [confirmDelete, setConfirmDelete] = useState(false);

  const text = postText(post);
  const confirmed = post.status === "approved" || post.status === "published";
  const locked = post.status === "published";

  async function run(action: () => Promise<void>, fallback: string) {
    setPending(true);
    setErrors([]);
    setAiNote(null);
    try {
      await action();
    } catch (e) {
      setErrors(contentErrorText(e, fallback));
    } finally {
      setPending(false);
    }
  }

  const approveBlocked = confirmed ? null : text === null ? "Утвердить можно, когда есть текст: напишите его или попросите черновик у ИИ" : null;
  const aiBlocked = confirmed ? "ИИ переписывает только неутверждённую карточку. Чтобы получить новый черновик, сначала измените карточку" : null;

  if (editing) {
    return (
      <Card variant="paper" className="flex flex-col gap-16">
        <Text variant="body-large">Правка карточки</Text>
        <PostForm
          post={post}
          defaultDate={post.publishOn}
          submitLabel="Сохранить"
          onSubmit={async (body) => onChange(await apiPut<Post>(`/api/v1/posts/${post.id}`, body))}
          onDone={() => setEditing(false)}
          onCancel={() => setEditing(false)}
        />
      </Card>
    );
  }

  return (
    <Card variant="paper" className={cn("flex flex-col gap-16", !confirmed && "border-dashed border-slate")}>
      <div className="flex flex-wrap items-start justify-between gap-8">
        <div className="flex flex-col gap-4">
          <div className="flex flex-wrap items-center gap-8">
            {!confirmed && <span className="rounded-md bg-cloud px-8 py-2 font-mono text-annotation text-charcoal">Черновик</span>}
            <span className="rounded-md border border-steel px-8 py-2 text-small text-charcoal">{statusLabel[post.status]}</span>
            {post.isAiGenerated && <span className="text-small text-slate">предложил ИИ</span>}
          </div>
          <Text variant="body-large">{post.topic}</Text>
          <Text variant="small" tone="slate">
            {formatDay(post.publishOn)} · {formatLabel[post.format]} · цель: {goalLabel[post.goal]}
          </Text>
        </div>
        <Button variant="graphite" onClick={onClose}>
          Закрыть
        </Button>
      </div>

      <dl className="grid gap-12 sm:grid-cols-2 lg:grid-cols-4">
        <Field label="Кодовое слово" value={post.codeWord} mono />
        <Field label="Сегмент" value={post.segment ?? "не указан"} />
        <Field label="Оффер" value={post.offer ?? "не указан"} />
        <Field label="Товар" value={post.productName ?? "не выбран"} />
      </dl>

      <div className="grid gap-12 lg:grid-cols-2">
        <div className="flex flex-col gap-8">
          <Text variant="small" tone="slate">
            Черновик ИИ
          </Text>
          {post.aiDraft ? (
            <div className="rounded-lg border border-dashed border-slate bg-cloud p-12">
              <Text className="whitespace-pre-line">{post.aiDraft}</Text>
            </div>
          ) : (
            <Text variant="small" tone="slate">
              ИИ ещё не писал текст для этой карточки
            </Text>
          )}
        </div>
        <div className="flex flex-col gap-8">
          <Text variant="small" tone="slate">
            {confirmed ? `Утверждённый текст${post.approvedByName ? ` · утвердил ${post.approvedByName}` : ""}` : "Текст человека"}
          </Text>
          {post.finalText ? (
            <div className={cn("rounded-lg border p-12", confirmed ? "border-steel" : "border-dashed border-slate")}>
              <Text className="whitespace-pre-line">{post.finalText}</Text>
            </div>
          ) : (
            <Text variant="small" tone="slate">
              {post.aiDraft ? "Правок нет: при утверждении итогом станет черновик ИИ" : "Текста пока нет"}
            </Text>
          )}
        </div>
      </div>
      {text && !hasCodeWord(text, post.codeWord) && (
        <Text variant="small" tone="danger">
          В тексте нет кодового слова {post.codeWord} — заявки не свяжутся с публикацией
        </Text>
      )}

      {!locked && (
        <div className="flex flex-col gap-8">
          <div className="flex flex-wrap gap-8">
            {!confirmed && (
              <Button
                variant="aqua"
                disabled={pending || approveBlocked !== null}
                onClick={() => void run(async () => onChange(await apiPost<Post>(`/api/v1/posts/${post.id}/approve`)), "Не удалось утвердить")}
              >
                Утвердить
              </Button>
            )}
            <Button variant="graphite" disabled={pending} onClick={() => setEditing(true)}>
              Изменить
            </Button>
            <Button
              variant="graphite"
              disabled={pending || aiBlocked !== null}
              onClick={() =>
                void run(async () => {
                  const result = await apiPost<PostAiResult>(`/api/v1/posts/${post.id}/ai-draft`);
                  onChange(result.post);
                  if (result.failure) setAiNote(result.failure);
                }, "Не удалось получить черновик от ИИ")
              }
            >
              {pending ? "Ждём" : post.aiDraft ? "Новый черновик от ИИ" : "Черновик от ИИ"}
            </Button>
            {!confirmed &&
              (confirmDelete ? (
                <>
                  <Button
                    variant="graphite"
                    disabled={pending}
                    onClick={() =>
                      void run(async () => {
                        await apiDelete(`/api/v1/posts/${post.id}`);
                        onRemoved();
                      }, "Не удалось удалить карточку")
                    }
                  >
                    Удалить карточку
                  </Button>
                  <Button variant="graphite" disabled={pending} onClick={() => setConfirmDelete(false)}>
                    Оставить
                  </Button>
                </>
              ) : (
                <Button variant="graphite" disabled={pending} onClick={() => setConfirmDelete(true)}>
                  Удалить
                </Button>
              ))}
          </div>
          {approveBlocked && (
            <Text variant="small" tone="slate">
              {approveBlocked}
            </Text>
          )}
          {aiBlocked && (
            <Text variant="small" tone="slate">
              {aiBlocked}
            </Text>
          )}
          {aiNote && (
            <Text variant="small" tone="slate">
              {aiNote}
            </Text>
          )}
        </div>
      )}

      <div className="flex flex-col gap-8 border-t border-steel pt-16">
        <Text variant="small" tone="slate">
          Публикация
        </Text>
        {confirmed ? (
          <form
            className="flex flex-wrap items-end gap-8"
            onSubmit={(e) => {
              e.preventDefault();
              void run(async () => onChange(await apiPost<Post>(`/api/v1/posts/${post.id}/published`, { link })), "Не удалось сохранить ссылку");
            }}
          >
            <InputField
              label="Ссылка на публикацию"
              type="url"
              required
              className="min-w-0 flex-1"
              placeholder="https://www.instagram.com/…"
              value={link}
              onChange={(e) => setLink(e.target.value)}
            />
            <Button variant={locked ? "graphite" : "aqua"} type="submit" disabled={pending || link.trim() === "" || link === post.link}>
              {locked ? "Исправить ссылку" : "Опубликовано, сохранить ссылку"}
            </Button>
          </form>
        ) : (
          <Text variant="small" tone="slate">
            Опубликуйте вручную после утверждения и вставьте ссылку сюда
          </Text>
        )}
        {locked && post.link && (
          <Text variant="small">
            <a className="underline" href={post.link} target="_blank" rel="noreferrer">
              Открыть публикацию
            </a>
          </Text>
        )}
        {locked && (
          <Text variant="small" tone="slate" className="tabular-nums">
            Расходы {formatMoney(post.spend)} · заявок {formatNumber(post.leads)} · продаж {formatNumber(post.sales)}
          </Text>
        )}
      </div>
      <FormErrors messages={errors} />
    </Card>
  );
}

function Field({ label, value, mono }: { label: string; value: string; mono?: boolean }) {
  return (
    <div className="flex flex-col gap-4">
      <dt className="text-small text-slate">{label}</dt>
      <dd className={cn("text-body text-ink", mono && "font-mono")}>{value}</dd>
    </div>
  );
}
