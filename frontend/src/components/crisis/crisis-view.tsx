"use client";

import { useCallback, useEffect, useState } from "react";
import { Card, Text } from "@/components/ui";
import { FormErrors } from "@/components/business/form-messages";
import { apiGet } from "@/lib/api";
import { crisisErrorText, type CrisisGuide, type IncidentListItem } from "@/lib/crisis";
import { useInboxEvents } from "@/lib/inbox";
import { useSession } from "@/lib/session";
import { IncidentDetail } from "./incident-detail";
import { IncidentJournal } from "./incident-journal";
import { NewIncidentForm } from "./new-incident-form";

type Member = { userId: string; name: string };

/**
 * Кризисный центр (SCR-12): журнал репутации слева, карточка инцидента справа.
 * Инцидент открывает человек или предлагает агент по жалобе; заявления утверждает только владелец.
 */
export function CrisisView() {
  const { session } = useSession();
  const isOwner = session.kind === "user" && session.me.role === "owner";
  const [incidents, setIncidents] = useState<IncidentListItem[] | null>(null);
  const [guide, setGuide] = useState<CrisisGuide | null>(null);
  const [members, setMembers] = useState<Member[] | null>(null);
  const [listErrors, setListErrors] = useState<string[]>([]);
  const [guideErrors, setGuideErrors] = useState<string[]>([]);
  const [selected, setSelected] = useState<string | null>(null);
  const [version, setVersion] = useState(0);
  const [now, setNow] = useState(() => Date.now());

  const loadList = useCallback(() => {
    apiGet<IncidentListItem[]>("/api/v1/incidents")
      .then((data) => {
        setIncidents(data);
        setListErrors([]);
      })
      .catch((e: unknown) => setListErrors(crisisErrorText(e, "Не удалось загрузить инциденты")));
  }, []);

  useEffect(() => {
    loadList();
    apiGet<CrisisGuide>("/api/v1/incidents/guide")
      .then(setGuide)
      .catch((e: unknown) => setGuideErrors(crisisErrorText(e, "Не удалось загрузить справочник шагов и шаблонов")));
  }, [loadList]);

  // Список команды для выбора ответственного доступен только владельцу (матрица раздела 3)
  useEffect(() => {
    if (!isOwner) return;
    apiGet<{ members: Member[] }>("/api/v1/members")
      .then((team) => setMembers(team.members.map((m) => ({ userId: m.userId, name: m.name }))))
      .catch(() => setMembers(null));
  }, [isOwner]);

  // Таймеры шагов и срока уведомления органа
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 30_000);
    return () => clearInterval(timer);
  }, []);

  useInboxEvents((event, payload) => {
    if (event !== "incident.updated") return;
    loadList();
    if (payload.incidentId === selected) setVersion((v) => v + 1);
  });

  const changed = useCallback(() => {
    loadList();
    setVersion((v) => v + 1);
  }, [loadList]);

  return (
    <div className="grid items-start gap-16 lg:grid-cols-3">
      <div className="flex flex-col gap-16">
        <NewIncidentForm
          isOwner={isOwner}
          onCreated={(id) => {
            loadList();
            setSelected(id);
          }}
        />
        <FormErrors messages={[...listErrors, ...guideErrors]} />
        <IncidentJournal
          incidents={incidents}
          failed={listErrors.length > 0}
          selected={selected}
          now={now}
          onSelect={setSelected}
        />
      </div>

      <div className="lg:col-span-2">
        {selected && guide ? (
          <IncidentDetail
            key={selected}
            id={selected}
            version={version}
            guide={guide}
            members={members}
            isOwner={isOwner}
            now={now}
            onChanged={changed}
          />
        ) : (
          <Card variant="cloud" className="flex flex-col gap-4">
            <Text variant="body-large">Выберите инцидент</Text>
            <Text tone="slate">
              Здесь будут факты, уровень, 10 шагов со сроками и черновики заявлений. Инцидент можно открыть вручную или по
              предложению агента, когда клиент пожаловался в диалоге
            </Text>
          </Card>
        )}
      </div>
    </div>
  );
}
