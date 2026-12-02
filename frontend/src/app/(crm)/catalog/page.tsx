import { CatalogSection } from "@/components/products/catalog-section";
import { ModulePage } from "@/components/module/module-page";
import { getModule, moduleMetadata } from "@/config/modules";

export const metadata = moduleMetadata("catalog");

export default function Page() {
  return (
    <ModulePage module={getModule("catalog")}>
      <CatalogSection />
    </ModulePage>
  );
}
