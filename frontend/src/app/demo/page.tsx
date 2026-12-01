import Link from "next/link";
import { Card, Heading, Text } from "@/components/ui";

export const metadata = { title: "Демо · Bagdar" };

export default function DemoPage() {
  return (
    <main className="flex flex-1 flex-col">
      <header className="flex h-56 items-center border-b border-steel px-16 lg:px-32">
        <Link href="/" className="font-display text-feature-heading text-ink">
          Bagdar
        </Link>
      </header>

      <section className="grid flex-1 items-center gap-48 px-16 py-72 lg:grid-cols-2 lg:px-32">
        <div className="flex flex-col gap-24">
          <Heading level="section" as="h1">
            Напишите магазину и посмотрите, как ответит агент
          </Heading>
          <Text variant="body-large" tone="slate">
            Сообщение появится во входящих на сайте. Агент ответит по базе магазина, оценит лида и передаст его продавцу
          </Text>
        </div>

        <div className="flex flex-col gap-16">
          <Card variant="cloud" className="flex flex-col gap-8">
            <Text variant="body-large">Тестовый номер WhatsApp</Text>
            <Text tone="slate">
              Номер, ссылка wa.me и QR-код появятся после подключения канала WhatsApp (CH-11.3, PREP-1)
            </Text>
          </Card>
          <Card variant="graphite" className="flex flex-col gap-8">
            <Text variant="body-large" tone="paper">
              Чат-симулятор
            </Text>
            <Text tone="paper" className="opacity-70">
              Запасной вариант для показа. Заработает вместе с эндпоинтом /api/v1/simulator/messages (CH-11.2)
            </Text>
          </Card>
        </div>
      </section>
    </main>
  );
}
