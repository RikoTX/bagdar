import { Suspense } from "react";
import { InboxView } from "@/components/inbox/inbox-view";
import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("inbox");

export default function Page() {
  return (
    <ModulePage module={getModule("inbox")}>
      {/* useSearchParams во «Входящих»: открыть диалог по ссылке из уведомления */}
      <Suspense>
        <InboxView />
      </Suspense>
    </ModulePage>
  );
}
