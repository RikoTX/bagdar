"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { AuthField } from "@/components/auth/auth-field";
import { Button, Card, Heading, Text } from "@/components/ui";
import { ApiError, apiDelete, apiGet, apiPatch, apiPost } from "@/lib/api";
import { roleLabel, type MeResponse } from "@/lib/auth";

type Role = MeResponse["role"];

type Member = {
  userId: string;
  name: string;
  email: string;
  role: Role;
  mustChangePassword: boolean;
  isCurrentUser: boolean;
  addedAt: string;
};

type Invitation = { id: string; name: string; email: string; role: Role; expiresAt: string; createdAt: string };

type Team = { members: Member[]; invitations: Invitation[] };

const roles: Role[] = ["marketer", "seller", "owner"];

const errorMessages: Record<string, string> = {
  email_taken: "Пользователь с таким email уже есть",
  self_change_forbidden: "Свою роль изменить и себя удалить нельзя",
  forbidden_role: "Управлять командой может только владелец",
};

const selectClass = "h-40 rounded-xl border border-steel bg-paper px-12 text-body text-ink disabled:bg-cloud";

function errorText(e: unknown, fallback: string): string[] {
  if (e instanceof ApiError) {
    if (e.code === "validation_failed") return Object.values(e.errors).flat();
    if (e.code && errorMessages[e.code]) return [errorMessages[e.code]];
  }
  return [fallback];
}

function formatDate(value: string) {
  return new Date(value).toLocaleString("ru-RU", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" });
}

function RoleSelect({ name, defaultValue, disabled }: { name: string; defaultValue?: Role; disabled?: boolean }) {
  return (
    <label className="flex flex-col gap-8">
      <Text as="span" variant="small" tone="slate">
        Роль
      </Text>
      <select name={name} defaultValue={defaultValue ?? "seller"} disabled={disabled} className={selectClass}>
        {roles.map((r) => (
          <option key={r} value={r}>
            {roleLabel[r]}
          </option>
        ))}
      </select>
    </label>
  );
}

function Errors({ messages }: { messages: string[] }) {
  return (
    <div role="alert" className="flex flex-col gap-4">
      {messages.map((m) => (
        <Text key={m} variant="small" tone="danger">
          {m}
        </Text>
      ))}
    </div>
  );
}

/** Команда бизнеса (раздел 3): список, роли, создание аккаунта с временным паролем и приглашение по ссылке. */
export function TeamSection() {
  const [team, setTeam] = useState<Team | null>(null);
  const [listErrors, setListErrors] = useState<string[]>([]);

  const [version, setVersion] = useState(0);

  // Перечитать команду после изменения
  const load = useCallback(async () => {
    setVersion((v) => v + 1);
  }, []);

  useEffect(() => {
    let active = true;
    apiGet<Team>("/api/v1/members")
      .then((data) => {
        if (!active) return;
        setTeam(data);
        setListErrors([]);
      })
      .catch((e: unknown) => {
        if (active) setListErrors(errorText(e, "Не удалось загрузить команду"));
      });
    return () => {
      active = false;
    };
  }, [version]);

  async function changeRole(member: Member, role: Role) {
    try {
      await apiPatch(`/api/v1/members/${member.userId}`, { role });
      await load();
    } catch (e) {
      setListErrors(errorText(e, "Не удалось сменить роль"));
    }
  }

  async function remove(member: Member) {
    if (!window.confirm(`Удалить ${member.name} из команды? Аккаунт будет заблокирован, сессии завершатся.`)) return;
    try {
      await apiDelete(`/api/v1/members/${member.userId}`);
      await load();
    } catch (e) {
      setListErrors(errorText(e, "Не удалось удалить пользователя"));
    }
  }

  async function revoke(invitation: Invitation) {
    try {
      await apiDelete(`/api/v1/members/invitations/${invitation.id}`);
      await load();
    } catch (e) {
      setListErrors(errorText(e, "Не удалось отозвать приглашение"));
    }
  }

  return (
    <section className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Heading level="feature" as="h2">
          Пользователи
        </Heading>
        <Text tone="slate">
          Добавить человека можно двумя способами: создать аккаунт с временным паролем или отправить ссылку-приглашение.
        </Text>
      </div>

      <Card variant="paper" className="flex flex-col gap-16">
        {team === null && listErrors.length === 0 && <Text tone="slate">Загружаем команду</Text>}
        {team && (
          <ul className="flex flex-col divide-y divide-steel">
            {team.members.map((m) => (
              <li key={m.userId} className="flex flex-col gap-8 py-12 sm:flex-row sm:items-center sm:gap-16">
                <div className="flex min-w-0 flex-1 flex-col">
                  <Text>
                    {m.name}
                    {m.isCurrentUser && " (вы)"}
                  </Text>
                  <Text variant="small" tone="slate">
                    {m.email}
                    {m.mustChangePassword && " · временный пароль ещё не сменён"}
                  </Text>
                </div>
                {m.isCurrentUser ? (
                  <Text variant="small" tone="slate">
                    {roleLabel[m.role]}
                  </Text>
                ) : (
                  <div className="flex items-center gap-8">
                    <select
                      aria-label={`Роль: ${m.name}`}
                      value={m.role}
                      onChange={(e) => void changeRole(m, e.target.value as Role)}
                      className={selectClass}
                    >
                      {roles.map((r) => (
                        <option key={r} value={r}>
                          {roleLabel[r]}
                        </option>
                      ))}
                    </select>
                    <Button variant="graphite" onClick={() => void remove(m)}>
                      Удалить
                    </Button>
                  </div>
                )}
              </li>
            ))}
            {team.invitations.map((i) => (
              <li key={i.id} className="flex flex-col gap-8 py-12 sm:flex-row sm:items-center sm:gap-16">
                <div className="flex min-w-0 flex-1 flex-col">
                  <Text>{i.name}</Text>
                  <Text variant="small" tone="slate">
                    {i.email} · {roleLabel[i.role]} · приглашён, ссылка действует до {formatDate(i.expiresAt)}
                  </Text>
                </div>
                <Button variant="graphite" onClick={() => void revoke(i)}>
                  Отозвать
                </Button>
              </li>
            ))}
          </ul>
        )}
        <Errors messages={listErrors} />
      </Card>

      <div className="grid gap-16 lg:grid-cols-2">
        <InviteForm onDone={load} />
        <CreateForm onDone={load} />
      </div>
    </section>
  );
}

function InviteForm({ onDone }: { onDone: () => Promise<void> }) {
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);
  const [link, setLink] = useState<string | null>(null);
  const [copied, setCopied] = useState(false);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const formElement = event.currentTarget;
    const form = new FormData(formElement);
    setPending(true);
    setErrors([]);
    setLink(null);
    setCopied(false);
    try {
      const created = await apiPost<{ token: string }>("/api/v1/members/invitations", {
        name: String(form.get("name")),
        email: String(form.get("email")),
        role: String(form.get("role")),
      });
      setLink(`${window.location.origin}/invite/${created.token}`);
      formElement.reset();
      await onDone();
    } catch (e) {
      setErrors(errorText(e, "Не удалось создать приглашение"));
    } finally {
      setPending(false);
    }
  }

  async function copy() {
    if (!link) return;
    await navigator.clipboard.writeText(link);
    setCopied(true);
  }

  return (
    <Card variant="cloud" className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Text variant="body-large">Пригласить по ссылке</Text>
        <Text variant="small" tone="slate">
          Человек сам задаёт пароль. Ссылка одноразовая, отправьте её в WhatsApp или Telegram.
        </Text>
      </div>
      <form className="flex flex-col gap-16" onSubmit={handleSubmit}>
        <AuthField label="Имя" name="name" required disabled={pending} />
        <AuthField label="Email" type="email" name="email" required disabled={pending} />
        <RoleSelect name="role" disabled={pending} />
        <Button type="submit" variant="aqua" disabled={pending}>
          {pending ? "Создаём" : "Создать ссылку"}
        </Button>
        <Errors messages={errors} />
      </form>
      {link && (
        <div className="flex flex-col gap-8">
          <Text variant="small" tone="slate">
            Ссылка показывается один раз. Скопируйте и отправьте её:
          </Text>
          <p className="break-all rounded-xl border border-steel bg-paper p-12 font-mono text-technical-label text-ink">{link}</p>
          <Button variant="graphite" onClick={() => void copy()}>
            {copied ? "Скопировано" : "Скопировать ссылку"}
          </Button>
        </div>
      )}
    </Card>
  );
}

