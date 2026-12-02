"use client";

import { useRouter } from "next/navigation";
import { useState, type FormEvent } from "react";
import { Button, Text } from "@/components/ui";
import { ApiError, apiPost } from "@/lib/api";
import type { MeResponse } from "@/lib/auth";
import { AuthField } from "./auth-field";

const errorMessages: Record<string, string> = {
  email_taken: "Пользователь с таким email уже зарегистрирован. Войдите или укажите другой email",
  too_many_requests: "Слишком много попыток регистрации, попробуйте позже",
};

/** Регистрация бизнеса: создаёт бизнес и владельца, после чего пользователь сразу входит */
export function RegisterForm() {
  const router = useRouter();
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<string[]>([]);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    setPending(true);
    setErrors([]);

    try {
      await apiPost<MeResponse>("/api/v1/auth/register", {
        businessName: String(form.get("businessName")),
        name: String(form.get("name")),
        email: String(form.get("email")),
        password: String(form.get("password")),
      });
      router.push("/");
    } catch (e) {
      if (e instanceof ApiError && e.code === "validation_failed") {
        setErrors(Object.values(e.errors).flat());
      } else {
        const code = e instanceof ApiError ? e.code : null;
        setErrors([
          (code && errorMessages[code]) || "Не удалось зарегистрироваться. Проверьте, что сервер запущен, и попробуйте ещё раз",
        ]);
      }
      setPending(false);
    }
  }

  return (
    <form className="flex flex-col gap-16" onSubmit={handleSubmit}>
      <AuthField label="Название бизнеса" name="businessName" autoComplete="organization" required disabled={pending} />
      <AuthField label="Ваше имя" name="name" autoComplete="name" required disabled={pending} />
      <AuthField label="Email" type="email" name="email" autoComplete="email" required disabled={pending} />
      <AuthField
        label="Пароль"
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
        {pending ? "Создаём" : "Зарегистрировать бизнес"}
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
