import Link from "next/link";
import { Suspense } from "react";
import { AcceptInviteForm } from "@/components/auth/accept-invite-form";
import { Card, Heading, Text } from "@/components/ui";

export const metadata = { title: "Приглашение · Bagdar" };

type Params = Promise<{ token: string }>;

async function InviteForm({ params }: { params: Params }) {
  const { token } = await params;
  return <AcceptInviteForm token={token} />;
}

export default function InvitePage({ params }: { params: Params }) {
  return (
    <main className="flex flex-1 items-center justify-center bg-cloud px-16 py-48">
      <Card variant="paper" className="flex w-full max-w-sm flex-col gap-24 p-32">
        <div className="flex flex-col gap-8">
          <Link href="/" className="font-display text-feature-heading text-ink">
            Bagdar
          </Link>
          <Heading level="feature" as="h1" className="sr-only">
            Приглашение
          </Heading>
          <Text tone="slate">Приглашение в команду бизнеса</Text>
        </div>

        <Suspense fallback={<Text tone="slate">Проверяем приглашение</Text>}>
          <InviteForm params={params} />
        </Suspense>
      </Card>
    </main>
  );
}
