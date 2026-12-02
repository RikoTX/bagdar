import Link from "next/link";
import { ChangePasswordForm } from "@/components/auth/change-password-form";
import { Card, Heading, Text } from "@/components/ui";

export const metadata = { title: "Смена пароля · Bagdar" };

export default function ChangePasswordPage() {
  return (
    <main className="flex flex-1 items-center justify-center bg-cloud px-16 py-48">
      <Card variant="paper" className="flex w-full max-w-sm flex-col gap-24 p-32">
        <div className="flex flex-col gap-8">
          <Link href="/" className="font-display text-feature-heading text-ink">
            Bagdar
          </Link>
          <Heading level="feature" as="h1" className="sr-only">
            Смена пароля
          </Heading>
          <Text tone="slate">Задайте свой пароль. Временный пароль от владельца после этого перестанет действовать</Text>
        </div>

        <ChangePasswordForm />
      </Card>
    </main>
  );
}
