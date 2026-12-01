import Link from "next/link";
import { Button, Card, Heading, Text } from "@/components/ui";

export const metadata = { title: "Вход · Bagdar" };

const fieldClass =
  "h-40 rounded-xl border border-steel bg-paper px-12 text-body text-ink placeholder:text-slate disabled:bg-cloud";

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
          <Text tone="slate">Вход для владельца, маркетолога и продавца</Text>
        </div>

        <form className="flex flex-col gap-16">
          <label className="flex flex-col gap-8">
            <Text as="span" variant="small" tone="slate">
              Email
            </Text>
            <input type="email" name="email" autoComplete="email" disabled className={fieldClass} />
          </label>
          <label className="flex flex-col gap-8">
            <Text as="span" variant="small" tone="slate">
              Пароль
            </Text>
            <input type="password" name="password" autoComplete="current-password" disabled className={fieldClass} />
          </label>
          <Button type="submit" variant="aqua" disabled>
            Войти
          </Button>
          <Text variant="small" tone="slate">
            Вход станет доступен после реализации авторизации (API-AUTH, ARCH-06)
          </Text>
        </form>
      </Card>
    </main>
  );
}
