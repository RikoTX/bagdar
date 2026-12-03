import { Suspense } from "react";
import { LeadsExport } from "@/components/crm/leads-export";
import { LeadsView } from "@/components/crm/leads-view";
import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("crm");

export default function Page() {
  return (
    <ModulePage module={getModule("crm")}>
      <div className="flex flex-col gap-48">
        {/* useSearchParams (?lead=…) читается на клиенте */}
        <Suspense>
          <LeadsView />
        </Suspense>
        <LeadsExport />
      </div>
    </ModulePage>
  );
}
