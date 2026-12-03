import { ModulePage } from "@/components/module/module-page";
import { UnitEconomicsPage } from "@/components/unit-economics/unit-economics-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("tools-unit-economics");

export default function Page() {
  return (
    <ModulePage module={getModule("tools-unit-economics")}>
      <UnitEconomicsPage />
    </ModulePage>
  );
}
