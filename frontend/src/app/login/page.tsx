import Link from "next/link";
import { LoginForm } from "@/components/auth/login-form";
import { Card, Heading, Text } from "@/components/ui";

export const metadata = { title: "Вход · Bagdar" };

export default function LoginPage() {
  return (
    <main className="flex flex-1 items-center justify-center bg-cloud px-16 py-48">
      <Card variant="paper" className="flex w-full max-w-sm flex-col gap-24 p-32">
        <div className="flex flex-col gap-8">
          <Link href="/" className="font-display text-feature-heading text-ink">
            Bagdar
          </Link>
          <Heading level="feature" as="h1" className="sr-only">
            Вход
          </Heading>
          <Text tone="slate">Вход для предпринимателя и команды: менеджера, маркетолога, таргетолога, продавца</Text>
        </div>

        <LoginForm />

        <Text variant="small" tone="slate">
          Нет аккаунта?{" "}
          <Link href="/register" className="text-ink underline">
            Зарегистрировать бизнес
          </Link>
        </Text>
      </Card>
    </main>
  );
}
