import { Suspense } from "react";
import { LeadsView } from "@/components/crm/leads-view";
import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("crm");

export default function Page() {
  return (
    <ModulePage module={getModule("crm")}>
      {/* useSearchParams (?lead=…) читается на клиенте */}
      <Suspense>
        <LeadsView />
      </Suspense>
    </ModulePage>
  );
}
