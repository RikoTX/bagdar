"use client";

import { usePathname } from "next/navigation";
import type { ReactNode } from "react";
import { ButtonLink, Card, Text } from "@/components/ui";
import { audienceText, canSee, findModuleByPath } from "@/config/modules";
import { useSession } from "@/lib/session";

/**
 * Доступ к экрану по роли (разделы 3 и 12 ТЗ). Гостя на вход отправляет SessionProvider.
 * Это удобство интерфейса: данные всё равно защищает сервер политиками.
 */
export function RoleGuard({ children }: { children: ReactNode }) {
  const pathname = usePathname();
  const { session } = useSession();

  if (session.kind === "loading" || session.kind === "guest") {
    return null;
  }

  if (session.kind === "error") {
    return (
      <Card variant="cloud" className="flex flex-col gap-8">
        <Text variant="body-large">Не удалось проверить вход</Text>
        <Text tone="slate">
          Сервер недоступен. Проверьте, что API запущен, и обновите страницу.
        </Text>
      </Card>
    );
  }

  const screen = findModuleByPath(pathname);
  if (screen && !canSee(screen, session.me.role)) {
    return (
      <Card variant="cloud" className="flex flex-col items-start gap-16">
        <div className="flex flex-col gap-4">
          <Text variant="body-large">
            Нет доступа к разделу «{screen.title}»
          </Text>
          <Text tone="slate">
            Раздел нужен другим профессиям: {audienceText(screen)}. Если доступ нужен, попросите
            предпринимателя сменить вам профессию в разделе «Пользователи».
          </Text>
        </div>
        <ButtonLink href="/" variant="graphite">
          На главную
        </ButtonLink>
      </Card>
    );
  }

  return children;
}
