import { ReportsView } from "@/components/reports/reports-view";
import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("reports");

export default function Page() {
  return (
    <ModulePage module={getModule("reports")}>
      <ReportsView />
    </ModulePage>
  );
}
