"use client";

import { useRouter } from "next/navigation";
import { useState, type FormEvent } from "react";
import { Button, Text } from "@/components/ui";
import { ApiError, apiPost } from "@/lib/api";
import type { MeResponse } from "@/lib/auth";
import { AuthField } from "./auth-field";

const errorMessages: Record<string, string> = {
  invalid_credentials: "Неверный email или пароль",
  validation_failed: "Проверьте email и пароль",
  forbidden_role: "У этого пользователя нет доступа к бизнесу",
  too_many_requests: "Слишком много попыток входа, попробуйте через минуту",
};

export function LoginForm() {
  const router = useRouter();
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    setPending(true);
    setError(null);

    try {
      const me = await apiPost<MeResponse>("/api/v1/auth/login", {
        email: String(form.get("email")),
        password: String(form.get("password")),
      });
      router.push(me.mustChangePassword ? "/change-password" : "/");
    } catch (e) {
      const code = e instanceof ApiError ? e.code : null;
      setError((code && errorMessages[code]) || "Не удалось войти. Проверьте, что сервер запущен, и попробуйте ещё раз");
      setPending(false);
    }
  }

  return (
    <form className="flex flex-col gap-16" onSubmit={handleSubmit}>
      <AuthField label="Email" type="email" name="email" autoComplete="email" required disabled={pending} />
      <AuthField
        label="Пароль"
        type="password"
        name="password"
        autoComplete="current-password"
        required
        disabled={pending}
      />
      <Button type="submit" variant="aqua" disabled={pending}>
        {pending ? "Входим" : "Войти"}
      </Button>
      <div role="alert">
        {error && (
          <Text variant="small" tone="danger">
            {error}
          </Text>
        )}
      </div>
    </form>
  );
}