function CreateForm({ onDone }: { onDone: () => Promise<void> }) {
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);
  const [created, setCreated] = useState<string | null>(null);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const formElement = event.currentTarget;
    const form = new FormData(formElement);
    setPending(true);
    setErrors([]);
    setCreated(null);
    try {
      const member = await apiPost<Member>("/api/v1/members", {
        name: String(form.get("name")),
        email: String(form.get("email")),
        role: String(form.get("role")),
        temporaryPassword: String(form.get("temporaryPassword")),
      });
      setCreated(`Аккаунт ${member.email} создан. Передайте временный пароль — при первом входе его нужно будет сменить.`);
      formElement.reset();
      await onDone();
    } catch (e) {
      setErrors(errorText(e, "Не удалось создать аккаунт"));
    } finally {
      setPending(false);
    }
  }

  return (
    <Card variant="cloud" className="flex flex-col gap-16">
      <div className="flex flex-col gap-4">
        <Text variant="body-large">Создать аккаунт</Text>
        <Text variant="small" tone="slate">
          Вы задаёте временный пароль. При первом входе сотрудник обязан его сменить.
        </Text>
      </div>
      <form className="flex flex-col gap-16" onSubmit={handleSubmit}>
        <AuthField label="Имя" name="name" required disabled={pending} />
        <AuthField label="Email" type="email" name="email" required disabled={pending} />
        <RoleSelect name="role" disabled={pending} />
        <AuthField
          label="Временный пароль"
          type="password"
          name="temporaryPassword"
          autoComplete="new-password"
          required
          minLength={8}
          disabled={pending}
        />
        <Text variant="small" tone="slate">
          Не короче 8 символов, с цифрой, строчной и заглавной буквой и спецсимволом
        </Text>
        <Button type="submit" variant="aqua" disabled={pending}>
          {pending ? "Создаём" : "Создать аккаунт"}
        </Button>
        <Errors messages={errors} />
        {created && <Text variant="small">{created}</Text>}
      </form>
    </Card>
  );
}
