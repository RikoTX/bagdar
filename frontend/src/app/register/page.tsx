import Link from "next/link";
import { RegisterForm } from "@/components/auth/register-form";
import { Card, Heading, Text } from "@/components/ui";

export const metadata = { title: "Регистрация · Bagdar" };

export default function RegisterPage() {
  return (
    <main className="flex flex-1 items-center justify-center bg-cloud px-16 py-48">
      <Card variant="paper" className="flex w-full max-w-sm flex-col gap-24 p-32">
        <div className="flex flex-col gap-8">
          <Link href="/" className="font-display text-feature-heading text-ink">
            Bagdar
          </Link>
          <Heading level="feature" as="h1" className="sr-only">
            Регистрация
          </Heading>
          <Text tone="slate">Регистрация бизнеса. Вы станете его владельцем и сможете добавить команду</Text>
        </div>

        <RegisterForm />

        <Text variant="small" tone="slate">
          Уже есть аккаунт?{" "}
          <Link href="/login" className="text-ink underline">
            Войти
          </Link>
        </Text>
      </Card>
    </main>
  );
}
