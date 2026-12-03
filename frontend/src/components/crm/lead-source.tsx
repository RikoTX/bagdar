"use client";

import { useEffect, useState } from "react";
import { FormErrors } from "@/components/business/form-messages";
import { SelectField, Text } from "@/components/ui";
import { apiGet, apiPut } from "@/lib/api";
import { inboxErrorText, leadSourceLabel, type Lead, type LeadSourceOption } from "@/lib/inbox";

/**
 * Источник лида (FR-302): публикация по кодовому слову или ссылке из неё, иначе «неизвестен».
 * Человек может поправить источник — после этого сервер его не меняет. От источника зависит таблица CPA.
 */
export function LeadSourceField({ lead, onChanged }: { lead: Lead; onChanged: () => void }) {
  const [options, setOptions] = useState<LeadSourceOption[] | null>(null);
  const [errors, setErrors] = useState<string[]>([]);
  const [pending, setPending] = useState(false);

  useEffect(() => {
    let active = true;
    apiGet<LeadSourceOption[]>("/api/v1/leads/sources")
      .then((data) => {
        if (active) setOptions(data);
      })
      .catch((e: unknown) => {
        if (active) setErrors(inboxErrorText(e, "Не удалось загрузить публикации"));
      });
    return () => {
      active = false;
    };
  }, []);

  async function change(postId: string) {
    setPending(true);
    setErrors([]);
    try {
      await apiPut(`/api/v1/leads/${lead.id}/source`, { postId: postId || null });
      onChanged();
    } catch (e) {
      setErrors(inboxErrorText(e, "Не удалось сохранить источник"));
    } finally {
      setPending(false);
    }
  }

  const how = lead.promoCode
    ? lead.sourceSetManually
      ? "Источник выбран вручную"
      : "Найден по кодовому слову или ссылке из публикации"
    : "Кодового слова в переписке нет. Если знаете, откуда клиент, выберите публикацию";

  return (
    <div className="flex flex-col gap-8">
      {options !== null && options.length === 0 ? (
        <Text variant="small" tone="slate">
          Источник: {leadSourceLabel(lead)}. Публикаций с кодовыми словами пока нет — они появятся в контент-плане.
        </Text>
      ) : (
        <SelectField
          label="Источник"
          value={lead.postId ?? ""}
          disabled={pending || options === null}
          hint={how}
          onChange={(e) => void change(e.target.value)}
        >
          <option value="">Неизвестен</option>
          {lead.postId && !options?.some((o) => o.postId === lead.postId) && (
            <option value={lead.postId}>{leadSourceLabel(lead)}</option>
          )}
          {options?.map((o) => (
            <option key={o.postId} value={o.postId}>
              {o.codeWord} — {o.topic}
            </option>
          ))}
        </SelectField>
      )}
      <FormErrors messages={errors} />
    </div>
  );
}
