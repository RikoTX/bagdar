import { CompetitorsPage } from "@/components/market/competitors-page";
import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("competitors");

export default function Page() {
  return (
    <ModulePage module={getModule("competitors")}>
      <CompetitorsPage />
    </ModulePage>
  );
}
