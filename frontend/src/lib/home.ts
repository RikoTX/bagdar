import type { IncidentLevel, IncidentStatus } from "@/lib/crisis";
import type { Channel, LeadStage } from "@/lib/inbox";

/** Ответ GET /api/v1/home (SCR-02). Свой для профессии (ROLE-06): блок без прав на его раздел — null, список — пустой. */
export type HomeSummary = {
  attention: {
    id: string;
    customerName: string;
    channel: Channel;
    needsHuman: boolean;
    handoffReason: string | null;
    lastMessage: string | null;
    waitingSince: string;
  }[];
  attentionTotal: number | null;
  hotLeads: {
    id: string;
    conversationId: string;
    customerName: string;
    need: string | null;
    stage: LeadStage;
    amount: number;
    nextStep: string | null;
    updatedAt: string;
  }[];
  hotLeadsTotal: number | null;
  draftsWaiting: number | null;
  analysesInReview: number | null;
  incidents: {
    id: string;
    title: string;
    status: IncidentStatus;
    level: IncidentLevel | null;
    suggestedLevel: IncidentLevel | null;
    createdAt: string;
  }[];
  spend: { from: string; expenses: number; aiRequests: number; messagesSent: number } | null;
  /** Только владельцу: лимит расходов исчерпан (NFR-12) */
  limitWarning: string | null;
};

export const incidentLevelLabel: Record<IncidentLevel, string> = {
  green: "Зелёный",
  yellow: "Жёлтый",
  red: "Красный",
  watch: "Наблюдение",
};

/** Сколько клиент ждёт: «5 мин», «3 ч», «2 дн». */
export function waitingFor(since: string, now: number) {
  const minutes = Math.max(0, Math.floor((now - new Date(since).getTime()) / 60000));
  if (minutes < 60) return `${minutes} мин`;
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return `${hours} ч`;
  return `${Math.floor(hours / 24)} дн`;
}
