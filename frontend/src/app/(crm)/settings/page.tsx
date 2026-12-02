import { CatalogSection } from "@/components/products/catalog-section";
import { TeamSection } from "@/components/members/team-section";
import { ModuleNotConnected, ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("settings");

export default function Page() {
  const settings = getModule("settings");
  return (
    <ModulePage module={settings}>
      <div className="flex flex-col gap-32">
        <CatalogSection />
        <TeamSection />
        <ModuleNotConnected module={settings} />
      </div>
    </ModulePage>
  );
}
