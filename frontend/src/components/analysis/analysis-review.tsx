"use client";

import { useState } from "react";
import { Button, Card, Text, TextAreaField } from "@/components/ui";
import { apiPost } from "@/lib/api";
import { checklistItems, type Analysis, type ReviewChecklist } from "@/lib/analysis";

type AnalysisReviewProps = {
  analysis: Analysis;
  pending: boolean;
  act: (action: () => Promise<Analysis>, fallback: string) => Promise<void>;
};

const emptyChecklist: ReviewChecklist = {
  periodCorrect: false,
  totalsMatchSource: false,
  noDuplicatesOrGaps: false,
  assumptionsRecorded: false,
  conclusionsFollowFromNumbers: false,
};

/** Проверка человеком (5.1): на проверку → чек-лист из пяти пунктов → подтвердить или вернуть с комментарием */
export function AnalysisReview({ analysis, pending, act }: AnalysisReviewProps) {
  const [checklist, setChecklist] = useState<ReviewChecklist>(emptyChecklist);
  const [comment, setComment] = useState("");
  const complete = checklistItems.every((i) => checklist[i.key]);
  const missing = checklistItems.filter((i) => !checklist[i.key]).length;

  if (analysis.status === "approved" && analysis.approval) {
    const a = analysis.approval;
    return (
      <Text variant="small" tone="slate">
        Подтвердил {a.userName} {new Date(a.approvedAt).toLocaleString("ru-RU", { dateStyle: "short", timeStyle: "short" })}, версия {a.version}
        {a.comment ? ` · ${a.comment}` : ""}
      </Text>
    );
  }

  if (analysis.status === "draft" || analysis.status === "needsFix") {
    return (
      <div className="flex flex-col gap-8">
        {analysis.status === "needsFix" && analysis.reviewComment && (
          <Card variant="cloud">
            <Text tone="charcoal">Что исправить: {analysis.reviewComment}. Исправьте данные и пересчитайте анализ</Text>
          </Card>
        )}
        {analysis.status === "draft" && (
          <div className="flex flex-col gap-4">
            <div>
              <Button
                variant="aqua"
                disabled={pending || !analysis.isCurrent}
                onClick={() => void act(() => apiPost<Analysis>(`/api/v1/analyses/${analysis.id}/submit-review`), "Не удалось отправить на проверку")}
              >
                Отправить на проверку
              </Button>
            </div>
            {!analysis.isCurrent && (
              <Text variant="small" tone="slate">
                Отправить нельзя: данные изменились, сначала пересчитайте анализ
              </Text>
            )}
          </div>
        )}
      </div>
    );
  }

  return (
    <Card variant="cloud" className="flex flex-col gap-16">
      <Text variant="body-large">Проверка специалистом</Text>
      <fieldset className="flex flex-col gap-8">
        <legend className="sr-only">Чек-лист</legend>
        {checklistItems.map((item) => (
          <label key={item.key} className="flex items-center gap-8 text-body text-ink">
            <input
              type="checkbox"
              className="size-16 accent-ink"
              checked={checklist[item.key]}
              onChange={(e) => setChecklist({ ...checklist, [item.key]: e.target.checked })}
            />
            {item.label}
          </label>
        ))}
      </fieldset>
      <TextAreaField
        label="Комментарий"
        hint="Обязателен, если возвращаете на исправление"
        rows={2}
        maxLength={1000}
        value={comment}
        onChange={(e) => setComment(e.target.value)}
      />
      <div className="flex flex-wrap gap-8">
        <Button
          variant="aqua"
          disabled={pending || !complete || !analysis.isCurrent}
          onClick={() =>
            void act(
              () => apiPost<Analysis>(`/api/v1/analyses/${analysis.id}/approve`, { checklist, comment: comment.trim() || null }),
              "Не удалось подтвердить",
            )
          }
        >
          Подтвердить
        </Button>
        <Button
          variant="graphite"
          disabled={pending || comment.trim().length === 0}
          onClick={() =>
            void act(() => apiPost<Analysis>(`/api/v1/analyses/${analysis.id}/request-changes`, { comment: comment.trim() }), "Не удалось вернуть на исправление")
          }
        >
          Вернуть на исправление
        </Button>
      </div>
      <div className="flex flex-col gap-4">
        {!analysis.isCurrent && (
          <Text variant="small" tone="slate">
            Подтвердить нельзя: данные изменились после расчёта, нужна новая версия
          </Text>
        )}
        {analysis.isCurrent && !complete && (
          <Text variant="small" tone="slate">
            Подтвердить можно, когда отмечены все пять пунктов. Осталось: {missing}
          </Text>
        )}
        {comment.trim().length === 0 && (
          <Text variant="small" tone="slate">
            Чтобы вернуть на исправление, напишите в комментарии, что исправить
          </Text>
        )}
      </div>
    </Card>
  );
}
