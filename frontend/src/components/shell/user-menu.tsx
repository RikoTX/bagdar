"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { Button } from "@/components/ui";
import type { Role } from "@/config/modules";
import { useSession } from "@/lib/session";

const roleLabel: Record<Role, string> = {
  owner: "владелец",
  marketer: "маркетолог",
  seller: "продавец",
};

/** Правая часть шапки: кто вошёл, его бизнес и роль, кнопка выхода. */
export function UserMenu() {
  const router = useRouter();
  const { session, logout } = useSession();
  const [leaving, setLeaving] = useState(false);

  if (session.kind !== "user") {
    return null;
  }

  async function handleLogout() {
    setLeaving(true);
    try {
      await logout();
      router.push("/login");
    } finally {
      setLeaving(false);
    }
  }

  const { me } = session;
  return (
    <>
      <div className="hidden flex-col items-end sm:flex">
        <span className="text-nav text-ink">{me.name}</span>
        <span className="text-small text-slate">
          {me.businessName} · {roleLabel[me.role]}
        </span>
      </div>
      <Button variant="graphite" onClick={handleLogout} disabled={leaving}>
        Выйти
      </Button>
    </>
  );
}
