"use client";

import { useRouter } from "next/navigation";
import { useState, type FormEvent } from "react";
import { Button, Text } from "@/components/ui";
import { ApiError, apiPost } from "@/lib/api";
import { AuthField } from "./auth-field";

const errorMessages: Record<string, string> = {
  invalid_password: "Текущий пароль указан неверно",
  unauthenticated: "Сессия закончилась, войдите заново",
};

/** Смена пароля. Обязательна, если аккаунт создал владелец с временным паролем. */
export function ChangePasswordForm() {
  const router = useRouter();
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    setPending(true);
    setErrors([]);
    try {
      await apiPost("/api/v1/auth/change-password", {
        currentPassword: String(form.get("currentPassword")),
        newPassword: String(form.get("newPassword")),
      });
      router.push("/");
    } catch (e) {
      if (e instanceof ApiError && e.code === "validation_failed") {
        setErrors(Object.values(e.errors).flat());
      } else {
        const code = e instanceof ApiError ? e.code : null;
        setErrors([(code && errorMessages[code]) || "Не удалось сменить пароль, попробуйте ещё раз"]);
      }
      setPending(false);
    }
  }

  return (
    <form className="flex flex-col gap-16" onSubmit={handleSubmit}>
      <AuthField
        label="Текущий (временный) пароль"
        type="password"
        name="currentPassword"
        autoComplete="current-password"
        required
        disabled={pending}
      />
      <AuthField
        label="Новый пароль"
        type="password"
        name="newPassword"
        autoComplete="new-password"
        required
        minLength={8}
        disabled={pending}
      />
      <Text variant="small" tone="slate">
        Не короче 8 символов, с цифрой, строчной и заглавной буквой и спецсимволом
      </Text>
      <Button type="submit" variant="aqua" disabled={pending}>
        {pending ? "Сохраняем" : "Сменить пароль"}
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
