"use client";

import { useRouter } from "next/navigation";
import { useEffect, useState, type FormEvent } from "react";
import { Button, Text } from "@/components/ui";
import { ApiError, apiGet, apiPost } from "@/lib/api";
import { roleLabel, type MeResponse } from "@/lib/auth";
import { AuthField } from "./auth-field";

type Preview = { businessName: string; name: string; email: string; role: MeResponse["role"]; expiresAt: string };

type State = { kind: "loading" } | { kind: "invalid"; message: string } | { kind: "ready"; preview: Preview };

const errorMessages: Record<string, string> = {
  invitation_invalid: "Приглашение не найдено, уже использовано, отозвано или срок его действия истёк. Попросите владельца прислать новую ссылку",
  email_taken: "Пользователь с этим email уже зарегистрирован. Войдите со своим паролем",
  too_many_requests: "Слишком много попыток, попробуйте позже",
};

/** Принятие приглашения: человек видит бизнес и роль, задаёт пароль и сразу входит. */
export function AcceptInviteForm({ token }: { token: string }) {
  const router = useRouter();
  const [state, setState] = useState<State>({ kind: "loading" });
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);

  useEffect(() => {
    apiGet<Preview>(`/api/v1/invitations/${encodeURIComponent(token)}`)
      .then((preview) => setState({ kind: "ready", preview }))
      .catch((e: unknown) => {
        const code = e instanceof ApiError ? e.code : null;
        setState({
          kind: "invalid",
          message: (code && errorMessages[code]) || "Не удалось открыть приглашение. Проверьте, что сервер запущен",
        });
      });
  }, [token]);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    setPending(true);
    setErrors([]);
    try {
      await apiPost<MeResponse>(`/api/v1/invitations/${encodeURIComponent(token)}/accept`, {
        password: String(form.get("password")),
      });
      router.push("/");
    } catch (e) {
      if (e instanceof ApiError && e.code === "validation_failed") {
        setErrors(Object.values(e.errors).flat());
      } else {
        const code = e instanceof ApiError ? e.code : null;
        setErrors([(code && errorMessages[code]) || "Не удалось принять приглашение, попробуйте ещё раз"]);
      }
      setPending(false);
    }
  }

  if (state.kind === "loading") {
    return <Text tone="slate">Проверяем приглашение</Text>; 
  }

  if (state.kind === "invalid") {
    return (
      <div role="alert">
        <Text tone="danger">{state.message}</Text>
      </div>
    );
  }

  const { preview } = state;
  return (
    <form className="flex flex-col gap-16" onSubmit={handleSubmit}>
      <Text>
        {preview.name}, вас пригласили в «{preview.businessName}» с ролью «{roleLabel[preview.role]}».
      </Text>
      <AuthField label="Email" type="email" name="email" value={preview.email} readOnly autoComplete="username" />
      <AuthField
        label="Придумайте пароль"
        type="password"
        name="password"
        autoComplete="new-password"
        required
        minLength={8}
        disabled={pending}
      />
      <Text variant="small" tone="slate">
        Не короче 8 символов, с цифрой, строчной и заглавной буквой и спецсимволом
      </Text>
      <Button type="submit" variant="aqua" disabled={pending}>
        {pending ? "Входим" : "Принять приглашение"}
      </Button>
      <div role="alert" className="flex flex-col gap-4">
        {errors.map((message) => (
          <Text key={message} variant="small" tone="danger">
            {message}
          </Text>
        ))}
      </div>
    </form>
  );
}
